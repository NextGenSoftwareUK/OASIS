using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Neo4j.Driver;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;
namespace NextGenSoftware.OASIS.API.Providers.Neo4jOASIS;
public partial class Neo4jOASIS:ICosmicHistoricalVersionStorageProvider
{
    public Task<OASISResult<IReadOnlyList<IHolon>>> ReadCosmicHistoricalVersionsAsync(IHolon current,int minimumVersion,int maximumPayloadBytes,CancellationToken cancellationToken=default)
        =>ReadHistoricalWindowAsync(current,minimumVersion,maximumPayloadBytes,cancellationToken);
    private async Task<OASISResult<IReadOnlyList<IHolon>>> ReadHistoricalWindowAsync(IHolon current,int minimumVersion,int maximumPayloadBytes,CancellationToken token,NeoHeldTransactionCommands held=null)
    {
        try
        {
            if(current==null||current.Id==Guid.Empty||minimumVersion<1||minimumVersion>=current.Version||current.Version-minimumVersion>1000||maximumPayloadBytes<1||maximumPayloadBytes>33554432)
                return new(){IsError=true,ErrorCode="COSMIC_AS_OF_INVALID",Message="A bounded exact historical version window is required."};
            if(held!=null&&(!IsQuerySourceActivated||!ReferenceEquals(_driver,held.Driver)||!held.Access.CanRead(current)))
                return new(){IsError=true,ErrorCode="COSMIC_TRANSACTION_SCOPE_INVALID",Message="The historical owner changed its source or current-record grant."};
            using var budget=new NeoCqlReadBudget(maximumPayloadBytes,token);budget.Check();
            await using var lease=held==null?await LeaseCqlReadAsync(budget.Token).ConfigureAwait(false):null;
            using var session=held==null?lease.Driver.AsyncSession(config=>config.WithDefaultAccessMode(AccessMode.Read).WithFetchSize(1)):null;
            using var owned=held==null?await session.BeginTransactionAsync(config=>config.WithTimeout(TimeSpan.FromSeconds(30))).ConfigureAwait(false):null;
            var transaction=held?.Transaction??owned;
            var cursor=await transaction.RunAsync("MATCH (v:OasisRecordVersion {Kind:'Holon',RecordId:$id}) WHERE v.Version >= $minimum AND v.Version < $current "
                +"RETURN v.Version AS version,CASE WHEN size(v.SnapshotJson)<=$maximum THEN v.SnapshotJson ELSE null END AS snapshot ORDER BY version DESC LIMIT $limit",
                new{id=current.Id.ToString(),minimum=minimumVersion,current=current.Version,maximum=maximumPayloadBytes,limit=current.Version-minimumVersion+1}).ConfigureAwait(false);
            var rows=new List<IHolon>();var versions=new HashSet<int>();long bytes=0;
            while(true)
            {
                budget.Check();if(!await cursor.FetchAsync().ConfigureAwait(false))break;budget.Check();
                var version=cursor.Current["version"].As<int>();var text=cursor.Current["snapshot"].As<string>();
                if(version<minimumVersion||version>=current.Version||!versions.Add(version)||string.IsNullOrWhiteSpace(text))
                    throw new InvalidDataException("The native historical identity/version envelope is invalid.");
                bytes+=Encoding.UTF8.GetByteCount(text);
                if(rows.Count>=1000||bytes>maximumPayloadBytes)throw new NeoCqlLimitException("Historical snapshots exceed their native payload bound.");
                var record=OasisJson.DeserializeStored<Holon>(text);
                if(record==null||record.Id!=current.Id||record.Version!=version)
                    throw new InvalidDataException("The archived snapshot differs from its native identity/version index.");
                rows.Add(record);
            }
            budget.Check();if(owned!=null){await owned.CommitAsync().ConfigureAwait(false);budget.Check();}
            return new OASISResult<IReadOnlyList<IHolon>>(rows){IsLoaded=true,LoadedCount=rows.Count};
        }
        catch(Exception cause)
        {return new(){IsError=true,ErrorCount=1,ErrorCode=cause is OperationCanceledException?"CQL_QUERY_CANCELLED":cause is NeoCqlLimitException?"CQL_QUERY_LIMIT":"COSMIC_AS_OF_UNAVAILABLE",Message="The native historical window could not be read.",Exception=cause};}
    }
}
