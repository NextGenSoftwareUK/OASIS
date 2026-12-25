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
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription;

internal sealed partial class HolonSandboxSubscriptionIssuance
{
    private readonly HolonManager manager;
    private readonly TimeProvider time;

    internal HolonSandboxSubscriptionIssuance(HolonManager manager, TimeProvider time)
    {
        this.manager = manager ?? throw new ArgumentNullException(nameof(manager));
        this.time = time ?? throw new ArgumentNullException(nameof(time));
    }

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
        var write = await NextGenSoftware.OASIS.API.Core.Configuration.HolonReplicationRoutes.RunAuthorityOnlyAsync(() =>
                manager.SaveConditionalSystemRecordsAsync(records, owner,
            new CosmicWriteOptions(Identity(owner, "activate"), expected), Authority));

        // A concurrent create or lost acknowledgement is safe only if the exact issuance is durable.
        var saved = await ReadAsync(owner, id, "sandboxSubscription", token);
        if (saved == null)
            throw new InvalidOperationException(write?.Message ?? "The sandbox subscription did not commit.");
        ConfirmIssuance(saved, createdUtc, expiresUtc);
        await ConfirmAuditAsync(owner, auditId, createdUtc, expiresUtc, token);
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
        var result = await NextGenSoftware.OASIS.API.Core.Configuration.HolonReplicationRoutes.RunAuthorityOnlyAsync(() =>
                manager.RetireConditionalSystemRecordAsync(record, audit, owner,
            new CosmicWriteOptions(Identity(owner, "retire:" + revision.ToString("D")), expected), Authority, token));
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
