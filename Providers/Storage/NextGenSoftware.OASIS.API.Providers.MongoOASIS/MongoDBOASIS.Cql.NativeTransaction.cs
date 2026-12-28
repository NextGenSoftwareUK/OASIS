using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MongoDB.Driver;
using NativeProviderType=NextGenSoftware.OASIS.API.Core.Enums.ProviderType;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.Repositories;
using NextGenSoftware.OASIS.Common;
namespace NextGenSoftware.OASIS.API.Providers.MongoDBOASIS;

public partial class MongoDBOASIS:ICosmicNativeTransactionIsolationStorageProvider
{

    public CosmicNativeTransactionIsolationLevel NativeIsolationLevel=>CosmicNativeTransactionIsolationLevel.Snapshot;

    public async Task<OASISResult<ICosmicNativeTransactionCommands>> OpenCosmicNativeTransactionAsync(
        CosmicQueryReadAccess access,CosmicNativeTransactionOptions options,CancellationToken token=default)
    {
        try
        {
            if(access==null||access.ActorId==Guid.Empty||options==null
                ||access.Authority.HasValue&&access.Authority.Value!=NativeProviderType.MongoDBOASIS)
                return new(){IsError=true,ErrorCount=1,ErrorCode="COSMIC_TRANSACTION_SCOPE_INVALID",Message="Bind one native MongoDB actor and transaction bounds."};
            var isolation=CosmicNativeTransactionIsolationAdmission.Admit(options,NativeIsolationLevel);
            if(isolation.IsError)return new(){IsError=true,ErrorCount=1,ErrorCode=isolation.ErrorCode,Message=isolation.Message};
            if(!IsProviderActivated||_holonRepository is not HolonRepository repository)
                return new(){IsError=true,ErrorCount=1,ErrorCode="CQL_PROVIDER_NOT_READY",Message="Activate MongoDB before opening a held transaction."};
            using var deadline=CancellationTokenSource.CreateLinkedTokenSource(token);deadline.CancelAfter(options.Duration);
            var session=await repository.OpenHeldTransactionAsync(deadline.Token).ConfigureAwait(false);
            return new(new MongoHeldTransactionCommands(this,repository,session,access,options));
        }
        catch(Exception cause)
        {return new(){IsError=true,ErrorCount=1,ErrorCode=cause is OperationCanceledException?"COSMIC_TRANSACTION_CANCELLED":"COSMIC_TRANSACTION_OPEN_FAILED",
            Message="The MongoDB native transaction could not start.",Exception=cause};}
    }

