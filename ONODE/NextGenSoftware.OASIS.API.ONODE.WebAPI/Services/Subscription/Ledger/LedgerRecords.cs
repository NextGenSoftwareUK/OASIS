using System;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription.Ledger;

/// <summary>A provider receipt attributed to one operation (was a raw document in subscription_usage_receipts).</summary>
public sealed class UsageReceiptRecord
{
    public string Id { get; set; }
    public string OperationId { get; set; }
    public string UserId { get; set; }
    public string ConsumingService { get; set; }
    public string Provider { get; set; }
    public string ProviderRequestId { get; set; }
    public DateTime OccurredAtUtc { get; set; }
}

/// <summary>The opening-balance gate: the completion marker (<see cref="UsageMigrationRecord.MarkerId"/>), the reviewed plan
/// (<see cref="UsageMigrationRecord.PlanId"/>) and each imported batch share this shape (was subscription_usage_migrations).</summary>
public sealed class UsageMigrationRecord
{
    public const string MarkerId = "v1-opening-balance";
    public const string PlanId = "v1-plan";
    public static string BatchId(string migrationId, int batchIndex) => "v1-batch:" + migrationId + ":" + batchIndex;

    public string Id { get; set; }
    public string MigrationId { get; set; }
    public string InitializationMode { get; set; }
    public string SourceDigest { get; set; }
    public string EvidenceSha256 { get; set; }
    public string Actor { get; set; }
    public int BatchCount { get; set; }
    public int BatchIndex { get; set; }
    public long AppliedBatches { get; set; }
    public string ManifestJson { get; set; }
    public string Signature { get; set; }
    public DateTime? StartedAtUtc { get; set; }
    public DateTime? ImportedAtUtc { get; set; }
    public DateTime? CompletedAtUtc { get; set; }
}
