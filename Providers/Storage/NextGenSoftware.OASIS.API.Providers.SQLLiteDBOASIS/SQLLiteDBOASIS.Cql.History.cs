using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS.Persistence.Repositories;
using NextGenSoftware.OASIS.Common;
namespace NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS;
public partial class SQLLiteDBOASIS:ICosmicHistoricalVersionStorageProvider
{
    public Task<OASISResult<IReadOnlyList<IHolon>>> ReadCosmicHistoricalVersionsAsync(IHolon current,int minimumVersion,int maximumPayloadBytes,CancellationToken cancellationToken=default)
        =>!IsProviderActivated||_holonRepository is not HolonRepository repository
            ?Task.FromResult(new OASISResult<IReadOnlyList<IHolon>>{IsError=true,ErrorCode="CQL_PROVIDER_NOT_READY",Message="Activate SQLite before historical reads."})
            :repository.ReadHistoricalWindowAsync(current,minimumVersion,maximumPayloadBytes,cancellationToken);
}
