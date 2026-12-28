using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MongoDB.Bson;
using MongoDB.Driver;
using NextGenSoftware.OASIS.API.Core.Configuration;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.Providers.MongoDBOASIS;

/// <summary>One replica file's approval and the deliveries not completed for it.</summary>
public sealed record HolonReplicaFileApproval(string Id, bool Retired, DateTime? LastSeenUtc, long Pending, long Held, long Other);

public partial class MongoDBOASIS
{
    /// <summary>A file seen within this long is in use and cannot be retired by hand.</summary>
    public static readonly TimeSpan ReplicaFileInUseWindow = TimeSpan.FromHours(24);

    private IMongoCollection<BsonDocument> ReplicaApprovals
        => Database.MongoDB.GetCollection<BsonDocument>("CosmicDestinationBinding");

    private async Task<CosmicStorageIdentity> ReplicaSourceAsync(CancellationToken token)
    {
        var captured = await CaptureStorageIdentityAsync(token).ConfigureAwait(false);
        if (captured.IsError || captured.Result == null)
            throw new InvalidOperationException("The storage identity of the source could not be read.");
        return captured.Result;
    }

    // "<source>:<store>[:<file>]", for a store each host keeps its own file of. Server stores are never retired.
    private static ProviderType? ReplicaFileStore(CosmicStorageIdentity source, string approvalId)
    {
        var parts = approvalId?.Split(':');
        return parts != null && parts.Length is 2 or 3 && parts[0] == source.BindingFingerprint
            && Enum.TryParse(parts[1], out ProviderType store) && HolonReplicationRoutes.IsPerHostStore(store) ? store : null;
    }

    public async Task<IReadOnlyList<HolonReplicaFileApproval>> ReadReplicaFileApprovalsAsync(CancellationToken token = default)
    {
        var source = await ReplicaSourceAsync(token).ConfigureAwait(false);
        var rows = await ReplicaApprovals.Find(new BsonDocument("_id", new BsonDocument("$regex",
                "^" + System.Text.RegularExpressions.Regex.Escape(source.BindingFingerprint + ":"))))
            .Limit(1000).ToListAsync(token).ConfigureAwait(false);
        var found = new List<HolonReplicaFileApproval>();
        foreach (var row in rows.Where(row => ReplicaFileStore(source, row["_id"].AsString) != null))
            found.Add(await DescribeAsync(null, source, row, token).ConfigureAwait(false));
        return found;
    }

    /// <summary>Stops new writes queueing for one replica file. No delivery is changed or removed. The record of who did
    /// it is written on the approval itself, in the same transaction.</summary>
    public async Task<HolonReplicaFileApproval> RetireReplicaFileAsync(string approvalId, Guid operatorId, DateTime utcNow,
        CancellationToken token = default)
    {
        if (operatorId == Guid.Empty) throw new ArgumentException("An operator id is required.", nameof(operatorId));
        var source = await ReplicaSourceAsync(token).ConfigureAwait(false);
        if (ReplicaFileStore(source, approvalId) == null)
            throw new InvalidOperationException("Not a replica file approval of this source.");
        using var session = await Database.MongoDB.Client.StartSessionAsync(cancellationToken: token).ConfigureAwait(false);
        session.StartTransaction(new TransactionOptions(readConcern: ReadConcern.Snapshot,
            writeConcern: WriteConcern.WMajority.With(journal: true)));
        // Every enrolled write updates this document, so one planned before this retirement is retried after it.
        await Database.MongoDB.GetCollection<BsonDocument>("CosmicHolonOutboxSequence").UpdateOneAsync(session,
            new BsonDocument("_id", "primary-holon-outbox-v1"), new BsonDocument("$inc", new BsonDocument("Registrations", 1L)),
            new UpdateOptions { IsUpsert = true }, token).ConfigureAwait(false);
        var row = await ReplicaApprovals.Find(session, new BsonDocument("_id", approvalId)).SingleOrDefaultAsync(token)
            .ConfigureAwait(false) ?? throw new InvalidOperationException("There is no such approval.");
        var before = await DescribeAsync(session, source, row, token).ConfigureAwait(false);
        if (before.Retired) throw new InvalidOperationException("That approval is already retired.");
        if (before.LastSeenUtc > utcNow - ReplicaFileInUseWindow)
            throw new InvalidOperationException("That file was seen in the last 24 hours, so it is in use.");
        var id = MongoDestinationBindings.FileId(source, ReplicaRoute(source, row).TargetStorage);
        var retired = row.DeepClone().AsBsonDocument;
        retired["_id"] = id;
        retired["Retired"] = true;
        retired["Filled"] = false;
        retired["KeepsRows"] = true;
        retired.Remove("RefillId");
        retired["OperatorRetirement"] = new BsonDocument { { "OperatorId", operatorId.ToString("D") },
            { "AtUtcTicks", utcNow.Ticks }, { "ApprovalId", approvalId }, { "Pending", before.Pending },
            { "Held", before.Held }, { "Other", before.Other } };
        if (id == approvalId)
            await ReplicaApprovals.ReplaceOneAsync(session, new BsonDocument("_id", id), retired, cancellationToken: token)
                .ConfigureAwait(false);
        else
        {
            // An approval from before files were tracked moves to its file's key, where retirement is read.
            await ReplicaApprovals.InsertOneAsync(session, retired, cancellationToken: token).ConfigureAwait(false);
            await ReplicaApprovals.DeleteOneAsync(session, new BsonDocument("_id", approvalId), cancellationToken: token)
                .ConfigureAwait(false);
        }
        await session.CommitTransactionAsync(token).ConfigureAwait(false);
        return before with { Id = id, Retired = true };
    }

    private static HolonReplicationRouteBinding ReplicaRoute(
        CosmicStorageIdentity source, BsonDocument row)
        => HolonDestinationBindingRecord.Read(row["RecordJson"].AsString, row["RecordDigest"].AsString, source,
            ReplicaFileStore(source, row["_id"].AsString).Value).Route;

    private async Task<HolonReplicaFileApproval> DescribeAsync(IClientSessionHandle session, CosmicStorageIdentity source,
        BsonDocument row, CancellationToken token)
    {
        var deliveries = Database.MongoDB.GetCollection<BsonDocument>("CosmicHolonOutbox");
        var target = ReplicaRoute(source, row).TargetId;
        async Task<long> Count(BsonValue state)
        {
            var filter = new BsonDocument { { "TargetId", target }, { "DeliveryState", state } };
            return session == null
                ? await deliveries.CountDocumentsAsync(filter, cancellationToken: token).ConfigureAwait(false)
                : await deliveries.CountDocumentsAsync(session, filter, cancellationToken: token).ConfigureAwait(false);
        }
        return new HolonReplicaFileApproval(row["_id"].AsString, row.GetValue("Retired", false).ToBoolean(),
            row.TryGetValue("LastSeenUtcTicks", out var seen) ? new DateTime(seen.ToInt64(), DateTimeKind.Utc) : null,
            await Count("Pending").ConfigureAwait(false), await Count("ReconciliationRequired").ConfigureAwait(false),
            await Count(new BsonDocument("$nin", new BsonArray { "Pending", "ReconciliationRequired", "Completed" }))
                .ConfigureAwait(false));
    }
}
