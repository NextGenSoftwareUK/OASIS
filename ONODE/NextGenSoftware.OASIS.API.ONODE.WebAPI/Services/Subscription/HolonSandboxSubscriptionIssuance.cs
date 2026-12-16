using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.Core.Services.Subscriptions;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription;

internal sealed class HolonSandboxSubscriptionIssuance(HolonManager manager, TimeProvider time)
{
    private const ProviderType Authority = ProviderType.MongoDBOASIS;
    private const string RecordTypeKey = "oasisEntityType";
    private const string PayloadKey = "SandboxSubscriptionPayload";
    private const string OutstandingUsageKey = "SandboxOutstandingUsageCount";
    private const string ExpiryKey = "SandboxSubscriptionExpiryUtcTicks";
    private const string UsageCommitKey = "SandboxUsageCommitId";
    private const string UsageCommitFingerprintKey = "SandboxUsageCommitFingerprint";

    internal async Task IssueAsync(string avatarId, DateTime createdUtc, DateTime expiresUtc, CancellationToken token)
    {
        SandboxSubscriptionRules.ValidateIssuance(avatarId, createdUtc, expiresUtc, time.GetUtcNow().UtcDateTime);
        var owner = Guid.ParseExact(avatarId, "D");
        var id = Identity(owner, "subscription");
        var auditId = Identity(owner, "activation-audit");

        if (await ReadAsync(owner, id, "sandboxSubscription", token) is { } existing)
        {
            ConfirmIssuance(existing, createdUtc, expiresUtc);
            await ConfirmAuditAsync(owner, auditId, createdUtc, expiresUtc, token);
            return;
        }

        var subscription = SandboxSubscriptionRules.CreateIssuedFreeSubscription(
            owner.ToString("D"), createdUtc, expiresUtc, time.GetUtcNow().UtcDateTime);
        var payload = JsonSerializer.Serialize(subscription);
        var subscriptionHolon = Record(id, owner, "sandboxSubscription", payload);
        subscriptionHolon.MetaData[ExpiryKey] = expiresUtc.Ticks;
        subscriptionHolon.MetaData[OutstandingUsageKey] = 0;
        IHolon[] records =
        [
            subscriptionHolon,
            Record(auditId, owner, "sandboxSubscriptionAudit", payload)
        ];
        var expected = new Dictionary<Guid, Guid?> { [id] = null, [auditId] = null };
        token.ThrowIfCancellationRequested();
        var write = await manager.SaveConditionalSystemRecordsAsync(records, owner,
            new CosmicWriteOptions(Identity(owner, "activate"), expected), Authority);

        // A concurrent create or lost acknowledgement is safe only if the exact issuance is durable.
        var saved = await ReadAsync(owner, id, "sandboxSubscription", token);
        if (saved == null)
            throw new InvalidOperationException(write?.Message ?? "The sandbox subscription did not commit.");
        ConfirmIssuance(saved, createdUtc, expiresUtc);
        await ConfirmAuditAsync(owner, auditId, createdUtc, expiresUtc, token);
    }

