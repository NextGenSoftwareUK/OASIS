using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS.Persistence.Repositories;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS;
// Deliberately no storage SPI enrollment until all native owners are integrated.
public partial class SQLLiteDBOASIS : ICosmicConcreteTypeStorageProvider
{
    public Task<OASISResult<CosmicConcreteTypeCatalog>> ReadConcreteTypeCatalogAsync(CancellationToken cancellationToken=default)
    {
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            if(!IsProviderActivated)throw new InvalidOperationException("Activate the existing concrete authority before reading its catalog.");
            var settings=new SqliteConnectionStringBuilder(_ownConnectionString){Mode=SqliteOpenMode.ReadOnly,Pooling=false};
            using var connection=new SqliteConnection(settings.ToString());connection.Open();
            using var transaction=connection.BeginTransaction(deferred:true);
            using var budget=new SqliteCqlReadBudget(connection,cancellationToken);
            var identity=SqliteStorageIdentity.Read(connection,transaction);
            var storage=new SqliteConcreteTypeStorage(connection,transaction,identity,budget.Check);
            var catalog=storage.ReadCatalog();budget.Check();
            return Task.FromResult(new OASISResult<CosmicConcreteTypeCatalog>(catalog){IsLoaded=true});
        }
        catch(Exception cause)
        {
            return Task.FromResult(new OASISResult<CosmicConcreteTypeCatalog>{IsError=true,ErrorCount=1,
                ErrorCode=cause is OperationCanceledException?"COSMIC_CONCRETE_CATALOG_CANCELLED":"COSMIC_CONCRETE_CATALOG_UNAVAILABLE",
                Message="The existing actual SQLite concrete catalog could not be captured; no schema was created.",Exception=cause});
        }
    }

    /// <summary>Explicit trusted-host schema setup only. Never called by save,
    /// query, import, replica delivery, activation or an avatar-facing endpoint.</summary>
    public async Task<OASISResult<CosmicConcreteTypeRegistration>> RegisterConcreteTypeManifestAsync(
        CosmicConcreteTypeManifest manifest,CancellationToken cancellationToken=default)
    {
        if(manifest==null)return new(){IsError=true,ErrorCount=1,ErrorCode="COSMIC_CONCRETE_MANIFEST_INVALID",Message="A frozen concrete manifest is required."};
        cancellationToken.ThrowIfCancellationRequested();
        if(!IsProviderActivated||_appDataContext.Database.CurrentTransaction!=null||_appDataContext.ChangeTracker.HasChanges())
            return new(){IsError=true,ErrorCount=1,ErrorCode="COSMIC_CONCRETE_SCHEMA_OWNER_REQUIRED",Message="Explicit concrete setup requires an activated authority without an unrelated held transaction or pending context mutation."};
        // Reuse the existing explicit identity-initialization owner. Read and
        // ordinary Begin never initialize a missing identity as a side effect.
        var captured=await CaptureStorageIdentityAsync(cancellationToken).ConfigureAwait(false);
        if(captured.IsError||captured.Result==null)return new(){IsError=true,ErrorCount=1,
            ErrorCode=captured.ErrorCode,Message=captured.Message,Exception=captured.Exception};
        SqliteConnection connection=null;SqliteTransaction transaction=null;
        OASISResult<CosmicConcreteTypeRegistration> result=null;Exception failure=null;
        var commitEntered=false;var committed=false;
        void Record(Exception cause)=>failure=failure==null?cause:new AggregateException(failure,cause);
        try
        {
            var settings=new SqliteConnectionStringBuilder(_ownConnectionString){Mode=SqliteOpenMode.ReadWrite,Pooling=false};
            connection=new SqliteConnection(settings.ToString());await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            transaction=connection.BeginTransaction(deferred:false);
            using var budget=new SqliteCqlReadBudget(connection,cancellationToken);
            var actual=SqliteStorageIdentity.Read(connection,transaction);
            if(actual.BindingFingerprint!=captured.Result.BindingFingerprint)
                throw new InvalidOperationException("The schema owner changed physical storage after explicit identity capture.");
            var storage=new SqliteConcreteTypeStorage(connection,transaction,actual,budget.Check);
            var registered=storage.Register(manifest);budget.Check();
            result=new(registered){IsLoaded=true};
            commitEntered=true;transaction.Commit();committed=true;
        }
        catch(Exception cause){Record(cause);}
        if(transaction!=null&&!commitEntered)try{transaction.Rollback();}catch(Exception cause){Record(cause);}
        foreach(var resource in new IDisposable[]{transaction,connection})
            try{resource?.Dispose();}catch(Exception cause){Record(cause);}
        if(failure!=null)
        {
            if(committed)
            {result.IsWarning=true;result.WarningCount++;result.Exception=failure;result.Message="Concrete schema committed, but owned SQLite cleanup failed.";}
            else result=new(){IsError=true,ErrorCount=1,ErrorCode=commitEntered?"COSMIC_CONCRETE_SCHEMA_RECONCILIATION_REQUIRED":"COSMIC_CONCRETE_SCHEMA_FAILED",
                Message=commitEntered?"Reconcile the actual catalog before another schema mutation.":"The concrete schema transaction did not commit.",Exception=failure};
        }
        return result;
    }
}
