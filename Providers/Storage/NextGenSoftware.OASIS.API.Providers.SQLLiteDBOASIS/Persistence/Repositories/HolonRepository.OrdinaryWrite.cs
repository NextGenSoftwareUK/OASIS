using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.Core.Serialization;
using NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS.Entities;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS.Persistence.Repositories;

public partial class HolonRepository
{
    private OASISResult<IEnumerable<IHolon>> SaveOrdinaryGraph(IEnumerable<IHolon> roots,bool children,bool recursive,int depth,int initialDepth=0)
    {
        PreparedGraph graph=null;SqliteTransaction native=null;IDbContextTransaction enlisted=null;
        var opened=false;var commitEntered=false;var known=false;var rollbackFailed=false;var admitted=false;
        Exception failure=null;OASISResult<IEnumerable<IHolon>> result=null;
        void Record(Exception cause)=>failure=failure==null ? cause:new AggregateException(failure,cause);
        try
        {
            graph=PrepareGraph(roots,children,recursive,depth,initialDepth,callerSave:true);
            if(_dbContext.Database.CurrentTransaction!=null || _dbContext.ChangeTracker.HasChanges())
                throw new InvalidOperationException("An ordinary graph save must own its transaction and cannot commit unrelated pending changes.");
            admitted=true;
            _dbContext.Database.OpenConnection();opened=true;
            var connection=(SqliteConnection)_dbContext.Database.GetDbConnection();
            native=connection.BeginTransaction(deferred:false);
            enlisted=_dbContext.Database.UseTransaction(native);
            var ids=graph.Models.Select(model=>model.Id).ToArray();
            using var concrete=OpenConcreteReadScope(pointOnly:true);
            var observed=concrete.PointRows.AsNoTracking().Where(row=>ids.Contains(row.Id)).ToArray()
                .Select(concrete.HydratePoint).ToDictionary(row=>row.Id);
            for(var index=0;index<graph.Models.Count;index++)
            {
                observed.TryGetValue(graph.Models[index].Id,out var previous);
                PreserveExistingConcreteRoute(graph.Nodes[index],graph.Models[index],previous,concrete);
            }
            foreach(var model in graph.Models)
                Core.Holons.OChain.OChainRepair.Require(Guid.Parse(model.Id),()=>observed.TryGetValue(model.Id,out var stored)?GetHolonFromEntity(stored):null);
            ValidateSaveLifecycle(graph.Models,observed);
            var history=_versionControlEnabled();
            for(var index=0;index<graph.Models.Count;index++)
            {
                observed.TryGetValue(graph.Models[index].Id,out var previous);
                ResolveOrdinaryRoleManifest(graph.Nodes[index],graph.Models[index],previous);
                graph.Models[index]=AddOrUpdateHolon(graph.Models[index],false,
                    history ? prior=>ArchiveHolonRevision(connection,native,prior):null,
                    previous!=null && HasConcreteRoute(previous) ? previous:null);
            }
            _dbContext.SaveChanges();
            foreach(var model in graph.Models)concrete.MoveCapturedWrittenPayload(model);
            concrete.ValidateWrittenPayloads(graph.Models);
            var acknowledged=CommittedGraph(graph);
            commitEntered=true;enlisted.Commit();
            result=new OASISResult<IEnumerable<IHolon>>(acknowledged){IsSaved=true,SavedCount=graph.Models.Count};known=true;
            graph.Publish();
        }
        catch(Exception cause){Record(cause);}
        if(native!=null && !commitEntered)
        {try{native.Rollback();}catch(Exception cause){rollbackFailed=true;Record(cause);}}
        foreach(var resource in new IDisposable[]{enlisted,native})
        {try{resource?.Dispose();}catch(Exception cause){Record(cause);}}
        if(opened){try{_dbContext.Database.CloseConnection();}catch(Exception cause){Record(cause);}}
        if(failure!=null)
        {
            if(known)
            {result.IsWarning=true;result.WarningCount++;result.Exception=failure;result.Message="The graph committed, but caller publication or SQLite cleanup failed.";}
            else
            {
                if(admitted)failure=HolonSaveFailure(graph?.Models ?? new(),commitEntered || rollbackFailed,failure,true);
                result=new OASISResult<IEnumerable<IHolon>> {IsError=true,ErrorCount=1,IsSaved=false,Exception=failure,
                    ErrorCode=commitEntered || rollbackFailed ? "SQLITE_WRITE_RECONCILIATION_REQUIRED":failure is NextGenSoftware.OASIS.API.Core.Helpers.StorageLifecycleConflictException?NextGenSoftware.OASIS.API.Core.Helpers.StorageLifecycleConflictException.ErrorCode:"SQLITE_GRAPH_WRITE_FAILED",
                    Message=commitEntered || rollbackFailed ? "Reconcile the original graph write before another mutation.":"The graph write did not commit: "+failure.GetBaseException().Message};
            }
        }
        return result;
    }

    private static bool HasConcreteRoute(HolonModel row)
    {
        var values=OasisJson.ParseStoredObject(row.MetaDataJson);
        return values.Property(CosmicConcreteTypeRoute.MetadataKey)!=null;
    }
    private void PreserveExistingConcreteRoute(PlannedHolonWrite write,HolonModel model,HolonModel previous,ConcreteReadScope concrete)
    {
        var incoming=CosmicConcreteTypeRoute.ReadFrom(write.Snapshot);
        if(incoming.IsError)throw new InvalidDataException(incoming.Message,incoming.Exception);
        var actual=previous==null?null:CosmicConcreteTypeRoute.ReadFrom(GetHolonFromEntity(previous));
        if(actual?.IsError==true)throw new InvalidDataException(actual.Message,actual.Exception);
        var route=actual?.Result;
        if(route==null)
        {
            if(incoming.Result!=null)throw new NotSupportedException("A new concrete route requires an explicit trusted captured conditional model write.");
            return;
        }
        if(incoming.Result!=null&&!incoming.Result.SameRoute(route))
            throw new InvalidDataException("An existing native concrete route is immutable.");
        // A legacy detached update may omit protected routing metadata. The
        // actual stored route determines BOTH route and discriminator from this
        // same native owner's enrolled catalog before lifecycle/persistence.
        // Explicit conflicting discriminator values remain real errors.
        StampCapturedConcreteValues(write.Snapshot,model,route,concrete.RequireConcreteCatalog());
    }

    private static void ResolveOrdinaryRoleManifest(PlannedHolonWrite write,HolonModel model,HolonModel previous)
    {
        var field=nameof(Holon.ChildRoleManifestJson);
        string storedManifest=null;
        if(previous!=null)
        {
            var stored=OasisJson.ParseStoredObject(previous.PersistentValueJson).Property(field);
            if(stored!=null)
            {
                if(stored.Value.Type!=JTokenType.String)
                    throw new InvalidDataException("Stored child-role observation must be canonical manifest JSON.");
                storedManifest=(string)stored.Value;
            }
        }
        // The immediate transaction protects this observation. Selected writes
        // capture logical roles; root-only writes preserve the existing owner.
        var resolved=HolonChildRolePersistence.Resolve(write,HolonChildRoleWriteKind.SourceSave,
            previous!=null,storedManifest);
        var values=OasisJson.ParseStoredObject(model.PersistentValueJson);
        if(resolved==null)values.Remove(field);else values[field]=resolved;
        model.PersistentValueJson=values.ToString(Formatting.None);
        write.Snapshot.ChildRoleManifestJson=resolved;
    }
}
