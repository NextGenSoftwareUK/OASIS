using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.Repositories;
using NextGenSoftware.OASIS.Common;
namespace NextGenSoftware.OASIS.API.Providers.MongoDBOASIS;
public partial class MongoDBOASIS:ICosmicHistoricalVersionRetentionStorageProvider
{
    public async Task<OASISResult<CosmicHistoricalVersionPrune>> PruneCosmicHistoricalVersionsAsync(IHolon current,IReadOnlyCollection<int> versions,CancellationToken cancellationToken=default)
    {
        if(current==null||current.Id==Guid.Empty||current.Version<2||versions==null||versions.Count==0||versions.Count>1000
            ||versions.Any(version=>version<1||version>=current.Version)||versions.Distinct().Count()!=versions.Count)
            return new(){IsError=true,ErrorCount=1,ErrorCode="COSMIC_HISTORY_PRUNE_INVALID",Message="A bounded set of archived versions below the current version is required."};
        if(!IsProviderActivated||_holonRepository is not HolonRepository repository)
            return new(){IsError=true,ErrorCount=1,ErrorCode="CQL_PROVIDER_NOT_READY",Message="Activate MongoDB before history retention."};
        try{return await repository.PruneHistoricalVersionsAsync(current,versions,cancellationToken).ConfigureAwait(false);}
        catch(Exception cause)
        {return new(){IsError=true,ErrorCount=1,ErrorCode=cause is OperationCanceledException?"CQL_QUERY_CANCELLED":"COSMIC_HISTORY_PRUNE_FAILED",Message="The native history prune did not commit.",Exception=cause};}
    }
}
