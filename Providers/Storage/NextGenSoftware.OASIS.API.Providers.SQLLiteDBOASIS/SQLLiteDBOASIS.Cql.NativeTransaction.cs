using System;
using System.Collections.Generic;
using System.Data;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using NativeProviderType=NextGenSoftware.OASIS.API.Core.Enums.ProviderType;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS.Persistence.Context;
using NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS.Persistence.Repositories;
using NextGenSoftware.OASIS.Common;
namespace NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS;

public partial class SQLLiteDBOASIS:ICosmicNativeTransactionIsolationStorageProvider
{

    public CosmicNativeTransactionIsolationLevel NativeIsolationLevel=>CosmicNativeTransactionIsolationLevel.Serializable;

    public async Task<OASISResult<ICosmicNativeTransactionCommands>> OpenCosmicNativeTransactionAsync(
        CosmicQueryReadAccess access,CosmicNativeTransactionOptions options,CancellationToken token=default)
    {
        DataContext context=null;SqliteTransaction native=null;IDbContextTransaction enlisted=null;
        try
        {
            if(access==null||access.ActorId==Guid.Empty||options==null
                ||access.Authority.HasValue&&access.Authority.Value!=NativeProviderType.SQLLiteDBOASIS)
                return new(){IsError=true,ErrorCount=1,ErrorCode="COSMIC_TRANSACTION_SCOPE_INVALID",Message="Bind one SQLite actor and transaction bounds."};
            var isolation=CosmicNativeTransactionIsolationAdmission.Admit(options,NativeIsolationLevel);
            if(isolation.IsError)return new(){IsError=true,ErrorCount=1,ErrorCode=isolation.ErrorCode,Message=isolation.Message};
            if(!IsProviderActivated)
                return new(){IsError=true,ErrorCount=1,ErrorCode="CQL_PROVIDER_NOT_READY",Message="Activate SQLite before opening a held transaction."};
            var settings=new SqliteConnectionStringBuilder(_appDataContext.Database.GetDbConnection().ConnectionString);
            if(string.IsNullOrWhiteSpace(settings.DataSource)||settings.DataSource==":memory:"
                ||settings.Mode==SqliteOpenMode.Memory&&settings.Cache!=SqliteCacheMode.Shared)
                return new(){IsError=true,ErrorCount=1,ErrorCode="COSMIC_TRANSACTION_SOURCE_UNSUPPORTED",
                    Message="A held SQLite owner requires the configured file or an explicitly named shared-memory store; private temporary databases cannot be cloned."};
            settings.DefaultTimeout=Math.Max(1,(int)Math.Ceiling(options.Duration.TotalSeconds));
            using var deadline=CancellationTokenSource.CreateLinkedTokenSource(token);deadline.CancelAfter(options.Duration);
            context=DataContext.ForHeldNativeTransaction(settings.ConnectionString);
            // A held owner is an explicit SQLite transaction and never joins System.Transactions
            // itself; an ambient scope is bridged only by the COSMIC session enlistment (O06).
            using(new System.Transactions.TransactionScope(System.Transactions.TransactionScopeOption.Suppress,System.Transactions.TransactionScopeAsyncFlowOption.Enabled))
            {
                await context.Database.OpenConnectionAsync(deadline.Token).ConfigureAwait(false);
                native=((SqliteConnection)context.Database.GetDbConnection()).BeginTransaction(IsolationLevel.Serializable,deferred:false);
                enlisted=context.Database.UseTransaction(native);
            }
            var versioning=IsVersionControlEnabled;
            return new(new SqliteHeldTransactionCommands(this,_holonRepository,context,new HolonRepository(context,()=>versioning),
                native,enlisted,access,options));
        }
        catch(Exception cause)
        {
            foreach(var resource in new IAsyncDisposable[]{enlisted,native,context})
                if(resource!=null)try{await resource.DisposeAsync().ConfigureAwait(false);}
                catch(Exception cleanup){cause=new AggregateException(cause,cleanup);}
            return new(){IsError=true,ErrorCount=1,ErrorCode=cause is OperationCanceledException?"COSMIC_TRANSACTION_CANCELLED":"COSMIC_TRANSACTION_OPEN_FAILED",
                Message="The SQLite native transaction could not start.",Exception=cause};
        }
    }

