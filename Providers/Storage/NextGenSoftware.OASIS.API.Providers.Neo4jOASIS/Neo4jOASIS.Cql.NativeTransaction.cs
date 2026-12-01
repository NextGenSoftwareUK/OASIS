using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Neo4j.Driver;
using NativeProviderType=NextGenSoftware.OASIS.API.Core.Enums.ProviderType;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;
namespace NextGenSoftware.OASIS.API.Providers.Neo4jOASIS;

public partial class Neo4jOASIS:ICosmicNativeTransactionIsolationStorageProvider
{

    public CosmicNativeTransactionIsolationLevel NativeIsolationLevel=>CosmicNativeTransactionIsolationLevel.ReadCommitted;

    public async Task<OASISResult<ICosmicNativeTransactionCommands>> OpenCosmicNativeTransactionAsync(
        CosmicQueryReadAccess access,CosmicNativeTransactionOptions options,CancellationToken token=default)
    {
        IAsyncSession session=null;IAsyncTransaction transaction=null;var gateHeld=false;
        try
        {
            if(access==null||access.ActorId==Guid.Empty||options==null
                ||access.Authority.HasValue&&access.Authority.Value!=NativeProviderType.Neo4jOASIS)
                return new(){IsError=true,ErrorCount=1,ErrorCode="COSMIC_TRANSACTION_SCOPE_INVALID",Message="Bind one Neo4j actor and transaction bounds."};
            var isolation=CosmicNativeTransactionIsolationAdmission.Admit(options,NativeIsolationLevel);
            if(isolation.IsError)return new(){IsError=true,ErrorCount=1,ErrorCode=isolation.ErrorCode,Message=isolation.Message};
            using var deadline=CancellationTokenSource.CreateLinkedTokenSource(token);deadline.CancelAfter(options.Duration);
            await _lifecycleGate.WaitAsync(deadline.Token).ConfigureAwait(false);gateHeld=true;
            if(!IsProviderActivated||_driver==null)
                return new(){IsError=true,ErrorCount=1,ErrorCode="CQL_PROVIDER_NOT_READY",Message="Activate the writable Neo4j source before opening a held transaction."};
            var driver=_driver;
            session=driver.AsyncSession(config=>config.WithDefaultAccessMode(AccessMode.Write));
            transaction=await session.BeginTransactionAsync(config=>config.WithTimeout(options.Duration)
                .WithMetadata(new Dictionary<string,object>{["COSMIC.TransactionId"]=Guid.NewGuid().ToString("D")})).ConfigureAwait(false);
            deadline.Token.ThrowIfCancellationRequested();
            return new(new NeoHeldTransactionCommands(this,driver,session,transaction,access,options));
        }
        catch(Exception cause)
        {
            foreach(var resource in new IAsyncDisposable[]{transaction,session})
                if(resource!=null)try{await resource.DisposeAsync().ConfigureAwait(false);}
                catch(Exception cleanup){cause=new AggregateException(cause,cleanup);}
            return new(){IsError=true,ErrorCount=1,ErrorCode=cause is OperationCanceledException?"COSMIC_TRANSACTION_CANCELLED":"COSMIC_TRANSACTION_OPEN_FAILED",
                Message="The Neo4j native transaction could not start.",Exception=cause};
        }
        finally{if(gateHeld)_lifecycleGate.Release();}
    }