    internal async Task<(SubscriptionUsageEvent Event, SubscriptionUsageAggregate Aggregate)> AuthorizeAsync(
        SubscriptionUsageEvent input, int karma, ISubscriptionUsagePolicyProvider policies, CancellationToken token)
    {
        MongoSubscriptionUsageRepository.ValidateAuthorization(input);
        if (input.AppId != null || input.AppPlanId != null || input.PooledAppId != null || input.GrantId != null)
            throw new SubscriptionUsageLimitException("SANDBOX_PERSONAL_USAGE_REQUIRED",
                "The sandbox free subscription only authorizes usage from its own avatar.", 402);
        var owner = Guid.ParseExact(input.UserId, "D");
        if (owner == Guid.Empty || owner.ToString("D") != input.UserId)
            throw new ArgumentException("The sandbox authorization requires the canonical avatar ID.", nameof(input));

        for (var attempt = 0; attempt < 8; attempt++)
        {
            var snapshot = await ReadUsageAsync(owner, input.OperationId, input.AuthorizedAtUtc, token);
            if (snapshot == null)
                throw new SubscriptionUsageLimitException("SUBSCRIPTION_REQUIRED", "A valid OASIS subscription is required.", 402);
            var previous = snapshot.Event?.Value;
            if (previous != null)
            {
                if (previous.AuthorizationPolicy == null || !MongoSubscriptionUsageRepository.SameAuthorization(previous, input))
                    throw new SubscriptionUsageConflictException("The operation id was already used for a different authorization payload.");
                var retryTime = time.GetUtcNow().UtcDateTime;
                if (previous.Status is ("authorized" or "executing") && previous.ExpiresAtUtc <= retryTime)
                {
                    await ExpireLeaseAsync(owner, previous.OperationId, retryTime, token);
                    continue;
                }
                var existing = ProjectAggregate(owner, previous.AuthorizedAtUtc, snapshot.Day?.Value, snapshot.Month?.Value);
                previous.AlreadyAuthorized = true;
                return (previous, existing);
            }

            var subscription = snapshot.Subscription.Value;
            var now = time.GetUtcNow().UtcDateTime;
            if (!SandboxSubscriptionRules.IsIssuedFreeSubscription(subscription) || !subscription.IsActiveAt(now))
                throw new SubscriptionUsageLimitException("INACTIVE_SUBSCRIPTION", "The OASIS sandbox subscription is inactive or expired.", 402);
            var policy = SandboxSubscriptionRules.EffectivePolicy(policies.GetPolicy(subscription.PlanId, karma), subscription, now);
            var aggregate = ProjectAggregate(owner, input.AuthorizedAtUtc, snapshot.Day?.Value, snapshot.Month?.Value);
            var units = input.MeterCategory == "ai.tokens" ? input.RequestedUnits : 0;
            SubscriptionUsagePolicyEvaluator.EnsureAuthorized(policy, aggregate, units, input.ReservedCostUsd);

            var candidate = new SubscriptionUsageEvent
            {
                OperationId = input.OperationId, UserId = input.UserId, ConsumingService = input.ConsumingService,
                Endpoint = input.Endpoint, MeterCategory = input.MeterCategory, RequestFingerprint = input.RequestFingerprint,
                RequestedUnits = input.RequestedUnits, ReservedCostUsd = input.ReservedCostUsd, Status = "authorized",
                AuthorizedAtUtc = input.AuthorizedAtUtc, ExpiresAtUtc = input.ExpiresAtUtc,
                PlanId = subscription.PlanId, Karma = karma, AuthorizationPolicy = policy
            };
            var audit = new SubscriptionUsageAuditEntry
            {
                Id = candidate.OperationId + ":authorized", OperationId = candidate.OperationId, UserId = candidate.UserId,
                ConsumingService = candidate.ConsumingService, Kind = "authorized", Actor = candidate.ConsumingService,
                OccurredAtUtc = candidate.AuthorizedAtUtc, Day = BucketPeriod("day", candidate.AuthorizedAtUtc),
                Month = BucketPeriod("month", candidate.AuthorizedAtUtc), RequestsDelta = 1,
                ReservedUnitsDelta = units, ReservedCostDeltaUsd = candidate.ReservedCostUsd,
                PayloadJson = JsonSerializer.Serialize(candidate)
            };
            try
            {
                var committed = await CommitUsageAsync(owner, candidate, Guid.NewGuid(),
                    snapshot.Subscription.Revision, null, snapshot.Day?.Revision, snapshot.Month?.Revision, audit, token);
                var saved = await ReadUsageAsync(owner, input.OperationId, input.AuthorizedAtUtc, token);
                if (saved?.Event == null)
                    throw new InvalidOperationException("The authorized usage operation could not be read.");
                return (committed, ProjectAggregate(owner, committed.AuthorizedAtUtc, saved.Day?.Value, saved.Month?.Value));
            }
            catch (SubscriptionUsageConflictException) when (attempt < 7)
            {
                token.ThrowIfCancellationRequested();
            }
        }
        throw new SubscriptionUsageConflictException("Sandbox usage authorization did not obtain a stable revision.");
    }


    internal async Task<UsageStartResult> StartAsync(UsageStartRequest request, CancellationToken token)
    {
        if (request == null || !Guid.TryParseExact(request.OperationId, "D", out var operationId) ||
            operationId == Guid.Empty || !Guid.TryParseExact(request.UserId, "D", out var owner) ||
            owner == Guid.Empty || owner.ToString("D") != request.UserId ||
            !SubscriptionServiceIdentity.IsService(request.ConsumingService))
            throw new ArgumentException("Canonical operation and avatar UUIDs and service identity are required.");

        for (var attempt = 0; attempt < 8; attempt++)
        {
            var snapshot = await ReadUsageAsync(owner, request.OperationId, time.GetUtcNow().UtcDateTime, token);
            var operation = snapshot?.Event?.Value ??
                throw new KeyNotFoundException("The usage operation was not found.");
            MongoSubscriptionUsageRepository.EnsureOwner(operation, request.UserId, request.ConsumingService);

            var now = time.GetUtcNow().UtcDateTime;
            if (operation.ExpiresAtUtc <= now || operation.Status is not ("authorized" or "executing"))
                throw new SubscriptionUsageConflictException(
                    "The execution lease is unavailable or expired; provider execution is forbidden.");

            bool alreadyStarted = operation.Status == "executing";
            if (!alreadyStarted)
            {
                operation.Status = "executing";
                var audit = new SubscriptionUsageAuditEntry
                {
                    Id = operation.OperationId + ":executing", OperationId = operation.OperationId,
                    UserId = operation.UserId, ConsumingService = operation.ConsumingService,
                    Kind = "executing", Actor = request.ConsumingService, OccurredAtUtc = now,
                    Day = BucketPeriod("day", operation.AuthorizedAtUtc),
                    Month = BucketPeriod("month", operation.AuthorizedAtUtc), PayloadJson = JsonSerializer.Serialize(request)
                };
                try
                {
                    await CommitUsageAsync(owner, operation, Guid.NewGuid(), snapshot.Subscription.Revision,
                        snapshot.Event.Revision, snapshot.Day?.Revision, snapshot.Month?.Revision, audit, token);
                }
                catch (SubscriptionUsageConflictException) when (attempt < 7)
                {
                    token.ThrowIfCancellationRequested();
                    continue;
                }
            }

            return new UsageStartResult
            {
                Started = true, AlreadyStarted = alreadyStarted, OperationId = operation.OperationId, Status = operation.Status
            };
        }

        throw new SubscriptionUsageConflictException("Sandbox execution did not obtain a stable revision.");
    }