    private sealed class SqliteHeldTransactionCommands:ICosmicConcreteTypeTransactionCommands,ICosmicNativeSavepointCommands,ICosmicNativeTransactionStorageIdentityCommands,ICosmicNativePessimisticWriteLockCommands,ICosmicNativeTransactionIsolationCommands,ICosmicQueryStorageProvider,ICosmicQueryScalarStorageProvider,ICosmicQueryProjectionStorageProvider,ICosmicQueryGroupedStorageProvider,ICosmicSetQueryStorageProvider,ICosmicQueryJoinStorageProvider,ICosmicSetCountQueryStorageProvider,ICosmicQueryEntityCompositionStorageProvider,ICosmicQueryEntityProjectionStorageProvider,ICosmicQuerySetProjectionStorageProvider,ICosmicQueryEntityCountStorageProvider,ICosmicQueryProjectionCompositionStorageProvider,ICosmicQueryProjectedAllStorageProvider,ICosmicQueryEntityProjectionCardinalityStorageProvider,ICosmicQueryEntityProjectionNumericStorageProvider,ICosmicQueryEntityProjectedAllStorageProvider,ICosmicQuerySetProjectionCompositionStorageProvider,ICosmicQueryProjectedSetCountStorageProvider,ICosmicQueryProjectedSetNumericStorageProvider,ICosmicUniqueKeyStorageProvider,ICosmicHistoricalVersionStorageProvider,ICosmicNativeRoutineStorageProvider
    {
        private readonly SQLLiteDBOASIS provider;
        private readonly object sourceRepository;
        private readonly DataContext context;
        private readonly HolonRepository repository;
        private readonly SqliteTransaction native;
        private readonly IDbContextTransaction enlisted;
        private readonly CosmicNativeTransactionOptions options;
        private readonly System.Diagnostics.Stopwatch elapsed=System.Diagnostics.Stopwatch.StartNew();
        private bool commitDispatched,completed,disposed;
        public CosmicQueryReadAccess Access {get;}
        public NativeProviderType Authority=>NativeProviderType.SQLLiteDBOASIS;
        public CosmicNativeTransactionIsolationLevel IsolationLevel=>provider.NativeIsolationLevel;
        public async Task<OASISResult<CosmicStorageIdentity>> ReadStorageIdentityAsync(CancellationToken token)
        {
            try
            {
                using var cancellation=Bounded(token);
                var identity=SqliteStorageIdentity.Read((SqliteConnection)context.Database.GetDbConnection(),native);
                cancellation.Token.ThrowIfCancellationRequested();
                return new(identity){IsLoaded=true};
            }
            catch(Exception cause)
            {return new(){IsError=true,ErrorCount=1,ErrorCode=cause is OperationCanceledException?"COSMIC_TRANSACTION_CANCELLED":"COSMIC_TRANSACTION_STORAGE_IDENTITY_NOT_READY",
                Message="The held native store identity could not be read; no identity was created or repaired.",Exception=cause};}
        }
        // Kept unenrolled until every concrete source/write owner is complete.
        public Task<OASISResult<CosmicConcreteTypeCatalog>> ReadConcreteTypeCatalogAsync(CancellationToken token=default)
        {
            try
            {
                using var cancellation=Bounded(token);
                var connection=(SqliteConnection)context.Database.GetDbConnection();
                using var budget=new SqliteCqlReadBudget(connection,cancellation.Token);
                var identity=SqliteStorageIdentity.Read(connection,native);
                var storage=new SqliteConcreteTypeStorage(connection,native,identity,budget.Check);
                var catalog=storage.ReadCatalog();budget.Check();
                return Task.FromResult(new OASISResult<CosmicConcreteTypeCatalog>(catalog){IsLoaded=true});
            }
            catch(Exception cause)
            {return Task.FromResult(new OASISResult<CosmicConcreteTypeCatalog>{IsError=true,ErrorCount=1,
                ErrorCode=cause is OperationCanceledException?"COSMIC_TRANSACTION_CANCELLED":"COSMIC_CONCRETE_CATALOG_UNAVAILABLE",
                Message="The actual held SQLite concrete catalog could not be read; no schema or identity was created.",Exception=cause});}
        }
        public ICosmicQueryStorageProvider Reads=>this;
        NativeProviderType ICosmicQueryStorageProvider.QueryProviderType=>Authority;
        CosmicQueryCapabilities ICosmicQueryStorageProvider.QueryCapabilities=>CqlCapabilities;
        internal SqliteHeldTransactionCommands(SQLLiteDBOASIS provider,object sourceRepository,DataContext context,
            HolonRepository repository,SqliteTransaction native,IDbContextTransaction enlisted,CosmicQueryReadAccess access,
            CosmicNativeTransactionOptions options)
        {this.provider=provider;this.sourceRepository=sourceRepository;this.context=context;this.repository=repository;
            this.native=native;this.enlisted=enlisted;Access=access;this.options=options;}
        bool ICosmicNativeSavepointCommands.SupportsNativeSavepoints => enlisted.SupportsSavepoints;
        async Task ICosmicNativeSavepointCommands.CreateNativeSavepointAsync(string name, CancellationToken token)
        {
            using var cancellation = Bounded(token);
            await enlisted.CreateSavepointAsync(name, cancellation.Token).ConfigureAwait(false);
        }
        async Task ICosmicNativeSavepointCommands.RollbackNativeSavepointAsync(string name, CancellationToken token)
        {
            using var cancellation = Bounded(token);
            await enlisted.RollbackToSavepointAsync(name, cancellation.Token).ConfigureAwait(false);
            context.ChangeTracker.Clear();
        }
        async Task ICosmicNativeSavepointCommands.ReleaseNativeSavepointAsync(string name, CancellationToken token)
        {
            using var cancellation = Bounded(token);
            await enlisted.ReleaseSavepointAsync(name, cancellation.Token).ConfigureAwait(false);
        }