    private sealed class MongoHeldTransactionCommands:ICosmicNativeTransactionStorageIdentityCommands,ICosmicNativeTransactionBatchAuthorityCommands,ICosmicNativePessimisticWriteLockCommands,ICosmicNativeTransactionIsolationCommands,ICosmicQueryStorageProvider,ICosmicQueryScalarStorageProvider,ICosmicQueryProjectionStorageProvider,ICosmicQueryGroupedStorageProvider,ICosmicSetQueryStorageProvider,ICosmicQueryJoinStorageProvider,ICosmicSetCountQueryStorageProvider,ICosmicQueryEntityCompositionStorageProvider,ICosmicQueryEntityProjectionStorageProvider,ICosmicQuerySetProjectionStorageProvider,ICosmicQueryEntityCountStorageProvider,ICosmicQueryProjectionCompositionStorageProvider,ICosmicQueryProjectedAllStorageProvider,ICosmicQueryEntityProjectionCardinalityStorageProvider,ICosmicQueryEntityProjectionNumericStorageProvider,ICosmicQueryEntityProjectedAllStorageProvider,ICosmicQuerySetProjectionCompositionStorageProvider,ICosmicQueryProjectedSetCountStorageProvider,ICosmicQueryProjectedSetNumericStorageProvider,ICosmicUniqueKeyStorageProvider,ICosmicHistoricalVersionStorageProvider,ICosmicNativeRoutineStorageProvider
    {
        private readonly MongoDBOASIS provider;
        private readonly CosmicNativeTransactionOptions options;
        private readonly System.Diagnostics.Stopwatch elapsed=System.Diagnostics.Stopwatch.StartNew();
        private bool commitDispatched,completed,disposed;
        internal HolonRepository Repository {get;}
        internal IClientSessionHandle Session {get;}
        public CosmicQueryReadAccess Access {get;}
        public NativeProviderType Authority=>NativeProviderType.MongoDBOASIS;
        public CosmicNativeTransactionIsolationLevel IsolationLevel=>provider.NativeIsolationLevel;
        public async Task<OASISResult<CosmicStorageIdentity>> ReadStorageIdentityAsync(CancellationToken token)
        {
            try
            {
                using var cancellation=Bounded(token);
                var identity=await Repository.ReadHeldStorageIdentityAsync(Session,cancellation.Token).ConfigureAwait(false);
                cancellation.Token.ThrowIfCancellationRequested();
                return new(identity){IsLoaded=true};
            }
            catch(Exception cause)
            {return new(){IsError=true,ErrorCount=1,ErrorCode=cause is OperationCanceledException?"COSMIC_TRANSACTION_CANCELLED":"COSMIC_TRANSACTION_STORAGE_IDENTITY_NOT_READY",
                Message="The held native store identity could not be read; no identity was created or repaired.",Exception=cause};}
        }
        public ICosmicQueryStorageProvider Reads=>this;
        NativeProviderType ICosmicQueryStorageProvider.QueryProviderType=>Authority;
        CosmicQueryCapabilities ICosmicQueryStorageProvider.QueryCapabilities=>CqlCapabilities;
        internal MongoHeldTransactionCommands(MongoDBOASIS provider,HolonRepository repository,IClientSessionHandle session,
            CosmicQueryReadAccess access,CosmicNativeTransactionOptions options)
        {this.provider=provider;Repository=repository;Session=session;Access=access;this.options=options;}
        internal TimeSpan Remaining()=>options.Duration-elapsed.Elapsed;
        private void RequireActive()
        {if(disposed||completed||commitDispatched)throw new InvalidOperationException("The native MongoDB transaction is no longer active.");}
        private CancellationTokenSource Bounded(CancellationToken token)
        {
            RequireActive();var remaining=Remaining();
            if(remaining<=TimeSpan.Zero)throw new OperationCanceledException("The held MongoDB transaction deadline expired.",token);
            var cancellation=CancellationTokenSource.CreateLinkedTokenSource(token);cancellation.CancelAfter(remaining);return cancellation;
        }
        public async Task<OASISResult<IReadOnlyList<IHolon>>> ExecuteCosmicQueryAsync<T>(CosmicQueryPlan<T> plan,
            int maximumResults=100,CancellationToken cancellationToken=default) where T:IHolon
        {
            if(plan?.Query.ReadAccess==null||!plan.Query.ReadAccess.SamePolicy(Access)||maximumResults>options.MaximumRows
                ||plan.Query.GraphOptions!=null&&plan.Query.GraphOptions.MaximumNodes>options.MaximumRows)
                return CqlFailure("COSMIC_TRANSACTION_SCOPE_INVALID","The held MongoDB read changed its actor policy or bounds.");
            using var cancellation=Bounded(cancellationToken);
            return await provider.ExecuteCqlRowsAsync(plan,maximumResults,cancellation.Token,held:this).ConfigureAwait(false);
        }
        /// <summary>Q59: the routine runs inside this held MongoDB transaction session, under its captured actor policy.</summary>
        public async Task<OASISResult<CosmicNativeRoutinePacket>> ExecuteCosmicNativeRoutineAsync(CosmicNativeRoutineInvocation invocation,
            CancellationToken cancellationToken=default)
        {
            if(invocation==null||invocation.MaximumRows>options.MaximumRows
                ||invocation.Visible!=null&&(invocation.Visible.Query.ReadAccess==null||!invocation.Visible.Query.ReadAccess.SamePolicy(Access)))
                return new(){IsError=true,ErrorCount=1,ErrorCode="COSMIC_TRANSACTION_SCOPE_INVALID",Message="The held MongoDB routine changed its actor policy or bounds."};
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
            return await provider.ExecuteCqlRowsAsync(plan.Anchor,maximumResults,cancellation.Token,set:plan,held:this).ConfigureAwait(false);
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
            return await provider.ExecuteCqlSetCountAsync(plan,cancellation.Token,this).ConfigureAwait(false);
        }
        CosmicEntityCompositionCapabilities ICosmicQueryEntityCompositionStorageProvider.EntityCompositionCapabilities=>provider.EntityCompositionCapabilities;
        public async Task<OASISResult<IReadOnlyList<IHolon>>> ExecuteCosmicEntityCompositionAsync<T>(
            CosmicEntityCompositionPlan<T> plan,int maximumResults=100,CancellationToken cancellationToken=default) where T:IHolon
        {
            if(plan?.Source?.Query?.ReadAccess==null||!plan.Source.Query.ReadAccess.SamePolicy(Access)||maximumResults>options.MaximumRows)
                return new(){IsError=true,ErrorCount=1,ErrorCode="COSMIC_TRANSACTION_SCOPE_INVALID",Message="The held entity composition changed its actor policy or bounds."};
            using var cancellation=Bounded(cancellationToken);
            return await provider.ExecuteCqlRowsAsync(plan.Source,maximumResults,cancellation.Token,composition:plan,held:this).ConfigureAwait(false);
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
            return await provider.ExecuteCqlEntityCountAsync(plan,cancellation.Token,this).ConfigureAwait(false);
        }
        public CosmicPessimisticWriteLockScope WriteLockScope=>CosmicPessimisticWriteLockScope.Record;
        public async Task<OASISResult<IHolon>> AcquireWriteLockAsync(Guid id,Guid expectedRevision,CancellationToken token)
        {
            using var cancellation=Bounded(token);
            if(id==Guid.Empty||expectedRevision==Guid.Empty||!provider.IsProviderActivated
                ||!ReferenceEquals(provider._holonRepository,Repository))
                return new(){IsError=true,ErrorCount=1,ErrorCode="COSMIC_TRANSACTION_SCOPE_INVALID",Message="The native MongoDB lock changed its identity, revision or captured source."};
            try
            {
                var acquired=await Repository.AcquireHeldWriteLockAsync(id,expectedRevision,Access.ActorId,
                    Session,Remaining,cancellation.Token).ConfigureAwait(false);
                if(!acquired)return new(){IsError=true,ErrorCount=1,ErrorCode="COSMIC_WRITE_LOCK_CONFLICT",
                    Message="The record no longer matches the authorized creator/revision or its reserved lock slot is occupied."};
                return await ReadAuthorityRecordAsync(id,cancellation.Token).ConfigureAwait(false);
            }
            catch(Exception cause)
            {return new(){IsError=true,ErrorCount=1,ErrorCode=cause is OperationCanceledException?"COSMIC_TRANSACTION_CANCELLED":"COSMIC_WRITE_LOCK_FAILED",
                Message="MongoDB could not acquire and clean its native write lock; rollback is required.",Exception=cause};}
        }

