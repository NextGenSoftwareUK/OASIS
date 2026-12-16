using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription;

internal sealed partial class HolonSandboxSubscriptionIssuance
{
    internal async Task<int> ExpireDueAsync(ICosmicQueryStorageProvider adapter, DateTime now, int maximumRecords,
        CancellationToken token)
    {
        if (now.Kind != DateTimeKind.Utc) throw new ArgumentException("The expiry cutoff must be UTC.", nameof(now));
        var cutoff = now.Ticks;
        var query = CosmicQuery<Holon>.Create(RequireQuery(CosmicQueryScope.Named(Authority)));
        // Trusted worker query. Every candidate is re-read by its stored owner before a revision-checked mutation.
        query = RequireQuery(query.Where(row => !row.IsPublic &&
            CosmicQueryMetadata.Value<string>(row, RecordTypeKey) == "sandboxSubscriptionUsage" &&
            (CosmicQueryMetadata.Value<string>(row, "SandboxUsageStatus") == "authorized" ||
             CosmicQueryMetadata.Value<string>(row, "SandboxUsageStatus") == "executing") &&
            CosmicQueryMetadata.Value<long>(row, "SandboxUsageExpiryUtcTicks") <= cutoff));
        query = RequireQuery(query.OrderBy(row => CosmicQueryMetadata.Value<long>(row, "SandboxUsageExpiryUtcTicks")));
        var rows = await QueryAsync(adapter, query, maximumRecords, token);
        int expired = 0;
        foreach (var row in rows)
        {
            var operation = ReadPayload<SubscriptionUsageEvent>(row);
            if (row.IsPublic || row.CreatedByAvatarId == Guid.Empty ||
                operation.UserId != row.CreatedByAvatarId.ToString("D") || UsageId(operation.OperationId) != row.Id)
                throw new InvalidOperationException("The expiry query returned a usage record with an invalid owner or identity.");
            if (await ExpireLeaseAsync(row.CreatedByAvatarId, operation.OperationId, now, token))
                expired++;
        }
        return expired;
    }

    internal async Task<SandboxSubscriptionSweep> RetireDueAsync(ICosmicQueryStorageProvider adapter, int maximumRecords,
        CancellationToken token)
    {
        var cutoff = time.GetUtcNow().UtcDateTime.Ticks;
        var query = CosmicQuery<Holon>.Create(RequireQuery(CosmicQueryScope.Named(Authority)));
        query = RequireQuery(query.Where(row => !row.IsPublic &&
            CosmicQueryMetadata.Value<string>(row, RecordTypeKey) == "sandboxSubscription" &&
            CosmicQueryMetadata.Value<long>(row, ExpiryKey) <= cutoff));
        query = RequireQuery(query.OrderBy(row => CosmicQueryMetadata.Value<long>(row, ExpiryKey)));
        // Page eligible records first so older reservations awaiting recovery cannot starve later retirements.
        var eligible = RequireQuery(query.Where(row => CosmicQueryMetadata.Value<int>(row, OutstandingUsageKey) == 0));
        var pending = RequireQuery(query.Where(row => CosmicQueryMetadata.Value<int>(row, OutstandingUsageKey) > 0));
        var candidates = await QueryAsync(adapter, eligible, maximumRecords, token);
        int removed = 0;
        foreach (var row in candidates)
        {
            if (row.IsPublic || row.CreatedByAvatarId == Guid.Empty || Identity(row.CreatedByAvatarId, "subscription") != row.Id)
                throw new InvalidOperationException("The retirement query returned a subscription with an invalid owner or identity.");
            if (await RetireAsync(row.CreatedByAvatarId, token))
                removed++;
        }
        var deferred = await QueryAsync(adapter, pending, maximumRecords, token);
        return new SandboxSubscriptionSweep(removed, deferred.Count);
    }

    private async Task<IReadOnlyList<IHolon>> QueryAsync(ICosmicQueryStorageProvider adapter, CosmicQuery<Holon> query,
        int maximumRecords, CancellationToken token)
    {
        if (adapter == null || adapter.QueryProviderType != Authority || maximumRecords is < 1 or > 1000)
            throw new ArgumentException("A bounded sandbox worker query requires its configured storage authority.");
        query = RequireQuery(query.ThenBy(row => row.Id));
        query = RequireQuery(query.Take(maximumRecords));
        var plan = RequireQuery(CosmicQueryPlanner.Plan(query, Authority,
            [new CosmicQueryTarget(Authority, adapter.QueryCapabilities)]));
        var execution = RequireQuery(await manager.ExecuteQueryAsync(plan, [adapter], maximumRecords, token));
        return execution.Providers.SelectMany(provider => provider.Rows).Cast<IHolon>().ToArray();
    }

    private static T RequireQuery<T>(OASISResult<T> result) =>
        result != null && !result.IsError && !result.IsWarning && result.Result != null ? result.Result :
            throw new InvalidOperationException(result?.Message ?? "The sandbox accounting query failed.");


    internal Task<SubscriptionRecord> GetSubscriptionAsync(Guid owner, CancellationToken token) =>
        ReadAsync(owner, Identity(owner, "subscription"), "sandboxSubscription", token);

    internal async Task<bool> WasIssuedAsync(Guid owner, CancellationToken token) =>
        await ReadOwnedRecordAsync(owner, Identity(owner, "activation-audit"), "sandboxSubscriptionAudit", token) != null;