    private sealed class NeoHeldTransactionCommands:ICosmicNativeTransactionStorageIdentityCommands,ICosmicNativePessimisticWriteLockCommands,ICosmicNativeTransactionIsolationCommands,ICosmicQueryStorageProvider,ICosmicQueryScalarStorageProvider,ICosmicQueryProjectionStorageProvider,ICosmicQueryGroupedStorageProvider,ICosmicSetQueryStorageProvider,ICosmicQueryJoinStorageProvider,ICosmicSetCountQueryStorageProvider,ICosmicQueryEntityCompositionStorageProvider,ICosmicQueryEntityProjectionStorageProvider,ICosmicQuerySetProjectionStorageProvider,ICosmicQueryEntityCountStorageProvider,ICosmicQueryProjectionCompositionStorageProvider,ICosmicQueryProjectedAllStorageProvider,ICosmicQueryEntityProjectionCardinalityStorageProvider,ICosmicQueryEntityProjectionNumericStorageProvider,ICosmicQueryEntityProjectedAllStorageProvider,ICosmicQuerySetProjectionCompositionStorageProvider,ICosmicQueryProjectedSetCountStorageProvider,ICosmicQueryProjectedSetNumericStorageProvider,ICosmicUniqueKeyStorageProvider,ICosmicHistoricalVersionStorageProvider,ICosmicNativeRoutineStorageProvider
    {
        private readonly Neo4jOASIS provider;
        private readonly IAsyncSession session;
        private readonly Uri storageEndpoint;
        private readonly CosmicNativeTransactionOptions options;
        private readonly System.Diagnostics.Stopwatch elapsed=System.Diagnostics.Stopwatch.StartNew();
        private bool commitDispatched,completed,disposed;
        internal IDriver Driver {get;}
        internal IAsyncTransaction Transaction {get;}
        public CosmicQueryReadAccess Access {get;}
        public NativeProviderType Authority=>NativeProviderType.Neo4jOASIS;
        public CosmicNativeTransactionIsolationLevel IsolationLevel=>provider.NativeIsolationLevel;
        public async Task<OASISResult<CosmicStorageIdentity>> ReadStorageIdentityAsync(CancellationToken token)
        {
            try
            {
                using var cancellation=Bounded(token);
                if(storageEndpoint==null)throw new InvalidOperationException("The captured native driver has no immutable endpoint binding.");
                var cursor=await Transaction.RunAsync("CALL db.info() YIELD id,name RETURN id,name").ConfigureAwait(false);
                var records=await cursor.ToListAsync().ConfigureAwait(false);
                var identity=ReadStorageIdentity(records,storageEndpoint);
                cancellation.Token.ThrowIfCancellationRequested();
                return new(identity){IsLoaded=true};
            }
            catch(Exception cause)
            {return new(){IsError=true,ErrorCount=1,ErrorCode=cause is OperationCanceledException?"COSMIC_TRANSACTION_CANCELLED":"COSMIC_TRANSACTION_STORAGE_IDENTITY_NOT_READY",
                Message="The held native store identity could not be read; no identity was created or repaired.",Exception=cause};}
        }
        internal Uri StorageEndpoint => storageEndpoint;

        internal async Task<OASISResult<CosmicConcreteTypeCatalog>> ReadConcreteTypeCatalogAsync(CancellationToken token)
        {
            try
            {
                using var deadline = Bounded(token);
                if (StorageEndpoint == null)
                    throw new InvalidOperationException("The held native driver has no immutable endpoint binding.");
                deadline.Token.ThrowIfCancellationRequested();
                var cursor = await Transaction.RunAsync("CALL db.info() YIELD id,name RETURN id,name").ConfigureAwait(false);
                var identity = ReadStorageIdentity(await cursor.ToListAsync().ConfigureAwait(false), StorageEndpoint);
                deadline.Token.ThrowIfCancellationRequested();
                var storage = new NeoConcreteTypeStorage(Transaction, identity, deadline.Token.ThrowIfCancellationRequested);
                var catalog = await storage.ReadCatalogAsync().ConfigureAwait(false);
                deadline.Token.ThrowIfCancellationRequested();
                return new(catalog) { IsLoaded = true };
            }
            catch (Exception cause)
            {
                return new() { IsError = true, ErrorCount = 1, Exception = cause,
                    ErrorCode = cause is OperationCanceledException ? "COSMIC_TRANSACTION_CANCELLED" : "COSMIC_CONCRETE_CATALOG_UNAVAILABLE",
                    Message = "The concrete catalogue could not be read from the held Neo4j transaction." };
            }
        }

