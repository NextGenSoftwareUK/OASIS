using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Services.Subscriptions;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription;

internal sealed partial class HolonSandboxSubscriptionIssuance
{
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
        Versioned<SubscriptionRecord> subscription = observed.HasValue
            ? new(observed.Value.Subscription, RequiredRevision(observed.Value.Record))
            : null;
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

        if (subscription == null && versionedUsage == null) return null;
        if (subscription == null && Outstanding(versionedUsage.Value.Status) != 0)
            throw new InvalidOperationException("An unresolved usage operation lost its sandbox subscription.");
        // Terminal operations can be replayed after retirement without creating another subscription.
        var periodAnchor = versionedUsage?.Value.AuthorizedAtUtc ?? authorizedUtc;
        var day = await ReadBucketAsync(owner, "day", periodAnchor, token);
        var month = await ReadBucketAsync(owner, "month", periodAnchor, token);
        return new UsageSnapshot(subscription, versionedUsage, day, month);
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
        var result = await NextGenSoftware.OASIS.API.Core.Configuration.HolonReplicationRoutes.RunAuthorityOnlyAsync(() =>
                manager.SaveConditionalSystemRecordsAsync(records, owner,
            new CosmicWriteOptions(operationId, expected), Authority));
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
}
