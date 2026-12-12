using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Neo4j.Driver;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.Common;
namespace NextGenSoftware.OASIS.API.Providers.Neo4jOASIS;
public partial class Neo4jOASIS:ICosmicHistoricalVersionRetentionStorageProvider
{
    /// <summary>X08 retention: one owned write transaction locks the current Holon node, verifies its version, and
    /// detach-deletes only the selected OasisRecordVersion nodes strictly below it.</summary>
    public async Task<OASISResult<CosmicHistoricalVersionPrune>> PruneCosmicHistoricalVersionsAsync(IHolon current,IReadOnlyCollection<int> versions,CancellationToken cancellationToken=default)
    {
        if(current==null||current.Id==Guid.Empty||current.Version<2||versions==null||versions.Count==0||versions.Count>1000
            ||versions.Any(version=>version<1||version>=current.Version)||versions.Distinct().Count()!=versions.Count)
            return new(){IsError=true,ErrorCount=1,ErrorCode="COSMIC_HISTORY_PRUNE_INVALID",Message="A bounded set of archived versions below the current version is required."};
        if(!IsProviderActivated||_driver==null)
            return new(){IsError=true,ErrorCount=1,ErrorCode="CQL_PROVIDER_NOT_READY",Message="Activate Neo4j before history retention."};
        var gate=false;
        try
        {
            using var deadline=CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);deadline.CancelAfter(TimeSpan.FromSeconds(30));
            var token=deadline.Token;
            await _lifecycleGate.WaitAsync(token).ConfigureAwait(false);gate=true;
            return await ExecuteOwnedNeoMutationAsync<CosmicHistoricalVersionPrune>(async transaction=>
            {
                var found=await(await transaction.RunAsync("MATCH (h:Holon {Id:$id}) SET h.__oasisHolonLock=true REMOVE h.__oasisHolonLock RETURN h",
                    new{id=current.Id.ToString("D")}).ConfigureAwait(false)).ToListAsync().ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                if(found.Count!=1||IsConcreteLocator(found[0]["h"].As<Neo4j.Driver.INode>())||ReadHolonNode(found[0]["h"].As<Neo4j.Driver.INode>()).Version<current.Version)
                    return(new OASISResult<CosmicHistoricalVersionPrune>{IsError=true,ErrorCount=1,ErrorCode="COSMIC_HISTORY_PRUNE_CONFLICT",
                        Message="The native current record changed or no longer exists; re-read before pruning."},false);
                var rows=await(await transaction.RunAsync("MATCH (v:OasisRecordVersion {Kind:'Holon',RecordId:$id}) WHERE v.Version IN $versions AND v.Version < $current "
                    +"WITH v, v.Version AS version, size(v.SnapshotJson) AS bytes DETACH DELETE v RETURN version, bytes",
                    new{id=current.Id.ToString(),versions=versions.Select(version=>(long)version).ToList(),current=(long)current.Version}).ConfigureAwait(false)).ToListAsync().ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                var pruned=rows.Select(row=>row["version"].As<int>()).OrderBy(version=>version).ToArray();
                if(pruned.Distinct().Count()!=pruned.Length)throw new System.IO.InvalidDataException("A logical historical version is not unique.");
                return(new OASISResult<CosmicHistoricalVersionPrune>(new CosmicHistoricalVersionPrune(pruned,rows.Sum(row=>row["bytes"].As<long>()))){IsSaved=true},true);
            }).ConfigureAwait(false);
        }
        catch(Exception cause)
        {return new(){IsError=true,ErrorCount=1,ErrorCode=cause is OperationCanceledException?"CQL_QUERY_CANCELLED":"COSMIC_HISTORY_PRUNE_FAILED",Message="The native history prune did not commit.",Exception=cause};}
        finally{if(gate)_lifecycleGate.Release();}
    }
}