        public ICosmicQueryStorageProvider Reads=>this;
        NativeProviderType ICosmicQueryStorageProvider.QueryProviderType=>Authority;
        CosmicQueryCapabilities ICosmicQueryStorageProvider.QueryCapabilities=>CqlCapabilities;
        internal NeoHeldTransactionCommands(Neo4jOASIS provider,IDriver driver,IAsyncSession session,IAsyncTransaction transaction,
            CosmicQueryReadAccess access,CosmicNativeTransactionOptions options)
        {this.provider=provider;Driver=driver;this.session=session;Transaction=transaction;Access=access;this.options=options;storageEndpoint=provider._storageDriverEndpoint;}
        private void RequireActive(bool requireSource=true)
        {
            if(disposed||completed||commitDispatched||requireSource&&(!provider.IsProviderActivated||!ReferenceEquals(provider._driver,Driver)))
                throw new InvalidOperationException("The held Neo4j native owner is no longer active on its captured source.");
        }
        private CancellationTokenSource Bounded(CancellationToken token)
        {
            RequireActive();var remaining=options.Duration-elapsed.Elapsed;
            if(remaining<=TimeSpan.Zero)throw new OperationCanceledException("The held Neo4j transaction deadline expired.",token);
            var cancellation=CancellationTokenSource.CreateLinkedTokenSource(token);cancellation.CancelAfter(remaining);return cancellation;
        }
        public async Task<OASISResult<IReadOnlyList<IHolon>>> ExecuteCosmicQueryAsync<T>(CosmicQueryPlan<T> plan,
            int maximumResults=100,CancellationToken cancellationToken=default) where T:IHolon
        {
            if(plan?.Query.ReadAccess==null||!plan.Query.ReadAccess.SamePolicy(Access)||maximumResults>options.MaximumRows
                ||plan.Query.GraphOptions!=null&&plan.Query.GraphOptions.MaximumNodes>options.MaximumRows)
                return new(){IsError=true,ErrorCount=1,ErrorCode="COSMIC_TRANSACTION_SCOPE_INVALID",Message="The held Neo4j read changed its actor policy or bounds."};
            using var cancellation=Bounded(cancellationToken);
            return await ProjectCqlRowsAsync(provider.ExecuteCqlReadAsync(plan,maximumResults,cancellation.Token,held:this)).ConfigureAwait(false);
        }
        /// <summary>Q59: the routine runs on this held Neo4j transaction, under its captured actor policy.</summary>
        public async Task<OASISResult<CosmicNativeRoutinePacket>> ExecuteCosmicNativeRoutineAsync(CosmicNativeRoutineInvocation invocation,
            CancellationToken cancellationToken=default)
        {
            if(invocation==null||invocation.MaximumRows>options.MaximumRows
                ||invocation.Visible!=null&&(invocation.Visible.Query.ReadAccess==null||!invocation.Visible.Query.ReadAccess.SamePolicy(Access)))
                return new(){IsError=true,ErrorCount=1,ErrorCode="COSMIC_TRANSACTION_SCOPE_INVALID",Message="The held Neo4j routine changed its actor policy or bounds."};
            using var cancellation=Bounded(cancellationToken);
            return await provider.ExecuteNativeRoutineAsync(invocation,this,cancellation.Token).ConfigureAwait(false);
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
            return await provider.ExecuteCompositionReadAsync(plan,limits,cancellation.Token,this).ConfigureAwait(false);
        }
        public async Task<OASISResult<CosmicProjectedAllPacket>> ExecuteCosmicProjectedAllAsync<T,TResult>(
            CosmicProjectedAllPlan<T,TResult> plan,CosmicProjectionCompositionExecutionLimits limits,
            CancellationToken cancellationToken=default) where T:IHolon
        {
            if(plan?.Query?.Projection?.Source?.ReadAccess==null||!plan.Query.Projection.Source.ReadAccess.SamePolicy(Access)
                ||limits==null)
                return new(){IsError=true,ErrorCount=1,ErrorCode="COSMIC_TRANSACTION_SCOPE_INVALID",Message="The held selected All changed its actor policy or bounds."};
            using var cancellation=Bounded(cancellationToken);
            return await provider.ExecuteProjectedAllReadAsync(plan,limits,cancellation.Token,false,this).ConfigureAwait(false);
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
            return await provider.ExecuteEntityCompositionReadAsync(plan,limits,cancellation.Token,this).ConfigureAwait(false);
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
            return await provider.ExecuteProjectedAllReadAsync(plan,limits,cancellation.Token,true,this).ConfigureAwait(false);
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
            return await provider.ExecuteSetCompositionReadAsync(plan,limits,cancellation.Token,this).ConfigureAwait(false);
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
            return await provider.ExecuteProjectedSetReadAsync(plan,limits,cancellation.Token,this).ConfigureAwait(false);
        }
        public async Task<OASISResult<Guid>> FindUniqueKeyHolderAsync(string scope,string value,CancellationToken cancellationToken=default)
        {
            using var cancellation=Bounded(cancellationToken);
            return await provider.ReadUniqueKeyAsync(scope,value,cancellation.Token,this).ConfigureAwait(false);
        }
        public async Task<OASISResult<IReadOnlyList<IHolon>>> ReadCosmicHistoricalVersionsAsync(IHolon current,int minimumVersion,int maximumPayloadBytes,CancellationToken cancellationToken=default)
        {
            if(current==null||!Access.CanRead(current))
                return new(){IsError=true,ErrorCode="COSMIC_TRANSACTION_SCOPE_INVALID",Message="Historical reads require the captured current-record grant."};
            using var cancellation=Bounded(cancellationToken);
            return await provider.ReadHistoricalWindowAsync(current,minimumVersion,maximumPayloadBytes,cancellation.Token,this).ConfigureAwait(false);
        }
        CosmicScalarCapabilities ICosmicQueryScalarStorageProvider.ScalarCapabilities=>CqlScalarCapabilities;
        public async Task<OASISResult<TResult>> ExecuteCosmicScalarAsync<T,TResult>(CosmicScalarPlan<T,TResult> plan,
            CancellationToken cancellationToken=default) where T:IHolon
        {
            if(plan?.Query?.Source?.ReadAccess==null||!plan.Query.Source.ReadAccess.SamePolicy(Access))
                return new(){IsError=true,ErrorCount=1,ErrorCode="COSMIC_TRANSACTION_SCOPE_INVALID",Message="The held scalar changed its actor policy."};
            using var cancellation=Bounded(cancellationToken);
            return await provider.ExecuteCqlScalarAsync(plan,cancellation.Token,this).ConfigureAwait(false);
        }
        CosmicProjectionCapabilities ICosmicQueryProjectionStorageProvider.ProjectionCapabilities=>CqlProjectionCapabilities;
        public async Task<OASISResult<IReadOnlyList<CosmicProjectionRow>>> ExecuteCosmicProjectionAsync<T,TResult>(
            CosmicProjectionPlan<T,TResult> plan,int maximumResults=100,
            int maximumPayloadBytes=CosmicProjectionResults.MaximumPayloadLimit,CancellationToken cancellationToken=default) where T:IHolon
        {
            if(plan?.Query?.Source?.ReadAccess==null||!plan.Query.Source.ReadAccess.SamePolicy(Access)||maximumResults>options.MaximumRows)
                return new(){IsError=true,ErrorCount=1,ErrorCode="COSMIC_TRANSACTION_SCOPE_INVALID",Message="The held projection changed its actor policy or bounds."};
            using var cancellation=Bounded(cancellationToken);
            return await provider.ExecuteProjectionReadAsync(plan,maximumResults,maximumPayloadBytes,cancellation.Token,held:this).ConfigureAwait(false);
        }
        CosmicGroupedCapabilities ICosmicQueryGroupedStorageProvider.GroupedCapabilities=>CqlGroupedCapabilities;
        public async Task<OASISResult<IReadOnlyList<CosmicGroupedRow>>> ExecuteCosmicGroupedAsync<T,TKey,TResult>(
            CosmicGroupedPlan<T,TKey,TResult> plan,int maximumGroups=1000,
            int maximumPayloadBytes=CosmicProjectionResults.MaximumPayloadLimit,CancellationToken cancellationToken=default) where T:IHolon
        {
            if(plan?.Query?.Grouping?.Source?.ReadAccess==null||!plan.Query.Grouping.Source.ReadAccess.SamePolicy(Access)||maximumGroups>options.MaximumRows)
                return new(){IsError=true,ErrorCount=1,ErrorCode="COSMIC_TRANSACTION_SCOPE_INVALID",Message="The held grouping changed its actor policy or bounds."};
            using var cancellation=Bounded(cancellationToken);
            return await provider.ExecuteCqlGroupedAsync(plan,maximumGroups,maximumPayloadBytes,cancellation.Token,this).ConfigureAwait(false);
        }
        CosmicSetQueryCapabilities ICosmicSetQueryStorageProvider.SetQueryCapabilities=>provider.SetQueryCapabilities;
        public async Task<OASISResult<IReadOnlyList<IHolon>>> ExecuteCosmicSetQueryAsync<T>(
            CosmicSetQueryPlan<T> plan,int maximumResults=100,CancellationToken cancellationToken=default) where T:IHolon
        {
            if(plan?.Anchor?.Query?.ReadAccess==null||!plan.Anchor.Query.ReadAccess.SamePolicy(Access)||maximumResults>options.MaximumRows)
                return new(){IsError=true,ErrorCount=1,ErrorCode="COSMIC_TRANSACTION_SCOPE_INVALID",Message="The held set changed its actor policy or bounds."};
            using var cancellation=Bounded(cancellationToken);
            return await ProjectCqlRowsAsync(provider.ExecuteCqlReadAsync(plan.Anchor,maximumResults,cancellation.Token,set:plan,held:this)).ConfigureAwait(false);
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
            return await provider.ExecuteCqlJoinAsync(plan,limits,cancellation.Token,this).ConfigureAwait(false);
        }
        bool ICosmicSetCountQueryStorageProvider.SupportsSetCount=>true;
        public async Task<OASISResult<long>> ExecuteCosmicSetCountAsync<T>(CosmicSetQueryPlan<T> plan,
            CancellationToken cancellationToken=default) where T:IHolon
        {
            if(plan?.Anchor?.Query?.ReadAccess==null||!plan.Anchor.Query.ReadAccess.SamePolicy(Access))
                return new(){IsError=true,ErrorCount=1,ErrorCode="COSMIC_TRANSACTION_SCOPE_INVALID",Message="The held set count changed its actor policy."};
            using var cancellation=Bounded(cancellationToken);
            var read=await provider.ExecuteCqlReadAsync(plan.Anchor,10000,cancellation.Token,countOnly:true,set:plan,held:this).ConfigureAwait(false);
            return new(read.IsError?0:read.Result.Count){IsError=read.IsError,ErrorCount=read.ErrorCount,ErrorCode=read.ErrorCode,Message=read.Message,Exception=read.Exception,IsWarning=read.IsWarning,WarningCount=read.WarningCount,IsLoaded=read.IsLoaded};
        }
        CosmicEntityCompositionCapabilities ICosmicQueryEntityCompositionStorageProvider.EntityCompositionCapabilities=>provider.EntityCompositionCapabilities;
        public async Task<OASISResult<IReadOnlyList<IHolon>>> ExecuteCosmicEntityCompositionAsync<T>(
            CosmicEntityCompositionPlan<T> plan,int maximumResults=100,CancellationToken cancellationToken=default) where T:IHolon
        {
            if(plan?.Source?.Query?.ReadAccess==null||!plan.Source.Query.ReadAccess.SamePolicy(Access)||maximumResults>options.MaximumRows)
                return new(){IsError=true,ErrorCount=1,ErrorCode="COSMIC_TRANSACTION_SCOPE_INVALID",Message="The held entity composition changed its actor policy or bounds."};
            using var cancellation=Bounded(cancellationToken);
            return await ProjectCqlRowsAsync(provider.ExecuteCqlReadAsync(plan.Source,maximumResults,cancellation.Token,composition:plan,held:this)).ConfigureAwait(false);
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
            return await provider.ExecuteProjectionReadAsync(plan.Selection,maximumResults,maximumPayloadBytes,cancellation.Token,entityProjection:plan,held:this).ConfigureAwait(false);
        }
        public async Task<OASISResult<IReadOnlyList<CosmicProjectionRow>>> ExecuteCosmicSetProjectionAsync<T,TResult>(
            CosmicSetProjectionPlan<T,TResult> plan,int maximumResults=100,
            int maximumPayloadBytes=CosmicProjectionResults.MaximumPayloadLimit,CancellationToken cancellationToken=default) where T:IHolon
        {
            if(plan?.Selection?.Query?.Source?.ReadAccess==null||!plan.Selection.Query.Source.ReadAccess.SamePolicy(Access)
                ||plan.Source.Anchor.Query.ReadAccess==null||!plan.Source.Anchor.Query.ReadAccess.SamePolicy(Access)||maximumResults>options.MaximumRows)
                return new(){IsError=true,ErrorCount=1,ErrorCode="COSMIC_TRANSACTION_SCOPE_INVALID",Message="The held set projection changed its actor policy or bounds."};
            using var cancellation=Bounded(cancellationToken);
            return await provider.ExecuteProjectionReadAsync(plan.Selection,maximumResults,maximumPayloadBytes,cancellation.Token,setProjection:plan,held:this).ConfigureAwait(false);
        }
        bool ICosmicQueryEntityCountStorageProvider.SupportsEntityCount=>true;
        public async Task<OASISResult<long>> ExecuteCosmicEntityCountAsync<T>(CosmicEntityCompositionPlan<T> plan,
            CancellationToken cancellationToken=default) where T:IHolon
        {
            if(plan?.Source?.Query?.ReadAccess==null||!plan.Source.Query.ReadAccess.SamePolicy(Access))
                return new(){IsError=true,ErrorCount=1,ErrorCode="COSMIC_TRANSACTION_SCOPE_INVALID",Message="The held entity count changed its actor policy."};
            using var cancellation=Bounded(cancellationToken);
            var read=await provider.ExecuteCqlReadAsync(plan.Source,10000,cancellation.Token,composition:plan,countOnly:true,held:this).ConfigureAwait(false);
            return new(read.IsError?0:read.Result.Count){IsError=read.IsError,ErrorCount=read.ErrorCount,ErrorCode=read.ErrorCode,Message=read.Message,Exception=read.Exception,IsWarning=read.IsWarning,WarningCount=read.WarningCount,IsLoaded=read.IsLoaded};
        }
        public CosmicPessimisticWriteLockScope WriteLockScope=>CosmicPessimisticWriteLockScope.Record;
        public async Task<OASISResult<IHolon>> AcquireWriteLockAsync(Guid id,Guid expectedRevision,CancellationToken token)
        {
            using var cancellation=Bounded(token);
            if(id==Guid.Empty||expectedRevision==Guid.Empty)
                return new(){IsError=true,ErrorCount=1,ErrorCode="COSMIC_TRANSACTION_SCOPE_INVALID",Message="A native write lock requires its authorized identity and revision."};
            await provider._lifecycleGate.WaitAsync(cancellation.Token).ConfigureAwait(false);
            try
            {
                RequireActive();
                const string query="MATCH (n:Holon) WHERE toLower(n.Id)=$lockId AND coalesce(n.ProviderRevisionId,'')=$lockRevision "
                    +"OPTIONAL MATCH (n)-[p:HAS_CQL_PROJECTION]->(n) WITH n,collect(p) AS projections "
                    +"WHERE size(projections)=1 AND n.__cosmicNativeWriteLock IS NULL "
                    +"AND all(p IN projections WHERE p.SchemaVersion=$lockSchema AND p.f_Id=toLower(n.Id) "
                    +"AND coalesce(p.ProviderRevisionId,'')=coalesce(n.ProviderRevisionId,'') AND p.f_CreatedByAvatarId=$lockActor) "
                    +"WITH n LIMIT 2 SET n.__cosmicNativeWriteLock=$lockNonce WITH n REMOVE n.__cosmicNativeWriteLock "
                    +"WITH n OPTIONAL MATCH (n)-[p:HAS_CQL_PROJECTION]->(n) WITH n,collect(p) AS projections "
                    +"WHERE coalesce(n.ProviderRevisionId,'')=$lockRevision AND size(projections)=1 "
                    +"AND all(p IN projections WHERE p.SchemaVersion=$lockSchema AND p.f_Id=toLower(n.Id) "
                    +"AND coalesce(p.ProviderRevisionId,'')=coalesce(n.ProviderRevisionId,'') AND p.f_CreatedByAvatarId=$lockActor) "
                    +"RETURN n.Id AS id,n.ProviderRevisionId AS revision";
                var cursor=await Transaction.RunAsync(query,new Dictionary<string,object>{
                    ["lockId"]=id.ToString("D"),["lockRevision"]=expectedRevision.ToString("D"),
                    ["lockActor"]=Access.ActorId.ToString("D"),["lockSchema"]=NeoCqlProjection.SchemaVersion,
                    ["lockNonce"]=Guid.NewGuid().ToString("D")}).ConfigureAwait(false);
                var count=0;
                while(await cursor.FetchAsync().ConfigureAwait(false))
                {
                    cancellation.Token.ThrowIfCancellationRequested();count++;
                    var row=cursor.Current;
                    if(!Guid.TryParse(row["id"].As<string>(),out var actual)||actual!=id
                        ||!Guid.TryParse(row["revision"].As<string>(),out var revision)||revision!=expectedRevision)
                        throw new System.IO.InvalidDataException("The native lock returned a mismatched identity or revision.");
                }
                if(count!=1)return new(){IsError=true,ErrorCount=1,ErrorCode="COSMIC_WRITE_LOCK_CONFLICT",
                    Message="The record no longer matches its authorized creator/revision or its native identity is conflicting."};
            }
            catch(Exception cause)
            {return new(){IsError=true,ErrorCount=1,ErrorCode=cause is OperationCanceledException?"COSMIC_TRANSACTION_CANCELLED":"COSMIC_WRITE_LOCK_FAILED",
                Message="Neo4j could not acquire and clean its native write lock; rollback is required.",Exception=cause};}
            finally{provider._lifecycleGate.Release();}
            // The temporary property is gone before any private snapshot is decoded.
            // The native node write lock remains owned by this same transaction.
            return await ReadAuthorityRecordAsync(id,cancellation.Token).ConfigureAwait(false);
        }

