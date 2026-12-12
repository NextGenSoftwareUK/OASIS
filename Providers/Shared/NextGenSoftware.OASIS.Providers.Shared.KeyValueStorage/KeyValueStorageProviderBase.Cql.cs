using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage
{
    public abstract partial class KeyValueStorageProviderBase
    {
        /// <summary>
        /// Native CQL identity lookup over this provider's own record store, for derived providers that implement
        /// <see cref="ICosmicQueryStorageProvider"/>. Only public, readable holons are published; no collection scan.
        /// </summary>
        protected Task<OASISResult<IReadOnlyList<IHolon>>> ExecutePublicIdentityQueryAsync<T>(
            CosmicQueryPlan<T> plan, int maximumResults, CancellationToken cancellationToken) where T : IHolon
            => new BoundedPublicKeyValueQuery(ProviderType.Value,
                    (id, token) => Backend.GetAsync(RecordKey("holon", id), token), maximumConcurrentReads: 2)
                .ExecuteAsync(plan, maximumResults, IsProviderActivated, IsVersionControlEnabled, cancellationToken);
    }
}
