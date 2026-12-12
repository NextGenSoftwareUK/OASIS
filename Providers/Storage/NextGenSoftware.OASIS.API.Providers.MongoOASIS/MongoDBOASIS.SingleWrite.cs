using System;
using System.Linq;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.Helpers;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.Providers.MongoDBOASIS;

public partial class MongoDBOASIS
{
    private async Task<OASISResult<IHolon>> SaveSingleCapturedHolonAsync(IHolon source, bool children, bool recursive, int depth, bool synchronous)
    {
        var admitted = false;
        try
        {
            // One detached admission owns scalar values and selected membership. Routing
            // cannot inspect caller getters again to choose the native mutation owner.
            var graph = HolonGraphWritePlan.CreateForSave(new[] { source }, children, recursive, depth, 0);
            admitted = true;
            async Task<OASISResult<IHolon>> SaveCapturedGraph()
            {
                var saved=await SaveGraphsAtomicAsync(graph.Roots,children,recursive,depth,0,capturedGraph:graph).ConfigureAwait(false);
                return new OASISResult<IHolon>{Result=saved.IsError?null:saved.Result.Single(),IsError=saved.IsError,
                    IsSaved=saved.IsSaved,IsWarning=saved.IsWarning,WarningCount=saved.WarningCount,SavedCount=saved.SavedCount,
                    ErrorCount=saved.ErrorCount,Message=saved.Message,Exception=saved.Exception,ErrorCode=saved.ErrorCode,MetaData=saved.MetaData};
            }
            if(graph.Nodes.Count>1)return await SaveCapturedGraph().ConfigureAwait(false);
            // A single record retains the native atomic replacement path, including
            // standalone Mongo support. Resolve by public identity, never caller audit flags.
            var node = graph.Nodes.Single();
            var entity = DataHelper.ConvertOASISHolonToMongoEntity(node.Snapshot, children);
            var previous = synchronous ? _holonRepository.GetHolon(entity.HolonId)
                : await _holonRepository.GetHolonAsync(entity.HolonId).ConfigureAwait(false);
            var proposedRoute=Core.Queries.CosmicConcreteTypeRoute.ReadFrom(node.Snapshot);
            var previousRoute=previous==null?null:Core.Queries.CosmicConcreteTypeRoute.ReadFrom(
                new Core.Holons.Holon{Id=previous.HolonId,MetaData=previous.MetaData});
            if(proposedRoute.IsError||previousRoute?.IsError==true)throw new System.IO.InvalidDataException("A concrete route marker is malformed.");
            if(proposedRoute.Result!=null||previousRoute?.Result!=null)return await SaveCapturedGraph().ConfigureAwait(false);
            PreserveCreationAuditFields(entity, previous);
            var mutation = await _holonRepository.SaveCapturedHolonAsync(entity,previous!=null,synchronous,
                preserveChildren:!children,childRoleWrite:node).ConfigureAwait(false);
            var result = DataHelper.ConvertMongoEntityToOASISHolon(mutation, children);
            if (!result.IsError && result.IsSaved)
            { PublishOrdinaryChildOwnership(new[] { node },
                new System.Collections.Generic.Dictionary<Guid,IHolon> { [node.Snapshot.Id]=result.Result }); }
            return result;
        }
        catch (Exception cause)
        {
            return new OASISResult<IHolon> { IsError = true, ErrorCount = 1, Exception = cause,
                ErrorCode = !admitted ? "HYPERDRIVE_PAYLOAD_INVALID" : cause is StorageIdentityAmbiguousException ? OASISResultErrorCodes.AmbiguousIdentity : null,
                Message = admitted ? "Mongo single holon save failed." : "Mongo single holon admission failed." };
        }
    }
}
