using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.Repositories;
using NextGenSoftware.OASIS.Common;
namespace NextGenSoftware.OASIS.API.Providers.MongoDBOASIS;
public partial class MongoDBOASIS:ICosmicHistoricalVersionStorageProvider
{
    public Task<OASISResult<IReadOnlyList<IHolon>>> ReadCosmicHistoricalVersionsAsync(IHolon current,int minimumVersion,int maximumPayloadBytes,CancellationToken cancellationToken=default)
        =>ReadHistoricalWindowAsync(current,minimumVersion,maximumPayloadBytes,cancellationToken);
    private Task<OASISResult<IReadOnlyList<IHolon>>> ReadHistoricalWindowAsync(IHolon current,int minimumVersion,int maximumPayloadBytes,CancellationToken token,MongoHeldTransactionCommands held=null)
        =>ExecuteSelectedCqlAsync(async()=>
        {
            if(current==null||current.Id==Guid.Empty||minimumVersion<1||minimumVersion>=current.Version||current.Version-minimumVersion>1000||maximumPayloadBytes<1||maximumPayloadBytes>33554432)
                return SelectedCqlFailure<IReadOnlyList<IHolon>>("COSMIC_AS_OF_INVALID","A bounded exact native historical version window is required.");
            if(!IsProviderActivated||_holonRepository is not HolonRepository repository)
                return SelectedCqlFailure<IReadOnlyList<IHolon>>("CQL_PROVIDER_NOT_READY","Activate MongoDB before historical reads.");
            if(held!=null&&(!ReferenceEquals(repository,held.Repository)||!held.Access.CanRead(current)))
                return SelectedCqlFailure<IReadOnlyList<IHolon>>("COSMIC_TRANSACTION_SCOPE_INVALID","The historical owner changed its source or current-record grant.");
            var rows=await repository.ReadHistoricalWindowAsync(current,minimumVersion,maximumPayloadBytes,token,held?.Session,held?.Remaining()).ConfigureAwait(false);
            return new OASISResult<IReadOnlyList<IHolon>>(rows){IsLoaded=true,LoadedCount=rows.Count};
        });
}
