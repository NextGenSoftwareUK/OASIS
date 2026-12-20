// FROZEN BASELINE: copy of ONODE/NextGenSoftware.OASIS.API.ONODE.WebAPI/Services/Subscription/SubscriptionAdminModels.cs at commit 7d394d8166 (last raw-MongoDB billing code, before the holon ledger port). Namespace and class names are the only edits.
// Used ONLY by the holon billing benchmark as the 'old' side of the comparison. Never reference from production code; do not edit.
using System;
using System.Collections.Generic;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Benchmarks.FrozenRawMongoBaseline
{
    public sealed class SubscriptionAdminSnapshot
    {
        public DateTime FromUtc { get; set; }
        public DateTime ToUtc { get; set; }
        public long Customers { get; set; }
        public long ActiveSubscriptions { get; set; }
        public long UsageOperations { get; set; }
        public long FailedOperations { get; set; }
        public long SettledUnits { get; set; }
        public decimal UsageCostUsd { get; set; }
        public decimal RevenueUsd { get; set; }
        public IReadOnlyDictionary<string, decimal> RevenueByCurrency { get; set; }
        public decimal GrossMarginUsd => RevenueUsd - UsageCostUsd;
        public IReadOnlyDictionary<string, long> SubscriptionsByPlan { get; set; }
        public IReadOnlyDictionary<string, long> OperationsByProvider { get; set; }
        public IReadOnlyDictionary<string, long> OperationsByModel { get; set; }
        public IReadOnlyDictionary<string, long> OperationsByStatus { get; set; }
    }

    public sealed class SubscriptionAdminPage<T>
    {
        public IReadOnlyList<T> Items { get; set; }
        public int Limit { get; set; }
        public string NextCursor { get; set; }
        public string NextId { get; set; }
    }
}
