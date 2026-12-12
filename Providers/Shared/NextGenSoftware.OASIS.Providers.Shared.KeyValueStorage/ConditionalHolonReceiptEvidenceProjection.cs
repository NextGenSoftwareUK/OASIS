using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;

namespace NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

/// <summary>Only call after the native receipt owner has fully verified the original intent.</summary>
public static class ConditionalHolonReceiptEvidenceProjection
{
    public static ConditionalHolonReceiptEvidence Create(ConditionalHolonReceiptEvidenceRequest request,
        IEnumerable<IHolon> verifiedRoots)
        =>Create(request,verifiedRoots,RequestFingerprint(request?.Original));

    public static ConditionalHolonReceiptEvidence Create(ConditionalHolonReceiptEvidenceRequest request,
        IEnumerable<IHolon> verifiedRoots,string capturedOriginalFingerprint)
    {
        ArgumentNullException.ThrowIfNull(request);
        if(capturedOriginalFingerprint==null||capturedOriginalFingerprint.Length!=64
            ||capturedOriginalFingerprint.Any(value=>!(value>='0'&&value<='9'||value>='A'&&value<='F')))
            throw new InvalidDataException("The captured logical observation fingerprint is not canonical.");
        var graph = HolonGraphWritePlan.Create(verifiedRoots, true, true, 0, 0);
        var records = graph.Nodes.ToDictionary(node => node.Snapshot.Id, node => node.Snapshot);
        if (!records.Keys.ToHashSet().SetEquals(request.Original.Write.Conditions.Select(c => c.HolonId)))
            throw new InvalidDataException("Verified receipt graph differs from the original selected records.");
        return new ConditionalHolonReceiptEvidence(request, records.Count, request.HolonIds.Select(id =>
        {
            var record = records[id];
            var revision = CosmicConcurrency.GetProviderRevisionId(record, request.ExpectedSource.Authority);
            if (!revision.HasValue) throw new InvalidDataException("Receipt has no source-owned revision.");
            return new ConditionalHolonReceiptRecordEvidence(id, record.VersionId, record.PreviousVersionId,
                record.Version, revision.Value, request.Original.Operation == ConditionalHolonOperation.HardDelete,
                CommittedHolonReplicaPlan.PortableContentDigest(record, request.ComparisonTarget.Authority));
        }), capturedOriginalFingerprint);
    }

    // Bind the supplied original input using the existing common intent owner.
    // This observation fingerprint does not replace SQLite's native receipt hash.
    internal static string RequestFingerprint(ConditionalHolonWriteRequest original)
        => ConditionalHolonPlan.ObservationFingerprint(original);
}