    internal async Task<(SubscriptionUsageEvent Event, SubscriptionUsageAggregate Aggregate, bool AlreadySettled)> SettleAsync(
        string userId, UsageSettlementRequest request, CancellationToken token)
    {
        UsageLedgerValidation.ValidateSettlement(userId, request);
        var owner = Guid.ParseExact(userId, "D");
        var fingerprint = UsageLedgerValidation.SettlementFingerprint(request);

        for (var attempt = 0; attempt < 8; attempt++)
        {
            var snapshot = await ReadUsageAsync(owner, request.OperationId, time.GetUtcNow().UtcDateTime, token);
            var operation = snapshot?.Event?.Value ??
                throw new KeyNotFoundException("The usage authorization operation was not found.");
            MongoSubscriptionUsageRepository.EnsureOwner(operation, userId, request.ConsumingService);
            if (operation.Status == "settled")
            {
                if (operation.SettlementFingerprint != fingerprint)
                    throw new SubscriptionUsageConflictException("The operation id was already settled with a different payload.");
                return (operation, ProjectAggregate(owner, operation.AuthorizedAtUtc, snapshot.Day?.Value, snapshot.Month?.Value), true);
            }

            if (operation.Status is not ("executing" or "recovery-required"))
                throw new SubscriptionUsageConflictException("The operation is not eligible for settlement.");

            var now = time.GetUtcNow().UtcDateTime;
            var audit = new SubscriptionUsageAuditEntry
            {
                Id = operation.OperationId + ":settled", OperationId = operation.OperationId,
                UserId = userId, ConsumingService = operation.ConsumingService,
                Kind = "settled", Actor = request.ConsumingService, OccurredAtUtc = now,
                Day = BucketPeriod("day", operation.AuthorizedAtUtc), Month = BucketPeriod("month", operation.AuthorizedAtUtc),
                ReservedUnitsDelta = operation.MeterCategory == "ai.tokens" ? -operation.RequestedUnits : 0,
                ReservedCostDeltaUsd = -operation.ReservedCostUsd,
                SettledUnitsDelta = checked(request.PromptTokens + request.CompletionTokens),
                SettledCostDeltaUsd = request.ActualCostUsd.Value, PayloadJson = JsonSerializer.Serialize(request)
            };

            operation.Status = "settled";
            operation.Outcome = request.Outcome;
            operation.Provider = request.Provider;
            operation.ProviderRequestId = request.ProviderRequestId;
            operation.Model = request.Model;
            operation.Units = request.Units;
            operation.PromptTokens = request.PromptTokens;
            operation.CompletionTokens = request.CompletionTokens;
            operation.SettledCostUsd = request.ActualCostUsd.Value;
            operation.CostSource = request.CostSource;
            operation.PricingCatalogueVersion = request.PricingCatalogueVersion;
            operation.SettlementFingerprint = fingerprint;
            operation.SettledAtUtc = now;
            operation.ProviderReceiptsJson = JsonSerializer.Serialize(request.ProviderReceipts);
            try
            {
                var committed = await CommitUsageAsync(owner, operation, Guid.NewGuid(), snapshot.Subscription.Revision,
                    snapshot.Event.Revision, snapshot.Day?.Revision, snapshot.Month?.Revision, audit, token, request.ProviderReceipts);
                var saved = await ReadUsageAsync(owner, operation.OperationId, operation.AuthorizedAtUtc, token);
                if (saved?.Event == null)
                    throw new InvalidOperationException("The settled usage operation could not be read.");
                return (committed, ProjectAggregate(owner, operation.AuthorizedAtUtc, saved.Day?.Value, saved.Month?.Value), false);
            }
            catch (SubscriptionUsageConflictException) when (attempt < 7)
            {
                token.ThrowIfCancellationRequested();
            }
        }

        throw new SubscriptionUsageConflictException("Sandbox settlement did not obtain a stable revision.");
    }


