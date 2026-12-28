using System;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS.Persistence.Repositories;

namespace NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS;

public partial class SQLLiteDBOASIS : IHolonPurgeProvider
{
    public override Task<HolonPurgeSubject> GetPurgeSubjectAsync(Guid holonId, CancellationToken cancellationToken)
        => PurgeRepository().GetPurgeSubjectAsync(holonId, cancellationToken);

    public override Task<HolonPurgeStoreOutcome> PurgeHolonAsync(Guid holonId, CancellationToken cancellationToken)
        => PurgeRepository().PurgeHolonAsync(holonId, cancellationToken);

    private HolonRepository PurgeRepository()
        => IsProviderActivated ? (HolonRepository)_holonRepository : throw new InvalidOperationException("The SQLite provider is not activated.");
}