        private TimeSpan Remaining()=>options.Duration-elapsed.Elapsed;
        private void RequireActive(bool requireSource=true)
        {
            if(disposed||completed||commitDispatched
                ||requireSource&&(!provider.IsProviderActivated||!ReferenceEquals(sourceRepository,provider._holonRepository)))
                throw new InvalidOperationException("The held SQLite native owner is no longer active on the captured storage instance.");
        }
        private CancellationTokenSource Bounded(CancellationToken token)
        {
            RequireActive();var remaining=Remaining();
            if(remaining<=TimeSpan.Zero)throw new OperationCanceledException("The held SQLite transaction deadline expired.",token);
            ((SqliteConnection)context.Database.GetDbConnection()).DefaultTimeout=Math.Max(1,(int)Math.Ceiling(remaining.TotalSeconds));
            var cancellation=CancellationTokenSource.CreateLinkedTokenSource(token);cancellation.CancelAfter(remaining);return cancellation;
        }
        public async Task<OASISResult<IReadOnlyList<IHolon>>> ExecuteCosmicQueryAsync<T>(CosmicQueryPlan<T> plan,
            int maximumResults=100,CancellationToken cancellationToken=default) where T:IHolon
        {
            if(plan?.Query.ReadAccess==null||!plan.Query.ReadAccess.SamePolicy(Access)||maximumResults>options.MaximumRows
                ||plan.Query.GraphOptions!=null&&plan.Query.GraphOptions.MaximumNodes>options.MaximumRows)
                return new(){IsError=true,ErrorCount=1,ErrorCode="COSMIC_TRANSACTION_SCOPE_INVALID",Message="The held SQLite read changed its actor policy or bounds."};
            using var cancellation=Bounded(cancellationToken);
            return await repository.ExecuteCosmicQueryAsync(plan,maximumResults,cancellation.Token).ConfigureAwait(false);
        }
        /// <summary>Q59: the routine runs on this held SQLite transaction, under its captured actor policy.</summary>
        public async Task<OASISResult<CosmicNativeRoutinePacket>> ExecuteCosmicNativeRoutineAsync(CosmicNativeRoutineInvocation invocation,
            CancellationToken cancellationToken=default)
        {
            if(invocation==null||invocation.MaximumRows>options.MaximumRows
                ||invocation.Visible!=null&&(invocation.Visible.Query.ReadAccess==null||!invocation.Visible.Query.ReadAccess.SamePolicy(Access)))
                return new(){IsError=true,ErrorCount=1,ErrorCode="COSMIC_TRANSACTION_SCOPE_INVALID",Message="The held SQLite routine changed its actor policy or bounds."};
            using var cancellation=Bounded(cancellationToken);
            return await repository.ExecuteNativeRoutineAsync(invocation,cancellation.Token).ConfigureAwait(false);
        }
        CosmicProjectionCapabilities ICosmicQueryProjectionCompositionStorageProvider.ProjectionCapabilities=>CqlProjectionCapabilities;
        CosmicProjectionCompositionCapabilities ICosmicQueryProjectionCompositionStorageProvider.CompositionCapabilities=>CqlCompositionCapabilities;
        public async Task<OASISResult<CosmicProjectionCompositionPacket>> ExecuteCosmicProjectionCompositionAsync<T,TResult>(
            CosmicProjectionCompositionPlan<T,TResult> plan,CosmicProjectionCompositionExecutionLimits limits,
            CancellationToken cancellationToken=default) where T:IHolon
        {
            if(plan?.Query?.Source?.ReadAccess==null||!plan.Query.Source.ReadAccess.SamePolicy(Access)
                ||limits==null||!plan.IsScalarTerminal&&limits.MaximumResults>options.MaximumRows)
                return new(){IsError=true,ErrorCount=1,ErrorCode="COSMIC_TRANSACTION_SCOPE_INVALID",Message="The held selected composition changed its actor policy or bounds."};
            using var cancellation=Bounded(cancellationToken);
            return await repository.ExecuteCosmicProjectionCompositionAsync(plan,limits,cancellation.Token).ConfigureAwait(false);
        }
        public async Task<OASISResult<CosmicProjectedAllPacket>> ExecuteCosmicProjectedAllAsync<T,TResult>(
            CosmicProjectedAllPlan<T,TResult> plan,CosmicProjectionCompositionExecutionLimits limits,
            CancellationToken cancellationToken=default) where T:IHolon
        {
            if(plan?.Query?.Projection?.Source?.ReadAccess==null||!plan.Query.Projection.Source.ReadAccess.SamePolicy(Access)
                ||limits==null)
                return new(){IsError=true,ErrorCount=1,ErrorCode="COSMIC_TRANSACTION_SCOPE_INVALID",Message="The held selected All changed its actor policy or bounds."};
            using var cancellation=Bounded(cancellationToken);
            return await repository.ExecuteCosmicProjectedAllAsync(plan,limits,cancellation.Token).ConfigureAwait(false);
        }
        bool ICosmicQueryEntityProjectionCompositionStorageProvider.SupportsEntityProjectionComposition=>true;
        bool ICosmicQueryEntityProjectionCardinalityStorageProvider.SupportsEntityProjectionCardinality=>true;
        bool ICosmicQueryEntityProjectionNumericStorageProvider.SupportsEntityProjectionNumeric=>true;
        bool ICosmicQueryEntityProjectedAllStorageProvider.SupportsEntityProjectedAll=>true;
        public async Task<OASISResult<CosmicProjectionCompositionPacket>> ExecuteCosmicEntityProjectionCompositionAsync<T,TResult>(
            CosmicProjectionCompositionPlan<T,TResult> plan,CosmicProjectionCompositionExecutionLimits limits,
            CancellationToken cancellationToken=default) where T:IHolon
        {
            if(plan?.Query?.Source?.ReadAccess==null||!plan.Query.Source.ReadAccess.SamePolicy(Access)
                ||plan.EntitySource?.Source?.Query?.ReadAccess==null||!plan.EntitySource.Source.Query.ReadAccess.SamePolicy(Access)
                ||limits==null||!plan.IsScalarTerminal&&limits.MaximumResults>options.MaximumRows)
                return new(){IsError=true,ErrorCount=1,ErrorCode="COSMIC_TRANSACTION_SCOPE_INVALID",Message="The held entity-selected composition changed its actor policy or bounds."};
            using var cancellation=Bounded(cancellationToken);
            return await repository.ExecuteCosmicEntityProjectionCompositionAsync(plan,limits,cancellation.Token).ConfigureAwait(false);
        }
        public async Task<OASISResult<CosmicProjectedAllPacket>> ExecuteCosmicEntityProjectedAllAsync<T,TResult>(
            CosmicProjectedAllPlan<T,TResult> plan,CosmicProjectionCompositionExecutionLimits limits,
            CancellationToken cancellationToken=default) where T:IHolon
        {
            if(plan?.Query?.Projection?.Source?.ReadAccess==null||!plan.Query.Projection.Source.ReadAccess.SamePolicy(Access)
                ||plan.EntitySource?.Source?.Query?.ReadAccess==null||!plan.EntitySource.Source.Query.ReadAccess.SamePolicy(Access)
                ||limits==null)
                return new(){IsError=true,ErrorCount=1,ErrorCode="COSMIC_TRANSACTION_SCOPE_INVALID",Message="The held entity-selected All changed its actor policy or bounds."};
            using var cancellation=Bounded(cancellationToken);
            return await repository.ExecuteCosmicEntityProjectedAllAsync(plan,limits,cancellation.Token).ConfigureAwait(false);
        }
        CosmicProjectionCapabilities ICosmicQuerySetProjectionCompositionStorageProvider.ProjectionCapabilities=>CqlProjectionCapabilities;
        bool ICosmicQuerySetProjectionCompositionStorageProvider.SupportsSetProjectionComposition=>true;
        public async Task<OASISResult<CosmicSetProjectionCompositionPacket>> ExecuteCosmicSetProjectionCompositionAsync<T,TResult>(
            CosmicSetProjectionPlan<T,TResult> plan,CosmicProjectionCompositionExecutionLimits limits,
            CancellationToken cancellationToken=default) where T:IHolon
        {
            if(plan?.Selection?.Query?.Source?.ReadAccess==null||!plan.Selection.Query.Source.ReadAccess.SamePolicy(Access)
                ||plan.Source?.Anchor?.Query?.ReadAccess==null||!plan.Source.Anchor.Query.ReadAccess.SamePolicy(Access)
                ||limits==null||limits.MaximumResults>options.MaximumRows)
                return new(){IsError=true,ErrorCount=1,ErrorCode="COSMIC_TRANSACTION_SCOPE_INVALID",Message="The held set-selected composition changed its actor policy or bounds."};
            using var cancellation=Bounded(cancellationToken);
            return await repository.ExecuteCosmicSetProjectionCompositionAsync(plan,limits,cancellation.Token).ConfigureAwait(false);
        }
        CosmicProjectedSetCapabilities ICosmicQueryProjectedSetStorageProvider.ProjectedSetCapabilities=>provider.ProjectedSetCapabilities;
        bool ICosmicQueryProjectedSetCountStorageProvider.SupportsProjectedSetCount=>true;
        bool ICosmicQueryProjectedSetNumericStorageProvider.SupportsProjectedSetNumeric=>true;
        public Task<OASISResult<CosmicProjectedSetPacket>> ExecuteCosmicProjectedSetCountAsync<T,TResult>(
            CosmicProjectedSetPlan<T,TResult> plan,CosmicProjectedSetExecutionLimits limits,CancellationToken cancellationToken=default) where T:IHolon
            =>limits?.CountOnly==true?ExecuteCosmicProjectedSetAsync(plan,limits,cancellationToken)
                :Task.FromResult(new OASISResult<CosmicProjectedSetPacket>{IsError=true,ErrorCode="CQL_PLAN_INVALID",Message="A projected set count requires scalar-only limits."});
        public Task<OASISResult<CosmicProjectedSetPacket>> ExecuteCosmicProjectedSetNumericAsync<T,TResult>(
            CosmicProjectedSetPlan<T,TResult> plan,CosmicProjectedSetExecutionLimits limits,CancellationToken cancellationToken=default) where T:IHolon
            =>limits?.CountOnly==true&&limits.NumericReduction!=null?ExecuteCosmicProjectedSetAsync(plan,limits,cancellationToken)
                :Task.FromResult(new OASISResult<CosmicProjectedSetPacket>{IsError=true,ErrorCode="CQL_PLAN_INVALID",Message="A projected set numeric reduction requires its exact scalar intent."});
        public async Task<OASISResult<CosmicProjectedSetPacket>> ExecuteCosmicProjectedSetAsync<T,TResult>(
            CosmicProjectedSetPlan<T,TResult> plan,CosmicProjectedSetExecutionLimits limits,CancellationToken cancellationToken=default) where T:IHolon
        {
            if(plan?.Query?.LeftInput?.Anchor?.Source?.ReadAccess==null||!plan.Query.LeftInput.Anchor.Source.ReadAccess.SamePolicy(Access)
                ||plan.Query.RightInput?.Anchor?.Source?.ReadAccess==null||!plan.Query.RightInput.Anchor.Source.ReadAccess.SamePolicy(Access)
                ||limits==null||!limits.CountOnly&&limits.MaximumResults>options.MaximumRows)
                return new(){IsError=true,ErrorCount=1,ErrorCode="COSMIC_TRANSACTION_SCOPE_INVALID",Message="The held projected set changed its actor policy or bounds."};
            using var cancellation=Bounded(cancellationToken);
            return await repository.ExecuteCosmicProjectedSetAsync(plan,limits,cancellation.Token).ConfigureAwait(false);
        }
        public async Task<OASISResult<Guid>> FindUniqueKeyHolderAsync(string scope,string value,CancellationToken cancellationToken=default)
        {
            using var cancellation=Bounded(cancellationToken);
            return await provider.ReadUniqueKeyAsync(scope,value,cancellation.Token,(SqliteConnection)context.Database.GetDbConnection(),native).ConfigureAwait(false);
        }
        public async Task<OASISResult<IReadOnlyList<IHolon>>> ReadCosmicHistoricalVersionsAsync(IHolon current,int minimumVersion,int maximumPayloadBytes,CancellationToken cancellationToken=default)
        {
            if(current==null||!Access.CanRead(current))
                return new(){IsError=true,ErrorCode="COSMIC_TRANSACTION_SCOPE_INVALID",Message="Historical reads require the captured current-record grant."};
            using var cancellation=Bounded(cancellationToken);
            return await repository.ReadHistoricalWindowAsync(current,minimumVersion,maximumPayloadBytes,cancellation.Token).ConfigureAwait(false);
        }
        CosmicScalarCapabilities ICosmicQueryScalarStorageProvider.ScalarCapabilities=>CqlScalarCapabilities;
        public async Task<OASISResult<TResult>> ExecuteCosmicScalarAsync<T,TResult>(CosmicScalarPlan<T,TResult> plan,
            CancellationToken cancellationToken=default) where T:IHolon
        {
            if(plan?.Query?.Source?.ReadAccess==null||!plan.Query.Source.ReadAccess.SamePolicy(Access))
                return new(){IsError=true,ErrorCount=1,ErrorCode="COSMIC_TRANSACTION_SCOPE_INVALID",Message="The held scalar changed its actor policy."};
            using var cancellation=Bounded(cancellationToken);
            return await repository.ExecuteCosmicScalarAsync(plan,cancellation.Token).ConfigureAwait(false);
        }
        CosmicProjectionCapabilities ICosmicQueryProjectionStorageProvider.ProjectionCapabilities=>CqlProjectionCapabilities;
        public async Task<OASISResult<IReadOnlyList<CosmicProjectionRow>>> ExecuteCosmicProjectionAsync<T,TResult>(
            CosmicProjectionPlan<T,TResult> plan,int maximumResults=100,
            int maximumPayloadBytes=CosmicProjectionResults.MaximumPayloadLimit,CancellationToken cancellationToken=default) where T:IHolon
        {
            if(plan?.Query?.Source?.ReadAccess==null||!plan.Query.Source.ReadAccess.SamePolicy(Access)||maximumResults>options.MaximumRows)
                return new(){IsError=true,ErrorCount=1,ErrorCode="COSMIC_TRANSACTION_SCOPE_INVALID",Message="The held projection changed its actor policy or bounds."};
            using var cancellation=Bounded(cancellationToken);
            return await repository.ExecuteCosmicProjectionAsync(plan,maximumResults,maximumPayloadBytes,cancellation.Token).ConfigureAwait(false);
        }
        CosmicGroupedCapabilities ICosmicQueryGroupedStorageProvider.GroupedCapabilities=>CqlGroupedCapabilities;
        public async Task<OASISResult<IReadOnlyList<CosmicGroupedRow>>> ExecuteCosmicGroupedAsync<T,TKey,TResult>(
            CosmicGroupedPlan<T,TKey,TResult> plan,int maximumGroups=1000,
            int maximumPayloadBytes=CosmicProjectionResults.MaximumPayloadLimit,CancellationToken cancellationToken=default) where T:IHolon
        {
            if(plan?.Query?.Grouping?.Source?.ReadAccess==null||!plan.Query.Grouping.Source.ReadAccess.SamePolicy(Access)||maximumGroups>options.MaximumRows)
                return new(){IsError=true,ErrorCount=1,ErrorCode="COSMIC_TRANSACTION_SCOPE_INVALID",Message="The held grouping changed its actor policy or bounds."};
            using var cancellation=Bounded(cancellationToken);
            return await repository.ExecuteCosmicGroupedAsync(plan,maximumGroups,maximumPayloadBytes,cancellation.Token).ConfigureAwait(false);
        }
        CosmicSetQueryCapabilities ICosmicSetQueryStorageProvider.SetQueryCapabilities=>provider.SetQueryCapabilities;
        public async Task<OASISResult<IReadOnlyList<IHolon>>> ExecuteCosmicSetQueryAsync<T>(
            CosmicSetQueryPlan<T> plan,int maximumResults=100,CancellationToken cancellationToken=default) where T:IHolon
        {
            if(plan?.Anchor?.Query?.ReadAccess==null||!plan.Anchor.Query.ReadAccess.SamePolicy(Access)||maximumResults>options.MaximumRows)
                return new(){IsError=true,ErrorCount=1,ErrorCode="COSMIC_TRANSACTION_SCOPE_INVALID",Message="The held set changed its actor policy or bounds."};
            using var cancellation=Bounded(cancellationToken);
            return await repository.ExecuteCosmicSetQueryAsync(plan,maximumResults,cancellation.Token).ConfigureAwait(false);
        }
        CosmicJoinCapabilities ICosmicQueryJoinStorageProvider.JoinCapabilities=>CqlJoinCapabilities;
        public async Task<OASISResult<CosmicJoinPacket>> ExecuteCosmicJoinAsync<TLeft,TRight,TKey,TResult>(
            CosmicJoinPlan<TLeft,TRight,TKey,TResult> plan,CosmicJoinExecutionLimits limits,
            CancellationToken cancellationToken=default) where TLeft:IHolon where TRight:IHolon
        {
            if(plan?.Query?.Join?.Left?.ReadAccess==null||plan.Query.Join.Right.ReadAccess==null
                ||!plan.Query.Join.Left.ReadAccess.SamePolicy(Access)||!plan.Query.Join.Right.ReadAccess.SamePolicy(Access)
                ||limits==null||limits.MaximumResults>options.MaximumRows)
                return new(){IsError=true,ErrorCount=1,ErrorCode="COSMIC_TRANSACTION_SCOPE_INVALID",Message="The held join changed its actor policy or bounds."};
            using var cancellation=Bounded(cancellationToken);
            return await repository.ExecuteCosmicJoinAsync(plan,limits,cancellation.Token).ConfigureAwait(false);
        }
        bool ICosmicSetCountQueryStorageProvider.SupportsSetCount=>true;
        public async Task<OASISResult<long>> ExecuteCosmicSetCountAsync<T>(CosmicSetQueryPlan<T> plan,
            CancellationToken cancellationToken=default) where T:IHolon
        {
            if(plan?.Anchor?.Query?.ReadAccess==null||!plan.Anchor.Query.ReadAccess.SamePolicy(Access))
                return new(){IsError=true,ErrorCount=1,ErrorCode="COSMIC_TRANSACTION_SCOPE_INVALID",Message="The held set count changed its actor policy."};
            using var cancellation=Bounded(cancellationToken);
            return await repository.ExecuteCosmicSetCountAsync(plan,cancellation.Token).ConfigureAwait(false);
        }
        CosmicEntityCompositionCapabilities ICosmicQueryEntityCompositionStorageProvider.EntityCompositionCapabilities=>CqlEntityCompositionCapabilities;
        public async Task<OASISResult<IReadOnlyList<IHolon>>> ExecuteCosmicEntityCompositionAsync<T>(
            CosmicEntityCompositionPlan<T> plan,int maximumResults=100,CancellationToken cancellationToken=default) where T:IHolon
        {
            if(plan?.Source?.Query?.ReadAccess==null||!plan.Source.Query.ReadAccess.SamePolicy(Access)||maximumResults>options.MaximumRows)
                return new(){IsError=true,ErrorCount=1,ErrorCode="COSMIC_TRANSACTION_SCOPE_INVALID",Message="The held entity composition changed its actor policy or bounds."};
            using var cancellation=Bounded(cancellationToken);
            return await repository.ExecuteCosmicEntityCompositionAsync(plan,maximumResults,cancellation.Token).ConfigureAwait(false);
        }
        bool ICosmicQueryEntityProjectionStorageProvider.SupportsEntityProjection=>true;
        bool ICosmicQuerySetProjectionStorageProvider.SupportsSetProjection=>true;
        public async Task<OASISResult<IReadOnlyList<CosmicProjectionRow>>> ExecuteCosmicEntityProjectionAsync<T,TResult>(
            CosmicEntityProjectionPlan<T,TResult> plan,int maximumResults=100,
            int maximumPayloadBytes=CosmicProjectionResults.MaximumPayloadLimit,CancellationToken cancellationToken=default) where T:IHolon
        {
            if(plan?.Selection?.Query?.Source?.ReadAccess==null||!plan.Selection.Query.Source.ReadAccess.SamePolicy(Access)
                ||plan.Source.Source.Query.ReadAccess==null||!plan.Source.Source.Query.ReadAccess.SamePolicy(Access)||maximumResults>options.MaximumRows)
                return new(){IsError=true,ErrorCount=1,ErrorCode="COSMIC_TRANSACTION_SCOPE_INVALID",Message="The held composed projection changed its actor policy or bounds."};
            using var cancellation=Bounded(cancellationToken);
            return await repository.ExecuteCosmicEntityProjectionAsync(plan,maximumResults,maximumPayloadBytes,cancellation.Token).ConfigureAwait(false);
        }
        public async Task<OASISResult<IReadOnlyList<CosmicProjectionRow>>> ExecuteCosmicSetProjectionAsync<T,TResult>(
            CosmicSetProjectionPlan<T,TResult> plan,int maximumResults=100,
            int maximumPayloadBytes=CosmicProjectionResults.MaximumPayloadLimit,CancellationToken cancellationToken=default) where T:IHolon
        {
            if(plan?.Selection?.Query?.Source?.ReadAccess==null||!plan.Selection.Query.Source.ReadAccess.SamePolicy(Access)
                ||plan.Source.Anchor.Query.ReadAccess==null||!plan.Source.Anchor.Query.ReadAccess.SamePolicy(Access)||maximumResults>options.MaximumRows)
                return new(){IsError=true,ErrorCount=1,ErrorCode="COSMIC_TRANSACTION_SCOPE_INVALID",Message="The held set projection changed its actor policy or bounds."};
            using var cancellation=Bounded(cancellationToken);
            return await repository.ExecuteCosmicSetProjectionAsync(plan,maximumResults,maximumPayloadBytes,cancellation.Token).ConfigureAwait(false);
        }
        bool ICosmicQueryEntityCountStorageProvider.SupportsEntityCount=>true;
        public async Task<OASISResult<long>> ExecuteCosmicEntityCountAsync<T>(CosmicEntityCompositionPlan<T> plan,
            CancellationToken cancellationToken=default) where T:IHolon
        {
            if(plan?.Source?.Query?.ReadAccess==null||!plan.Source.Query.ReadAccess.SamePolicy(Access))
                return new(){IsError=true,ErrorCount=1,ErrorCode="COSMIC_TRANSACTION_SCOPE_INVALID",Message="The held entity count changed its actor policy."};
            using var cancellation=Bounded(cancellationToken);
            return await repository.ExecuteCosmicEntityCountAsync(plan,cancellation.Token).ConfigureAwait(false);
        }
        public async Task<OASISResult<IHolon>> ReadAuthorityRecordAsync(Guid id,CancellationToken token)
        {
            using var cancellation=Bounded(token);
            var plan=CosmicNativeTransactionAuthorityRead.Plan(id,Authority,CqlCapabilities);
            if(plan.IsError)return new(){IsError=true,ErrorCount=1,ErrorCode=plan.ErrorCode,Message=plan.Message,Exception=plan.Exception};
            var result=await repository.ExecuteCosmicQueryAsync(plan.Result,2,cancellation.Token).ConfigureAwait(false);
            return CosmicNativeTransactionAuthorityRead.Capture(id,result);
        }
        // BeginTransaction(deferred:false) already holds SQLite's native whole-
        // database write reservation. This reports that exact scope explicitly;
        // it does not claim row locks or execute a synthetic business update.
        public CosmicPessimisticWriteLockScope WriteLockScope=>CosmicPessimisticWriteLockScope.Database;
        public async Task<OASISResult<IHolon>> AcquireWriteLockAsync(Guid id,Guid expectedRevision,CancellationToken token)
        {
            var result=await ReadAuthorityRecordAsync(id,token).ConfigureAwait(false);
            if(result==null||result.IsError||result.IsWarning||!result.IsLoaded||result.Result==null||result.Result.Id!=id)
                return new(){IsError=true,ErrorCount=1,ErrorCode=result?.ErrorCode??"COSMIC_WRITE_LOCK_RECORD_MISSING",
                    Message="The held SQLite lock target could not be read uniquely.",Exception=result?.Exception};
            if(result.Result.CreatedByAvatarId!=Access.ActorId)
                return new(){IsError=true,ErrorCount=1,ErrorCode="COSMIC_WRITE_LOCK_FORBIDDEN",Message="The initial lock profile admits only the stored creator."};
            if(NextGenSoftware.OASIS.API.Core.Holons.CosmicConcurrency.GetProviderRevisionId(result.Result,Authority)!=expectedRevision)
                return new(){IsError=true,ErrorCount=1,ErrorCode="COSMIC_WRITE_CONFLICT",Message="The SQLite native lock revision differs from the original intent."};
            result.IsSaved=false;result.HasAnyHolonsChanged=false;return result;
        }
        public Task<OASISResult<CosmicStagedUnitOfWork>> StageUnitOfWorkAsync(ConditionalHolonUnitOfWorkRequest request,CancellationToken token)
        {
            using var cancellation=Bounded(token);
            if(request==null||request.Write.ActorId!=Access.ActorId||request.Write.Authority!=Authority)
                return Task.FromResult(new OASISResult<CosmicStagedUnitOfWork>{IsError=true,ErrorCount=1,
                    ErrorCode="COSMIC_TRANSACTION_SCOPE_INVALID",Message="The staged SQLite write changed its captured actor or authority."});
            using var budget=new SqliteCqlReadBudget((SqliteConnection)context.Database.GetDbConnection(),cancellation.Token,deadline:Remaining());
            budget.Check();var result=repository.ExecuteUnitOfWorkWithinOwner(request,cancellation.Token,native);budget.Check();
            if(result==null||result.IsError||result.IsWarning||!result.IsSaved||result.Result==null)
                return Task.FromResult(new OASISResult<CosmicStagedUnitOfWork>{IsError=true,ErrorCount=1,
                    ErrorCode=result?.ErrorCode??"COSMIC_TRANSACTION_STAGE_INCOMPLETE",
                    Message=result?.Message??"SQLite did not return a complete provisional outcome.",Exception=result?.Exception});
            return Task.FromResult(CosmicStagedUnitOfWork.CaptureProvisional(request.Write.OperationId,result.Result));
        }
        public async Task CommitAsync(CancellationToken token)
        {
            RequireActive(false);
            ((SqliteConnection)context.Database.GetDbConnection()).DefaultTimeout=Math.Max(1,(int)Math.Ceiling(Math.Max(0,Remaining().TotalSeconds)));
            commitDispatched=true;await native.CommitAsync(token).ConfigureAwait(false);completed=true;
        }
        public async Task RollbackAsync(CancellationToken token)
        {RequireActive(false);
            if(SQLitePCL.raw.sqlite3_get_autocommit(((SqliteConnection)context.Database.GetDbConnection()).Handle)==0)
                await native.RollbackAsync(token).ConfigureAwait(false);
            completed=true;}
        public async ValueTask DisposeAsync()
        {
            if(disposed)return;
            if(!completed&&!commitDispatched)
            {using var cleanup=new CancellationTokenSource(options.Duration);
                if(SQLitePCL.raw.sqlite3_get_autocommit(((SqliteConnection)context.Database.GetDbConnection()).Handle)==0)
                    await native.RollbackAsync(cleanup.Token).ConfigureAwait(false);
                completed=true;}
            await enlisted.DisposeAsync().ConfigureAwait(false);await native.DisposeAsync().ConfigureAwait(false);
            await context.DisposeAsync().ConfigureAwait(false);disposed=true;
        }
    }
}