        public async Task<OASISResult<IHolon>> ReadAuthorityRecordAsync(Guid id,CancellationToken token)
        {
            using var cancellation=Bounded(token);
            var plan=CosmicNativeTransactionAuthorityRead.Plan(id,Authority,CqlCapabilities);
            if(plan.IsError)return new(){IsError=true,ErrorCount=1,ErrorCode=plan.ErrorCode,Message=plan.Message,Exception=plan.Exception};
            var result=await ProjectCqlRowsAsync(provider.ExecuteCqlReadAsync(plan.Result,2,cancellation.Token,held:this,authorityRead:true)).ConfigureAwait(false);
            return CosmicNativeTransactionAuthorityRead.Capture(id,result);
        }
        public async Task<OASISResult<CosmicStagedUnitOfWork>> StageUnitOfWorkAsync(ConditionalHolonUnitOfWorkRequest request,CancellationToken token)
        {
            using var cancellation=Bounded(token);
            if(request==null||request.Write.ActorId!=Access.ActorId||request.Write.Authority!=Authority)
                return new(){IsError=true,ErrorCount=1,ErrorCode="COSMIC_TRANSACTION_SCOPE_INVALID",Message="The staged Neo4j write changed its captured actor or authority."};
            await provider._lifecycleGate.WaitAsync(cancellation.Token).ConfigureAwait(false);
            try
            {
                RequireActive();
                var staged=await provider.StageNativeUnitOfWorkAsync(request,Transaction,cancellation.Token,allowReplay:false).ConfigureAwait(false);
                var result=staged.Result;
                if(result==null||result.IsError||result.IsWarning||!result.IsSaved||result.Result==null)
                    return new(){IsError=true,ErrorCount=1,ErrorCode=result?.ErrorCode??"COSMIC_TRANSACTION_STAGE_INCOMPLETE",
                        Message=result?.Message??"Neo4j did not return a complete provisional outcome.",Exception=result?.Exception};
                return CosmicStagedUnitOfWork.CaptureProvisional(request.Write.OperationId,result.Result);
            }
            finally{provider._lifecycleGate.Release();}
        }
        public async Task CommitAsync(CancellationToken token)
        {RequireActive(false);token.ThrowIfCancellationRequested();commitDispatched=true;await Transaction.CommitAsync().ConfigureAwait(false);completed=true;}
        public async Task RollbackAsync(CancellationToken token)
        {RequireActive(false);token.ThrowIfCancellationRequested();await Transaction.RollbackAsync().ConfigureAwait(false);completed=true;}
        public async ValueTask DisposeAsync()
        {
            if(disposed)return;
            if(!completed&&!commitDispatched){await Transaction.RollbackAsync().ConfigureAwait(false);completed=true;}
            await Transaction.DisposeAsync().ConfigureAwait(false);await session.DisposeAsync().ConfigureAwait(false);disposed=true;
        }
    }
}
