using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.QuickNodeOASIS
{
    /// <summary>Native CQL over the records ConfigureEvm stores on chain, using the shared Web3Core implementation.</summary>
    public partial class QuickNodeOASIS : ICosmicQueryStorageProvider
    {
        public global::NextGenSoftware.OASIS.API.Core.Enums.ProviderType QueryProviderType => ProviderType.Value;

        public CosmicQueryCapabilities QueryCapabilities => _evm?.QueryCapabilities
            ?? new CosmicQueryCapabilities(CosmicQueryFeatures.None, Array.Empty<CosmicQueryFieldCapability>());

        public Task<OASISResult<IReadOnlyList<IHolon>>> ExecuteCosmicQueryAsync<T>(CosmicQueryPlan<T> plan,
            int maximumResults = 100, CancellationToken cancellationToken = default) where T : IHolon
            => _evm != null ? _evm.ExecuteCosmicQueryAsync(plan, maximumResults, cancellationToken)
                : Task.FromResult(new OASISResult<IReadOnlyList<IHolon>>
                {
                    IsError = true, ErrorCount = 1, ErrorCode = "CQL_SOURCE_UNAVAILABLE",
                    Message = "Call ConfigureEvm before querying QuickNode."
                });
    }
}