        public async Task<OASISResult<IHolon>> ReadAuthorityRecordAsync(Guid id,CancellationToken token)
        {
            using var cancellation=Bounded(token);
            var plan=CosmicNativeTransactionAuthorityRead.Plan(id,Authority,CqlCapabilities);
            if(plan.IsError)return new(){IsError=true,ErrorCount=1,ErrorCode=plan.ErrorCode,Message=plan.Message,Exception=plan.Exception};
            var result=await provider.ExecuteCqlRowsAsync(plan.Result,2,cancellation.Token,held:this,authorityRead:true).ConfigureAwait(false);
            return CosmicNativeTransactionAuthorityRead.Capture(id,result);
        }
        /// <summary>One native find for the private authority snapshots of every requested identity (the same plan,
        /// translator, concrete-type capture and held session as the point read, with an identity membership).</summary>
        public async Task<OASISResult<IReadOnlyList<IHolon>>> ReadAuthorityRecordsAsync(IReadOnlyList<Guid> ids,CancellationToken token)
        {
            using var cancellation=Bounded(token);
            var plan=CosmicNativeTransactionAuthorityRead.PlanMany(ids,Authority,CqlCapabilities);
            if(plan.IsError)return new(){IsError=true,ErrorCount=1,ErrorCode=plan.ErrorCode,Message=plan.Message,Exception=plan.Exception};
            var result=await provider.ExecuteCqlRowsAsync(plan.Result,ids.Count+1,cancellation.Token,held:this,authorityRead:true).ConfigureAwait(false);
            return CosmicNativeTransactionAuthorityRead.CaptureMany(ids,result);
        }
        public async Task<OASISResult<CosmicStagedUnitOfWork>> StageUnitOfWorkAsync(ConditionalHolonUnitOfWorkRequest request,CancellationToken token)
        {
            using var cancellation=Bounded(token);
            var result=await provider.ExecuteConditionalUnitOfWorkWithinOwnerAsync(request,cancellation.Token,this).ConfigureAwait(false);
            if(result==null||result.IsError||result.IsWarning||!result.IsSaved||result.Result==null)
                return new(){IsError=true,ErrorCount=1,ErrorCode=result?.ErrorCode??"COSMIC_TRANSACTION_STAGE_INCOMPLETE",
                    Message=result?.Message??"MongoDB did not return a complete provisional write outcome.",Exception=result?.Exception};
            return CosmicStagedUnitOfWork.CaptureProvisional(request.Write.OperationId,result.Result);
        }
        public async Task CommitAsync(CancellationToken token)
        {
            RequireActive();commitDispatched=true;
            await Session.CommitTransactionAsync(token).ConfigureAwait(false);completed=true;
        }
        public async Task RollbackAsync(CancellationToken token)
        {
            RequireActive();
            if(Session.IsInTransaction)await Session.AbortTransactionAsync(token).ConfigureAwait(false);
            completed=true;
        }
        public async ValueTask DisposeAsync()
        {
            if(disposed)return;
            if(!completed&&!commitDispatched&&Session.IsInTransaction)
            {
                using var cleanup=new CancellationTokenSource(options.Duration);
                await Session.AbortTransactionAsync(cleanup.Token).ConfigureAwait(false);completed=true;
            }
            Session.Dispose();disposed=true;
        }
    }
}
