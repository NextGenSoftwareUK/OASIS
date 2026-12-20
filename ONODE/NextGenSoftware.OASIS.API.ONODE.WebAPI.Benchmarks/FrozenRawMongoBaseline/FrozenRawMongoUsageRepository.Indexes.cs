// FROZEN BASELINE: copy of ONODE/NextGenSoftware.OASIS.API.ONODE.WebAPI/Services/Subscription/MongoSubscriptionUsageRepository.Indexes.cs at commit 7d394d8166 (last raw-MongoDB billing code, before the holon ledger port). Namespace and class names are the only edits.
// Used ONLY by the holon billing benchmark as the 'old' side of the comparison. Never reference from production code; do not edit.
using System.Threading;
using MongoDB.Driver;
using NextGenSoftware.OASIS.API.Core.Services.Subscriptions;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Benchmarks.FrozenRawMongoBaseline
{
    public sealed partial class FrozenRawMongoUsageRepository
    {
        private static void EnsureSubscriptionIndexes<T>(IMongoCollection<T> collection, params CreateIndexModel<T>[] models)
            => VerifiedMongoIndexes.EnsureAsync(collection, models, CancellationToken.None).GetAwaiter().GetResult();
    }
}
