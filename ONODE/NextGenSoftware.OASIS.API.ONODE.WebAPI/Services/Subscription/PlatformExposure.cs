using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;
using NextGenSoftware.OASIS.API.DNA;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription
{
    public interface IPlatformExposureStore
    {
        Task<PlatformExposureScan> MoveUnknownOutcomeHoldsAsync(PlatformExposureConfig rules, DateTime now, int batchSize, CancellationToken cancellationToken);
        Task<PlatformExposureReport> GetPlatformExposureAsync(PlatformExposureConfig rules, int months, CancellationToken cancellationToken);
    }

    /// <summary>One hold the platform took over. ActualCostUsd stays null (unknown, not zero) until evidence arrives.</summary>
    public sealed class PlatformExposureRecord
    {
        [BsonId] public string OperationId { get; set; }
        public string UserId { get; set; }
        public string ConsumingService { get; set; }
        public string Endpoint { get; set; }
        public string PlanId { get; set; }
        public string GrantId { get; set; }
        public string Month { get; set; }
        [BsonRepresentation(BsonType.Decimal128)] public decimal HeldCostUsd { get; set; }
        [BsonRepresentation(BsonType.Decimal128)] public decimal HeldOverageUsd { get; set; }
        [BsonRepresentation(BsonType.Decimal128)] public decimal? ActualCostUsd { get; set; }
        public string Outcome { get; set; }
        public string Provider { get; set; }
        public DateTime MovedAtUtc { get; set; }
        public DateTime? ResolvedAtUtc { get; set; }
    }

    public sealed class PlatformExposureUserTotal
    {
        [BsonId] public string Id { get; set; }
        public string UserId { get; set; }
        public string Month { get; set; }
        [BsonRepresentation(BsonType.Decimal128)] public decimal MovedUsd { get; set; }
    }

    public sealed class PlatformExposureActivation
    {
        [BsonId] public string Id { get; set; }
        public DateTime ActivatedAtUtc { get; set; }
    }

    public sealed class PlatformExposureScan
    {
        public int Moved { get; set; }
        public decimal MovedUsd { get; set; }
        public int Flagged { get; set; }
        public Dictionary<string, decimal> MonthsOverThreshold { get; } = new();
    }

    public sealed class PlatformExposureReport
    {
        public DateTime? ActivatedAtUtc { get; set; }
        public List<PlatformExposureMonth> Months { get; set; } = new();
        public List<PlatformExposureReview> AwaitingAdministrator { get; set; } = new();
        public PlatformExposureDryRun ExistingHolds { get; } = new();
    }

    public sealed class PlatformExposureMonth
    {
        public string Month { get; set; }
        public int Operations { get; set; }
        public int Resolved { get; set; }
        public decimal UnresolvedHeldUsd { get; set; }
        public decimal ResolvedActualUsd { get; set; }
        /// <summary>Real cost where known, otherwise the amount held.</summary>
        public decimal ExposureUsd { get; set; }
    }

    public sealed class PlatformExposureReview
    {
        public string OperationId { get; set; }
        public string UserId { get; set; }
        public string Month { get; set; }
        public decimal HeldCostUsd { get; set; }
        public DateTime FlaggedAtUtc { get; set; }
        public string Reason { get; set; }
    }

    public sealed class PlatformExposureDryRun
    {
        public bool ApplyEnabled { get; set; }
        public int WouldMove { get; set; }
        public decimal WouldMoveUsd { get; set; }
        public int WouldFlag { get; set; }
        public decimal WouldFlagUsd { get; set; }
    }
}
