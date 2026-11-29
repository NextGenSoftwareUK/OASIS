using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Neo4j.Driver;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;
namespace NextGenSoftware.OASIS.API.Providers.Neo4jOASIS;
public partial class Neo4jOASIS : ICosmicConcreteTypeStorageProvider
{
    public async Task<OASISResult<CosmicConcreteTypeCatalog>> ReadConcreteTypeCatalogAsync(CancellationToken token=default)
    {
        var gate=false;
        try
        {
            await _lifecycleGate.WaitAsync(token).ConfigureAwait(false);gate=true;
            if(!IsProviderActivated||_driver==null||_storageDriverEndpoint==null)
                throw new InvalidOperationException("Activate one native authority with a captured endpoint binding.");
            var endpoint=_storageDriverEndpoint;
            using var session=_driver.AsyncSession(config=>config.WithDefaultAccessMode(AccessMode.Read));
            using var transaction=await session.BeginTransactionAsync(config=>config.WithTimeout(TimeSpan.FromSeconds(30))).ConfigureAwait(false);
            void Check()=>token.ThrowIfCancellationRequested();Check();
            var cursor=await transaction.RunAsync("CALL db.info() YIELD id,name RETURN id,name").ConfigureAwait(false);
            var identity=ReadStorageIdentity(await cursor.ToListAsync().ConfigureAwait(false),endpoint);Check();
            var storage=new NeoConcreteTypeStorage(transaction,identity,Check);
            var catalog=await storage.ReadCatalogAsync().ConfigureAwait(false);Check();
            await transaction.RollbackAsync().ConfigureAwait(false);Check();
            return new(catalog){IsLoaded=true};
        }
        catch(Exception cause)
        {return new(){IsError=true,ErrorCount=1,ErrorCode=cause is OperationCanceledException?"COSMIC_CONCRETE_CATALOG_CANCELLED":"COSMIC_CONCRETE_CATALOG_UNAVAILABLE",Message="The actual native concrete catalogue could not be read; no schema was created.",Exception=cause};}
        finally{if(gate)_lifecycleGate.Release();}
    }
    public async Task<OASISResult<CosmicConcreteTypeRegistration>> RegisterConcreteTypeManifestAsync(
        CosmicConcreteTypeManifest manifest,CancellationToken token=default)
    {
        var gate=false;var schemaCommitEntered=false;var schemaCommitted=false;var catalogueCommitEntered=false;
        try
        {
            if(manifest==null)throw new ArgumentNullException(nameof(manifest));
            await _lifecycleGate.WaitAsync(token).ConfigureAwait(false);gate=true;
            if(!IsProviderActivated||_driver==null||_storageDriverEndpoint==null)
                throw new InvalidOperationException("Explicit schema registration requires one active native authority with a captured endpoint.");
            var endpoint=_storageDriverEndpoint;
            using var session=_driver.AsyncSession(config=>config.WithDefaultAccessMode(AccessMode.Write));
            // Neo forbids mixing schema and data writes in one transaction.
            // Commit the explicit idempotent constraints, then use the real
            // registry lock and full owned-definition proof for data admission.
            using(var schema=await session.BeginTransactionAsync(config=>config.WithTimeout(TimeSpan.FromSeconds(30))).ConfigureAwait(false))
            {
                foreach(var command in NeoConcreteTypeStorage.RegistrationSchemaCommands(manifest))
                {token.ThrowIfCancellationRequested();var schemaCursor=await schema.RunAsync(command).ConfigureAwait(false);await schemaCursor.ConsumeAsync().ConfigureAwait(false);}
                token.ThrowIfCancellationRequested();schemaCommitEntered=true;await schema.CommitAsync().ConfigureAwait(false);schemaCommitted=true;
            }
            using var transaction=await session.BeginTransactionAsync(config=>config.WithTimeout(TimeSpan.FromSeconds(30))).ConfigureAwait(false);
            void Check()=>token.ThrowIfCancellationRequested();Check();
            var cursor=await transaction.RunAsync("CALL db.info() YIELD id,name RETURN id,name").ConfigureAwait(false);
            var identity=ReadStorageIdentity(await cursor.ToListAsync().ConfigureAwait(false),endpoint);Check();
            var storage=new NeoConcreteTypeStorage(transaction,identity,Check);
            var registered=await storage.RegisterAfterSchemaAsync(manifest).ConfigureAwait(false);Check();
            var result=new OASISResult<CosmicConcreteTypeRegistration>(registered){IsLoaded=true};
            catalogueCommitEntered=true;await transaction.CommitAsync().ConfigureAwait(false);return result;
        }
        catch(Exception cause)
        {
            var result=new OASISResult<CosmicConcreteTypeRegistration>{IsError=true,ErrorCount=1,
                ErrorCode=catalogueCommitEntered||schemaCommitEntered?"COSMIC_CONCRETE_SCHEMA_RECONCILIATION_REQUIRED":"COSMIC_CONCRETE_SCHEMA_FAILED",
                Message=schemaCommitEntered?"Reconcile explicit native constraints and the actual catalogue before another schema mutation.":"Explicit native concrete schema setup did not complete.",Exception=cause};
            result.MetaData??=new();result.MetaData["cosmic.concrete.schema-constraints-state"]=schemaCommitted?"committed":schemaCommitEntered?"unknown":"not-committed";return result;
        }
        finally{if(gate)_lifecycleGate.Release();}
    }
}
