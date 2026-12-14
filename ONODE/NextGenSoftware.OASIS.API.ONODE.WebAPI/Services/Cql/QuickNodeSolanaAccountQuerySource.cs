#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.Core.Serialization;
using NextGenSoftware.OASIS.API.Providers.QuickNodeOASIS;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;
using NextGenSoftware.Utilities;
using PType = NextGenSoftware.OASIS.API.Core.Enums.ProviderType;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Cql;

internal sealed class QuickNodeSolanaAccountQuerySource : OASISProvider, ICosmicQueryStorageProvider,
    ICosmicReadOnlyQueryActivation
{
    private const string Source = "quicknode-solana-finalized-accounts";
    private static readonly string[] Addresses =
    [
        "11111111111111111111111111111111",
        "SysvarRent111111111111111111111111111111111",
        "TokenkegQfeZyiNwAJbNbGKPFXCWuBvf9Ss623VQ5DA"
    ];

    private readonly Guid owner;
    private readonly QuickNodeNativeSolanaReader reader = new();
    private readonly NativeConnection connection = new() { ["addresses"] = string.Join(",", Addresses) };
    private readonly BoundedPublicKeyValueQuery query;
    private readonly SemaphoreSlim refreshGate = new(1, 1);
    private volatile Snapshot? snapshot;

    private sealed record Snapshot(long CapturedAt, IReadOnlyDictionary<Guid, string> Rows);

    internal QuickNodeSolanaAccountQuerySource(Guid owner)
    {
        this.owner = owner != Guid.Empty ? owner : throw new ArgumentException("A catalogue owner is required.", nameof(owner));
        ProviderType = new EnumValue<PType>(QueryProviderType);
        ProviderName = QueryProviderType.ToString();
        ProviderDescription = "Reviewed finalized Solana account metadata read through QuickNode.";
        ProviderCategory = new EnumValue<ProviderCategory>(global::NextGenSoftware.OASIS.API.Core.Enums.ProviderCategory.StorageAndNetwork);
        var ids = Addresses.Select(address => NativeRecordHolonMapper.StableHolonId(owner, QueryProviderType, Source, address)).ToHashSet();
        query = new BoundedPublicKeyValueQuery(QueryProviderType, ReadVerifiedAsync, ids.Count, ids);
    }

    public PType QueryProviderType => PType.QuickNodeOASIS;
    public CosmicQueryCapabilities QueryCapabilities => BoundedIdentityCqlCompiler.Capabilities;
    public bool IsQuerySourceActivated => IsProviderActivated;

    public bool AdmitsPublicIdentityLookup<T>(CosmicQuery<T> plan) where T : IHolon =>
        query.AdmitsPublicIdentityLookup(plan);

    public async Task<OASISResult<bool>> ActivateQuerySourceAsync(CancellationToken cancellationToken)
    {
        try
        {
            await CurrentSnapshotAsync(cancellationToken);
            IsProviderActivated = true;
            return new(true);
        }
        catch (InvalidDataException error)
        {
            IsProviderActivated = false;
            return new(false) { IsError = true, ErrorCount = 1, ErrorCode = "CQL_SOURCE_UNAVAILABLE",
                Message = error.Message, Exception = error };
        }
    }

    public override OASISResult<bool> ActivateProvider() => ActivateProviderAsync().GetAwaiter().GetResult();
    public override Task<OASISResult<bool>> ActivateProviderAsync() => ActivateQuerySourceAsync(default);

    public override OASISResult<bool> DeActivateProvider()
    {
        IsProviderActivated = false;
        return new(true);
    }

    public override Task<OASISResult<bool>> DeActivateProviderAsync() => Task.FromResult(DeActivateProvider());

    public Task<OASISResult<IReadOnlyList<IHolon>>> ExecuteCosmicQueryAsync<T>(CosmicQueryPlan<T> plan,
        int maximumResults = 100, CancellationToken cancellationToken = default) where T : IHolon =>
        query.ExecuteAsync(plan, maximumResults, IsProviderActivated, false, cancellationToken);

    private async Task<string> ReadVerifiedAsync(Guid id, CancellationToken cancellationToken)
    {
        var current = await CurrentSnapshotAsync(cancellationToken);
        return current.Rows.TryGetValue(id, out var payload) ? payload
            : throw new InvalidDataException("The selected holon is outside the reviewed QuickNode Solana catalogue.");
    }

    private async Task<Snapshot> CurrentSnapshotAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var current = snapshot;
        if (current != null && Stopwatch.GetElapsedTime(current.CapturedAt) < TimeSpan.FromSeconds(90))
            return current;
        await refreshGate.WaitAsync(cancellationToken);
        try
        {
            current = snapshot;
            if (current != null && Stopwatch.GetElapsedTime(current.CapturedAt) < TimeSpan.FromSeconds(90))
                return current;
            var result = await reader.ReadNativeRecordsAsync(Source, null, Addresses.Length, connection, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            var records = result.Result?.Records;
            if (result.IsError || records == null || records.Count != Addresses.Length ||
                !records.Select(record => record.NativeKey).SequenceEqual(Addresses, StringComparer.Ordinal))
                throw new InvalidDataException(result.Message ?? "QuickNode did not return the three reviewed Solana accounts.");
            var rows = new Dictionary<Guid, string>(records.Count);
            foreach (var record in records)
            {
                var mapped = NativeRecordHolonMapper.CreateHolon(owner, QueryProviderType, record, NativeDataMapping.ForSource(Source));
                if (mapped.IsError || mapped.Result == null)
                    throw new InvalidDataException("The native QuickNode Solana row could not be mapped.");
                var row = mapped.Result;
                row.CreatedByAvatarId = owner;
                row.IsPublic = true;
                row.IsActive = true;
                row.Children = Array.Empty<IHolon>();
                row.ProviderUniqueStorageKey[QueryProviderType] = record.NativeKey;
                rows.Add(row.Id, StoredRecordJson.Serialize<IHolon>(row));
            }
            var updated = new Snapshot(Stopwatch.GetTimestamp(), rows);
            snapshot = updated;
            return updated;
        }
        finally
        {
            refreshGate.Release();
        }
    }
}