    internal async Task<bool> ExpireLeaseAsync(Guid owner, string operationId, DateTime now, CancellationToken token)
    {
        if (owner == Guid.Empty || !Guid.TryParseExact(operationId, "D", out _) || now.Kind != DateTimeKind.Utc)
            throw new ArgumentException("An owner, operation ID and UTC expiry cutoff are required.");

        for (var attempt = 0; attempt < 8; attempt++)
        {
            var snapshot = await ReadUsageAsync(owner, operationId, now, token);
            var operation = snapshot?.Event?.Value;
            if (operation == null || operation.ExpiresAtUtc > now || operation.Status is not ("authorized" or "executing"))
                return false;

            bool executionStarted = operation.Status == "executing";
            operation.Status = executionStarted ? "recovery-required" : "expired";
            var audit = new SubscriptionUsageAuditEntry
            {
                Id = operation.OperationId + ":" + operation.Status, OperationId = operation.OperationId,
                UserId = operation.UserId, ConsumingService = operation.ConsumingService,
                Kind = operation.Status, Actor = "WEB4:expiry-worker", OccurredAtUtc = now,
                Day = BucketPeriod("day", operation.AuthorizedAtUtc), Month = BucketPeriod("month", operation.AuthorizedAtUtc),
                Reason = executionStarted ?
                    "Execution lease expired. Exposure remains reserved until provider evidence establishes the outcome." :
                    "Unstarted reservation expired. All reserved exposure and the unexecuted request count are released.",
                RequestsDelta = executionStarted ? 0 : -1,
                ReservedUnitsDelta = !executionStarted && operation.MeterCategory == "ai.tokens" ? -operation.RequestedUnits : 0,
                ReservedCostDeltaUsd = executionStarted ? 0 : -operation.ReservedCostUsd,
                PayloadJson = JsonSerializer.Serialize(new { operation.OperationId, operation.ExpiresAtUtc })
            };
            try
            {
                await CommitUsageAsync(owner, operation, Guid.NewGuid(), snapshot.Subscription.Revision,
                    snapshot.Event.Revision, snapshot.Day?.Revision, snapshot.Month?.Revision, audit, token);
                return true;
            }
            catch (SubscriptionUsageConflictException) when (attempt < 7)
            {
                token.ThrowIfCancellationRequested();
            }
        }

        throw new SubscriptionUsageConflictException("Sandbox expiry did not obtain a stable revision.");
    }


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

    private static SubscriptionUsageAggregate ProjectAggregate(Guid owner, DateTime authorizedUtc,
        SubscriptionUsageBucket day, SubscriptionUsageBucket month) => new()
    {
        UserId = owner.ToString("D"), Id = month?.Id,
        Month = BucketPeriod("month", authorizedUtc), Day = BucketPeriod("day", authorizedUtc),
        MonthlyRequests = month?.Requests ?? 0, DailyCalls = day?.Requests ?? 0, DailyTokens = day?.SettledUnits ?? 0,
        ReservedUnits = day?.ReservedUnits ?? 0, ReservedCostUsd = month?.ReservedCostUsd ?? 0,
        SettledCostUsd = month?.SettledCostUsd ?? 0, ReservedOverageUsd = month?.ReservedOverageUsd ?? 0,
        SettledOverageUsd = month?.SettledOverageUsd ?? 0,
        UpdatedAtUtc = (month?.UpdatedAtUtc ?? DateTime.MinValue) > (day?.UpdatedAtUtc ?? DateTime.MinValue)
            ? month.UpdatedAtUtc : day?.UpdatedAtUtc ?? DateTime.MinValue
    };

    internal sealed record Versioned<T>(T Value, Guid Revision);
    internal sealed record UsageSnapshot(Versioned<SubscriptionRecord> Subscription,
        Versioned<SubscriptionUsageEvent> Event, Versioned<SubscriptionUsageBucket> Day,
        Versioned<SubscriptionUsageBucket> Month);

