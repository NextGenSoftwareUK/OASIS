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

internal sealed class HolonSandboxSubscriptionIssuance(HolonManager manager, TimeProvider time)
{
    private const ProviderType Authority = ProviderType.MongoDBOASIS;
    private const string RecordTypeKey = "oasisEntityType";
    private const string PayloadKey = "SandboxSubscriptionPayload";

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
        IHolon[] records =
        [
            Record(id, owner, "sandboxSubscription", payload),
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

    private async Task ConfirmAuditAsync(Guid owner, Guid auditId, DateTime createdUtc, DateTime expiresUtc,
        CancellationToken token)
    {
        var audit = await ReadAsync(owner, auditId, "sandboxSubscriptionAudit", token);
        if (audit == null)
            throw new InvalidOperationException("The sandbox subscription activation audit is missing.");
        ConfirmIssuance(audit, createdUtc, expiresUtc);
    }

    private async Task<SubscriptionRecord> ReadAsync(Guid owner, Guid id, string recordType, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var loaded = await manager.LoadHolonForWriteAsync(id, owner, Authority);
        if (loaded?.ErrorCode == OASISResultErrorCodes.RecordNotFound && loaded.Exception == null)
            return null;

        var record = loaded?.Result?.Record;
        if (loaded == null || loaded.IsError || loaded.IsWarning || record == null ||
            record.CreatedByAvatarId != owner || record.IsPublic ||
            record.MetaData == null || !record.MetaData.TryGetValue(RecordTypeKey, out var type) ||
            type?.ToString() != recordType || !record.MetaData.TryGetValue(PayloadKey, out var payload))
            throw new InvalidOperationException("The sandbox subscription authority returned an invalid record.");

        var subscription = JsonSerializer.Deserialize<SubscriptionRecord>(payload?.ToString() ?? "");
        if (subscription?.UserId != owner.ToString("D"))
            throw new InvalidOperationException("The sandbox subscription payload has the wrong owner.");
        return subscription;
    }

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

    private static Guid Identity(Guid owner, string purpose) =>
        new(SHA256.HashData(Encoding.UTF8.GetBytes($"sandbox-accounting-v1:{owner:D}:{purpose}")).AsSpan(0, 16));
}
