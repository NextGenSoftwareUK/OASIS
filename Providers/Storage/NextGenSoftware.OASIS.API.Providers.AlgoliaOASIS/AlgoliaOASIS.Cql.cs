using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.Providers.AlgoliaOASIS
{
    /// <summary>Native CQL: bounded lookup of public holons by identity through Algolia's exact object read.</summary>
    public partial class AlgoliaOASIS : NextGenSoftware.OASIS.API.Core.Interfaces.IPrivateAccountStore, ICosmicQueryStorageProvider
    {
        public global::NextGenSoftware.OASIS.API.Core.Enums.ProviderType QueryProviderType => ProviderType.Value;
        public CosmicQueryCapabilities QueryCapabilities => BoundedIdentityCqlCompiler.Capabilities;

        public Task<OASISResult<IReadOnlyList<IHolon>>> ExecuteCosmicQueryAsync<T>(CosmicQueryPlan<T> plan,
            int maximumResults = 100, CancellationToken cancellationToken = default) where T : IHolon
            => new BoundedPublicKeyValueQuery(ProviderType.Value,
                    (id, token) => ReadDocJsonAsync(IdxHolons, id.ToString(), token), 4)
                .ExecuteAsync(plan, maximumResults, IsProviderActivated, IsVersionControlEnabled, cancellationToken);
    }
}