    internal async Task<UsageSnapshot> ReadUsageAsync(Guid owner, string usageOperationId, DateTime authorizedUtc,
        CancellationToken token)
    {
        if (owner == Guid.Empty || string.IsNullOrWhiteSpace(usageOperationId) || authorizedUtc.Kind != DateTimeKind.Utc)
            throw new ArgumentException("An owner, usage operation and UTC authorization time are required.");

        var observed = await ReadRecordAsync(owner, Identity(owner, "subscription"), "sandboxSubscription", token);
        if (observed == null) return null;
        var (subscriptionRecord, subscription) = observed.Value;
        var revision = RequiredRevision(subscriptionRecord);
        var eventId = UsageId(usageOperationId);
        var usage = await ReadOwnedRecordAsync(owner, eventId, "sandboxSubscriptionUsage", token);
        Versioned<SubscriptionUsageEvent> versionedUsage = null;
        if (usage != null)
        {
            var current = ReadPayload<SubscriptionUsageEvent>(usage);
            if (current.UserId != owner.ToString("D") || current.OperationId != usageOperationId ||
                current.AuthorizedAtUtc.Kind != DateTimeKind.Utc)
                throw new SubscriptionUsageConflictException("The requested usage identity or authorization time changed.");
            versionedUsage = new Versioned<SubscriptionUsageEvent>(current, RequiredRevision(usage));
        }

        var periodAnchor = versionedUsage?.Value.AuthorizedAtUtc ?? authorizedUtc;
        var day = await ReadBucketAsync(owner, "day", periodAnchor, token);
        var month = await ReadBucketAsync(owner, "month", periodAnchor, token);
        return new UsageSnapshot(new Versioned<SubscriptionRecord>(subscription, revision), versionedUsage, day, month);
    }

    private async Task<Versioned<SubscriptionUsageBucket>> ReadBucketAsync(Guid owner, string type,
        DateTime authorizedUtc, CancellationToken token)
    {
        var id = BucketId(owner, type, BucketPeriod(type, authorizedUtc));
        var record = await ReadOwnedRecordAsync(owner, id, "sandboxSubscriptionUsageBucket", token);
        if (record == null) return null;
        var bucket = ReadPayload<SubscriptionUsageBucket>(record);
        ValidateBucket(bucket, owner, type, authorizedUtc);
        return new Versioned<SubscriptionUsageBucket>(bucket, RequiredRevision(record));
    }

    private static Guid RequiredRevision(IHolon record) =>
        CosmicConcurrency.GetProviderRevisionId(record, Authority) ??
        throw new InvalidOperationException("The sandbox accounting authority did not provide a revision.");

