// FROZEN BASELINE: copy of ONODE/NextGenSoftware.OASIS.API.ONODE.WebAPI/Services/Subscription/SubscriptionLedgerMetrics.cs at commit 7d394d8166 (last raw-MongoDB billing code, before the holon ledger port). Namespace and class names are the only edits.
// Used ONLY by the holon billing benchmark as the 'old' side of the comparison. Never reference from production code; do not edit.
using System.Diagnostics.Metrics;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Benchmarks.FrozenRawMongoBaseline
{
    public static class SubscriptionLedgerMetrics
    {
        public static readonly Meter Meter = new("OASIS.WEB4.SubscriptionLedger", "1.0.0");
        public static readonly Histogram<double> Duration = Meter.CreateHistogram<double>("subscription.ledger.operation.duration", "ms");
        public static readonly Counter<long> Denied = Meter.CreateCounter<long>("subscription.ledger.denied");
        public static readonly Counter<long> Conflicts = Meter.CreateCounter<long>("subscription.ledger.conflicts");
        public static readonly Counter<long> Duplicates = Meter.CreateCounter<long>("subscription.ledger.duplicates");
        public static readonly Counter<long> Failures = Meter.CreateCounter<long>("subscription.ledger.failures");
        public static readonly Counter<long> RaceRetries = Meter.CreateCounter<long>("subscription.ledger.unique_race_retries");
        public static readonly Counter<long> PoolThreshold = Meter.CreateCounter<long>("subscription.ledger.pool_threshold");
        public static readonly Counter<long> ReservationOverruns = Meter.CreateCounter<long>("subscription.ledger.reservation_overruns");
    }
}