    internal async Task<SubscriptionUsageAggregate> GetAggregateAsync(Guid owner, DateTime period, CancellationToken token)
    {
        var day = await ReadBucketAsync(owner, "day", period, token);
        var month = await ReadBucketAsync(owner, "month", period, token);
        return ProjectAggregate(owner, period, day?.Value, month?.Value);
    }

    internal async Task<IReadOnlyList<SubscriptionUsageEvent>> GetEventsAsync(ICosmicQueryStorageProvider adapter,
        Guid owner, int limit, CancellationToken token)
    {
        var query = CosmicQuery<Holon>.Create(RequireQuery(CosmicQueryScope.Named(Authority)));
        query = RequireQuery(query.WithReadAccess(RequireQuery(CosmicQueryReadAccess.OwnerOrPublic(owner))));
        query = RequireQuery(query.Where(row => row.CreatedByAvatarId == owner && !row.IsPublic &&
            CosmicQueryMetadata.Value<string>(row, RecordTypeKey) == "sandboxSubscriptionUsage"));
        query = RequireQuery(query.OrderByDescending(row => CosmicQueryMetadata.Value<long>(row, "SandboxUsageAuthorizedUtcTicks")));
        var rows = await QueryAsync(adapter, query, Math.Clamp(limit, 1, 500), token);
        return rows.Select(row =>
        {
            var usage = ReadPayload<SubscriptionUsageEvent>(row);
            if (row.IsPublic || row.CreatedByAvatarId != owner || usage.UserId != owner.ToString("D") ||
                UsageId(usage.OperationId) != row.Id)
                throw new InvalidOperationException("The sandbox usage query returned an invalid owner or operation.");
            return usage;
        }).ToArray();
    }

    internal async Task<IReadOnlyList<SubscriptionUsageAuditEntry>> GetAuditAsync(ICosmicQueryStorageProvider adapter,
        Guid owner, string beforeId, int limit, CancellationToken token)
    {
        var query = CosmicQuery<Holon>.Create(RequireQuery(CosmicQueryScope.Named(Authority)));
        query = RequireQuery(query.WithReadAccess(RequireQuery(CosmicQueryReadAccess.OwnerOrPublic(owner))));
        query = RequireQuery(query.Where(row => row.CreatedByAvatarId == owner && !row.IsPublic &&
            CosmicQueryMetadata.Value<string>(row, RecordTypeKey) == "sandboxSubscriptionAudit" &&
            CosmicQueryMetadata.Exists(row, "SandboxUsageAuditSequenceHigh")));
        if (!string.IsNullOrEmpty(beforeId))
        {
            if (beforeId.Length > 256) throw new ArgumentException("The usage audit cursor is invalid.", nameof(beforeId));
            var cursorId = Identity(owner, "usage-audit:" + beforeId);
            var cursor = await ReadOwnedRecordAsync(owner, cursorId, "sandboxSubscriptionAudit", token);
            if (cursor == null) throw new KeyNotFoundException("The usage audit cursor was not found.");
            var audit = ReadPayload<SubscriptionUsageAuditEntry>(cursor);
            var occurred = audit.OccurredAtUtc.Ticks;
            var (high, low) = AuditSequence(cursor.Id);
            query = RequireQuery(query.Where(row =>
                CosmicQueryMetadata.Value<long>(row, "SandboxUsageAuditOccurredUtcTicks") < occurred ||
                (CosmicQueryMetadata.Value<long>(row, "SandboxUsageAuditOccurredUtcTicks") == occurred &&
                (CosmicQueryMetadata.Value<long>(row, "SandboxUsageAuditSequenceHigh") < high ||
                (CosmicQueryMetadata.Value<long>(row, "SandboxUsageAuditSequenceHigh") == high &&
                 CosmicQueryMetadata.Value<long>(row, "SandboxUsageAuditSequenceLow") < low)))));
        }

        query = RequireQuery(query.OrderByDescending(row => CosmicQueryMetadata.Value<long>(row, "SandboxUsageAuditOccurredUtcTicks")));
        query = RequireQuery(query.ThenByDescending(row => CosmicQueryMetadata.Value<long>(row, "SandboxUsageAuditSequenceHigh")));
        query = RequireQuery(query.ThenByDescending(row => CosmicQueryMetadata.Value<long>(row, "SandboxUsageAuditSequenceLow")));
        var rows = await QueryAsync(adapter, query, Math.Clamp(limit, 1, 500), token);
        return rows.Select(row =>
        {
            var audit = ReadPayload<SubscriptionUsageAuditEntry>(row);
            if (row.IsPublic || row.CreatedByAvatarId != owner || audit.UserId != owner.ToString("D") ||
                Identity(owner, "usage-audit:" + audit.Id) != row.Id)
                throw new InvalidOperationException("The sandbox audit query returned an invalid owner or audit entry.");
            return audit;
        }).ToArray();
    }

    private static (long High, long Low) AuditSequence(Guid rowId)
    {
        Span<byte> bytes = stackalloc byte[16];
        rowId.TryWriteBytes(bytes);
        return (BinaryPrimitives.ReadInt64BigEndian(bytes), BinaryPrimitives.ReadInt64BigEndian(bytes[8..]));
    }
}