    internal async Task<SubscriptionUsageEvent> CommitUsageAsync(Guid owner, SubscriptionUsageEvent next, Guid operationId,
        Guid subscriptionRevision, Guid? eventRevision, Guid? dayRevision, Guid? monthRevision,
        SubscriptionUsageAuditEntry audit, CancellationToken token, IReadOnlyList<UsageProviderReceipt> receipts = null)
    {
        if (owner == Guid.Empty || next == null || next.UserId != owner.ToString("D") ||
            string.IsNullOrWhiteSpace(next.OperationId) || operationId == Guid.Empty ||
            next.AuthorizedAtUtc.Kind != DateTimeKind.Utc || next.ExpiresAtUtc.Kind != DateTimeKind.Utc ||
            next.ExpiresAtUtc <= next.AuthorizedAtUtc || audit == null ||
            audit.UserId != next.UserId || audit.OperationId != next.OperationId ||
            string.IsNullOrWhiteSpace(audit.Id) || string.IsNullOrWhiteSpace(audit.Kind) ||
            audit.OccurredAtUtc.Kind != DateTimeKind.Utc ||
            audit.Day != BucketPeriod("day", next.AuthorizedAtUtc) ||
            audit.Month != BucketPeriod("month", next.AuthorizedAtUtc))
            throw new ArgumentException("An exact owner, operation and valid reservation transition are required.");

        var intent = JsonSerializer.Serialize(next);
        var auditPayload = JsonSerializer.Serialize(audit);
        var fingerprint = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
            JsonSerializer.Serialize(new[] { intent, auditPayload }))));
        var eventId = UsageId(next.OperationId);
        var existing = await ReadOwnedRecordAsync(owner, eventId, "sandboxSubscriptionUsage", token);
        if (IsExactUsageReplay(existing, operationId, fingerprint)) return ReadPayload<SubscriptionUsageEvent>(existing);

        var id = Identity(owner, "subscription");
        var observed = await ReadRecordAsync(owner, id, "sandboxSubscription", token);
        if (observed == null) throw new SubscriptionUsageConflictException("The sandbox subscription is unavailable.");
        var (subscriptionRecord, subscription) = observed.Value;
        if (CosmicConcurrency.GetProviderRevisionId(subscriptionRecord, Authority) != subscriptionRevision ||
            !SandboxSubscriptionRules.IsIssuedFreeSubscription(subscription))
            throw new SubscriptionUsageConflictException("The sandbox subscription changed before usage was committed.");

        var actualEventRevision = existing == null ? null : CosmicConcurrency.GetProviderRevisionId(existing, Authority);
        if (actualEventRevision != eventRevision || (existing != null && !actualEventRevision.HasValue))
            throw new SubscriptionUsageConflictException("The sandbox usage event changed before commit.");

        var previous = existing == null ? null : ReadPayload<SubscriptionUsageEvent>(existing);
        if (previous == null ? next.Status != "authorized" :
            previous.UserId != next.UserId || previous.OperationId != next.OperationId ||
            previous.RequestFingerprint != next.RequestFingerprint ||
            previous.AuthorizedAtUtc != next.AuthorizedAtUtc || previous.ExpiresAtUtc != next.ExpiresAtUtc)
            throw new SubscriptionUsageConflictException("The sandbox usage request does not match its stored operation.");

        var previousStatus = previous?.Status;
        if (!CanTransition(previousStatus, next.Status))
            throw new SubscriptionUsageConflictException("The sandbox usage event cannot make that state transition.");
        var delta = Outstanding(next.Status) - Outstanding(previousStatus);
        if (delta > 0 && (!subscription.IsBillingAdmissionOpen || subscription.SandboxExpiresAtUtc <= time.GetUtcNow().UtcDateTime))
            throw new SubscriptionUsageConflictException("The sandbox subscription is closed to new usage.");
        var outstanding = checked(ReadOutstandingUsage(subscriptionRecord) + delta);
        if (outstanding < 0) throw new InvalidOperationException("The sandbox subscription reservation count is inconsistent.");

        subscriptionRecord.MetaData[OutstandingUsageKey] = outstanding;
        var committedEvent = JsonSerializer.Deserialize<SubscriptionUsageEvent>(intent);
        committedEvent.SettledSequence = previous?.SettledSequence ?? 0;
        var daily = await PrepareBucketAsync(owner, "day", committedEvent, audit, dayRevision, token);
        var monthly = await PrepareBucketAsync(owner, "month", committedEvent, audit, monthRevision, token);
        var payload = JsonSerializer.Serialize(committedEvent);
        var usage = existing ?? Record(eventId, owner, "sandboxSubscriptionUsage", payload);
        usage.MetaData[PayloadKey] = payload;
        usage.MetaData["SandboxUsageStatus"] = committedEvent.Status;
        usage.MetaData["SandboxUsageAuthorizedUtcTicks"] = committedEvent.AuthorizedAtUtc.Ticks;
        usage.MetaData["SandboxUsageExpiryUtcTicks"] = committedEvent.ExpiresAtUtc.Ticks;
        usage.MetaData[UsageCommitKey] = operationId.ToString("D");
        usage.MetaData[UsageCommitFingerprintKey] = fingerprint;
        var auditId = Identity(owner, "usage-audit:" + audit.Id);
        var auditRecord = Record(auditId, owner, "sandboxSubscriptionAudit", auditPayload);
        auditRecord.MetaData["SandboxUsageAuditKind"] = audit.Kind;
        var (auditHigh, auditLow) = AuditSequence(auditId);
        auditRecord.MetaData["SandboxUsageAuditSequenceHigh"] = auditHigh;
        auditRecord.MetaData["SandboxUsageAuditSequenceLow"] = auditLow;
        auditRecord.MetaData["SandboxUsageAuditOccurredUtcTicks"] = audit.OccurredAtUtc.Ticks;
        var expected = new Dictionary<Guid, Guid?>
        {
            [id] = subscriptionRevision, [eventId] = eventRevision,
            [daily.Id] = dayRevision, [monthly.Id] = monthRevision, [auditId] = null
        };
        var records = new List<IHolon> { subscriptionRecord, usage, daily, monthly, auditRecord };
        if (receipts != null)
        {
            foreach (var receipt in receipts)
            {
                // The ID is global so the same provider's immutable receipt cannot settle a second operation.
                var receiptKey = JsonSerializer.Serialize(new[] { receipt.Provider, receipt.ProviderRequestId });
                var receiptId = Identity(Guid.Empty, "provider-receipt:" + receiptKey);
                var receiptRecord = Record(receiptId, owner, "sandboxSubscriptionAudit",
                    JsonSerializer.Serialize(new { next.OperationId, next.ConsumingService, Receipt = receipt }));
                receiptRecord.MetaData["SandboxUsageAuditKind"] = "provider-receipt";
                receiptRecord.MetaData["SandboxUsageAuditOccurredUtcTicks"] = audit.OccurredAtUtc.Ticks;
                expected.Add(receiptId, null);
                records.Add(receiptRecord);
            }
        }
        token.ThrowIfCancellationRequested();
        var result = await manager.SaveConditionalSystemRecordsAsync(records, owner,
            new CosmicWriteOptions(operationId, expected), Authority);
        if (result == null || result.IsError || result.IsWarning)
        {
            var committed = await ReadOwnedRecordAsync(owner, eventId, "sandboxSubscriptionUsage", token);
            if (!IsExactUsageReplay(committed, operationId, fingerprint))
                throw new SubscriptionUsageConflictException(result?.Message ?? "The usage transaction was not acknowledged.");
            return ReadPayload<SubscriptionUsageEvent>(committed);
        }
        return committedEvent;
    }

    private static bool IsExactUsageReplay(IHolon record, Guid operationId, string fingerprint) =>
        record != null && record.MetaData.TryGetValue(UsageCommitKey, out var commit) &&
        Guid.TryParseExact(commit?.ToString(), "D", out var previousCommit) && previousCommit == operationId &&
        record.MetaData.TryGetValue(UsageCommitFingerprintKey, out var storedFingerprint) &&
        string.Equals(storedFingerprint?.ToString(), fingerprint, StringComparison.Ordinal);

    private static void ValidateBucket(SubscriptionUsageBucket bucket, Guid owner, string periodType, DateTime authorizedUtc)
    {
        var period = BucketPeriod(periodType, authorizedUtc);
        if (authorizedUtc.Kind != DateTimeKind.Utc || bucket == null || bucket.UserId != owner.ToString("D") ||
            bucket.PeriodType != periodType || bucket.Period != period)
            throw new ArgumentException("The usage bucket must match the authorization owner and UTC period.");
    }

    private async Task<IHolon> PrepareBucketAsync(Guid owner, string periodType, SubscriptionUsageEvent operation,
        SubscriptionUsageAuditEntry audit, Guid? expectedRevision, CancellationToken token)
    {
        const string type = "sandboxSubscriptionUsageBucket";
        var period = BucketPeriod(periodType, operation.AuthorizedAtUtc);
        var id = BucketId(owner, periodType, period);
        var stored = await ReadOwnedRecordAsync(owner, id, type, token);
        var revision = stored == null ? null : CosmicConcurrency.GetProviderRevisionId(stored, Authority);
        if (revision != expectedRevision || (stored != null && !revision.HasValue))
            throw new SubscriptionUsageConflictException("The sandbox usage bucket changed before commit.");
        var bucket = stored == null ? new SubscriptionUsageBucket
        {
            Id = owner.ToString("D") + ":" + periodType + ":" + period,
            UserId = owner.ToString("D"), PeriodType = periodType, Period = period
        } : ReadPayload<SubscriptionUsageBucket>(stored);
        ValidateBucket(bucket, owner, periodType, operation.AuthorizedAtUtc);
        SubscriptionUsageBucketAccounting.Apply(bucket, operation, audit, avatar: true);
        var payload = JsonSerializer.Serialize(bucket);
        var result = stored ?? Record(id, owner, type, payload);
        result.MetaData[PayloadKey] = payload;
        return result;
    }

    private static bool CanTransition(string previous, string next) => (previous, next) switch
    {
        (null, "authorized") => true,
        ("authorized", "executing" or "expired") => true,
        ("executing", "settled" or "recovery-required") => true,
        ("recovery-required", "recovery-required" or "settled" or "platform-exposure") => true,
        ("platform-exposure", "platform-settled") => true,
        ("settled", "settled") => true,
        _ => false
    };

    private static int Outstanding(string status) => status switch
    {
        null or "settled" or "expired" or "platform-exposure" or "platform-settled" => 0,
        "authorized" or "executing" or "recovery-required" => 1,
        _ => throw new ArgumentException("Unknown sandbox usage status.", nameof(status))
    };

    private static int ReadOutstandingUsage(IHolon record)
    {
        if (!record.MetaData.TryGetValue(OutstandingUsageKey, out var pending) ||
            !int.TryParse(pending?.ToString(), System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out var outstanding))
            throw new InvalidOperationException("The sandbox subscription has no valid reservation count.");
        return outstanding;
    }

    internal async Task<bool> RetireAsync(Guid owner, CancellationToken token)
    {
        if (owner == Guid.Empty) throw new ArgumentException("A sandbox avatar is required.", nameof(owner));
        var id = Identity(owner, "subscription");
        var observed = await ReadRecordAsync(owner, id, "sandboxSubscription", token);
        if (observed == null) return false;
        var (record, subscription) = observed.Value;
        if (!SandboxSubscriptionRules.IsIssuedFreeSubscription(subscription) ||
            !subscription.IsBillingAdmissionOpen || subscription.SandboxExpiresAtUtc > time.GetUtcNow().UtcDateTime)
            return false;
        var outstanding = ReadOutstandingUsage(record);
        if (outstanding != 0) return false;

        var revision = CosmicConcurrency.GetProviderRevisionId(record, Authority)
            ?? throw new InvalidOperationException("The sandbox subscription authority did not provide a revision.");
        var auditId = Identity(owner, "retirement-audit");
        var audit = Record(auditId, owner, "sandboxSubscriptionAudit", JsonSerializer.Serialize(subscription));
        var expected = new Dictionary<Guid, Guid?> { [id] = revision, [auditId] = null };
        var result = await manager.RetireConditionalSystemRecordAsync(record, audit, owner,
            new CosmicWriteOptions(Identity(owner, "retire:" + revision.ToString("D")), expected), Authority, token);
        if (result is { IsError: false, IsWarning: false }) return true;

        var current = await ReadRecordAsync(owner, id, "sandboxSubscription", token);
        if (current == null)
        {
            await ConfirmAuditAsync(owner, auditId, subscription.CreatedAt, subscription.SandboxExpiresAtUtc.Value, token);
            return true;
        }
        // Admission and retirement must compete on the same subscription revision.
        if (CosmicConcurrency.GetProviderRevisionId(current.Value.Record, Authority) != revision) return false;
        throw new InvalidOperationException(result?.Message ?? "The sandbox subscription did not retire.");
    }

    private async Task ConfirmAuditAsync(Guid owner, Guid auditId, DateTime createdUtc, DateTime expiresUtc,
        CancellationToken token)
    {
        var audit = await ReadAsync(owner, auditId, "sandboxSubscriptionAudit", token);
        if (audit == null)
            throw new InvalidOperationException("The sandbox subscription activation audit is missing.");
        ConfirmIssuance(audit, createdUtc, expiresUtc);
    }

    private async Task<SubscriptionRecord> ReadAsync(Guid owner, Guid id, string recordType, CancellationToken token) =>
        (await ReadRecordAsync(owner, id, recordType, token))?.Subscription;

    private async Task<(IHolon Record, SubscriptionRecord Subscription)?> ReadRecordAsync(
        Guid owner, Guid id, string recordType, CancellationToken token)
    {
        var record = await ReadOwnedRecordAsync(owner, id, recordType, token);
        if (record == null) return null;
        var subscription = ReadPayload<SubscriptionRecord>(record);
        if (subscription.UserId != owner.ToString("D"))
            throw new InvalidOperationException("The sandbox subscription payload has the wrong owner.");
        if (recordType == "sandboxSubscription" &&
            (!record.MetaData.TryGetValue(ExpiryKey, out var rawExpiry) ||
             !long.TryParse(rawExpiry?.ToString(), System.Globalization.NumberStyles.None,
                 System.Globalization.CultureInfo.InvariantCulture, out var expires) ||
             expires != subscription.SandboxExpiresAtUtc?.Ticks))
            throw new InvalidOperationException("The sandbox subscription expiry metadata disagrees with its payload.");
        return (record, subscription);
    }

    private async Task<IHolon> ReadOwnedRecordAsync(
        Guid owner, Guid id, string recordType, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var loaded = await manager.LoadHolonForWriteAsync(id, owner, Authority);
        if (loaded?.ErrorCode == OASISResultErrorCodes.RecordNotFound && loaded.Exception == null)
            return null;

        var record = loaded?.Result?.Record;
        if (loaded == null || loaded.IsError || loaded.IsWarning || record == null ||
            record.CreatedByAvatarId != owner || record.IsPublic ||
            record.MetaData == null || !record.MetaData.TryGetValue(RecordTypeKey, out var type) ||
            type?.ToString() != recordType || !record.MetaData.ContainsKey(PayloadKey))
            throw new InvalidOperationException("The sandbox subscription authority returned an invalid record.");

        return record;
    }

    private static T ReadPayload<T>(IHolon record) where T : class =>
        JsonSerializer.Deserialize<T>(record.MetaData[PayloadKey]?.ToString() ?? "") ??
        throw new InvalidOperationException("The sandbox accounting record has no payload.");

    private static void ConfirmIssuance(SubscriptionRecord existing, DateTime createdUtc, DateTime expiresUtc)
    {
        if (!SandboxSubscriptionRules.IsIssuedFreeSubscription(existing) ||
            existing.CreatedAt != createdUtc || existing.SandboxExpiresAtUtc != expiresUtc)
            throw new SubscriptionUsageConflictException("Sandbox issuance cannot replace an existing subscription or change its lifetime.");
    }

    private static Holon Record(Guid id, Guid owner, string type, string payload) => new()
    {
        Id = id,
        Name = type,
        CreatedByAvatarId = owner,
        IsPublic = false,
        MetaData = new Dictionary<string, object> { [RecordTypeKey] = type, [PayloadKey] = payload }
    };

    private static string BucketPeriod(string type, DateTime utc) =>
        utc.ToString(type == "day" ? "yyyy-MM-dd" : "yyyy-MM", System.Globalization.CultureInfo.InvariantCulture);

    private static Guid BucketId(Guid owner, string type, string period) =>
        Identity(owner, "bucket:" + type + ":" + period);

    private static Guid UsageId(string operationId) =>
        new(SHA256.HashData(Encoding.UTF8.GetBytes($"sandbox-accounting-usage-v1:{Guid.ParseExact(operationId, "D"):D}")).AsSpan(0, 16));

    private static Guid Identity(Guid owner, string purpose) =>
        new(SHA256.HashData(Encoding.UTF8.GetBytes($"sandbox-accounting-v1:{owner:D}:{purpose}")).AsSpan(0, 16));
}
