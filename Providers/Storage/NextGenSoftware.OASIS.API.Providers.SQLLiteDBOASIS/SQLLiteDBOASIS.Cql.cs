using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS.Persistence.Repositories;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS;

public partial class SQLLiteDBOASIS : ICosmicQueryStorageProvider, ICosmicQueryExplainProvider, ICosmicNativeReadProvider
{
    CosmicNativeReadDialect ICosmicNativeReadProvider.NativeReadDialect => CosmicNativeReadDialect.SqliteSql;

    /// <summary>Q58: a raw SQLite SELECT confined to the plan's visible rows by a SQLite authorizer.</summary>
    public Task<OASISResult<IReadOnlyList<System.Guid>>> ExecuteNativeReadAsync<T>(CosmicQueryPlan<T> visible, CosmicNativeRead read,
        int maximumResults, CancellationToken cancellationToken) where T : IHolon
        => ((HolonRepository)_holonRepository).ExecuteNativeReadAsync(visible, read, maximumResults, cancellationToken);

    Core.Enums.ProviderType ICosmicQueryStorageProvider.QueryProviderType => Core.Enums.ProviderType.SQLLiteDBOASIS;
    CosmicQueryCapabilities ICosmicQueryStorageProvider.QueryCapabilities => CqlCapabilities;

    /// <summary>Exact immutable native predicate contract; it grants no caller authorization.</summary>
    public static CosmicQueryCapabilities CqlCapabilities => SqliteCqlContract.Capabilities;

    /// <summary>Native leaf-row execution of an admitted SQLite-only plan. WEB4 authorization is a separate required boundary.</summary>
    public Task<OASISResult<IReadOnlyList<IHolon>>> ExecuteCosmicQueryAsync<T>(CosmicQueryPlan<T> plan,
        int maximumResults = 100, CancellationToken cancellationToken = default) where T : IHolon
        => ((HolonRepository)_holonRepository).ExecuteCosmicQueryAsync(plan, maximumResults, cancellationToken);

    public Task<OASISResult<CosmicQueryExplanation>> ExplainCosmicQueryAsync<T>(CosmicQueryPlan<T> plan,
        int maximumResults = 100, CancellationToken cancellationToken = default) where T : IHolon
        => ((HolonRepository)_holonRepository).ExplainCosmicQueryAsync(plan, maximumResults, cancellationToken);
}
