using System;
using System.Threading;
using System.Threading.Tasks;
using MongoDB.Driver;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.Repositories;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.MongoDBOASIS;

public partial class MongoDBOASIS : ICosmicQueryProjectedAllStorageProvider, ICosmicQueryEntityProjectionCardinalityStorageProvider, ICosmicQueryEntityProjectionNumericStorageProvider, ICosmicQueryEntityProjectedAllStorageProvider
{
    public bool SupportsEntityProjectedAll=>true;
    public Task<OASISResult<CosmicProjectedAllPacket>> ExecuteCosmicEntityProjectedAllAsync<T,TResult>(
        CosmicProjectedAllPlan<T,TResult> plan,CosmicProjectionCompositionExecutionLimits limits,CancellationToken cancellationToken=default) where T:IHolon
        => ExecuteProjectedAllReadAsync(plan,limits,cancellationToken,true);

    public bool SupportsEntityProjectionNumeric => true;
    public bool SupportsEntityProjectionCardinality=>true;
    public bool SupportsEntityProjectionComposition => true;
    public Task<OASISResult<CosmicProjectionCompositionPacket>> ExecuteCosmicEntityProjectionCompositionAsync<T,TResult>(
        CosmicProjectionCompositionPlan<T,TResult> plan,CosmicProjectionCompositionExecutionLimits limits,
        CancellationToken cancellationToken=default) where T:IHolon
        => ExecuteEntityCompositionReadAsync(plan,limits,cancellationToken);

    private Task<OASISResult<CosmicProjectionCompositionPacket>> ExecuteEntityCompositionReadAsync<T,TResult>(
        CosmicProjectionCompositionPlan<T,TResult> plan,CosmicProjectionCompositionExecutionLimits limits,
        CancellationToken cancellationToken,MongoHeldTransactionCommands held=null) where T:IHolon
        => ExecuteSelectedCqlAsync(async () =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            var admission=CosmicProjectionCompositionPlanner.AdmitEntityExecution(plan,this,limits);
            if(admission.IsError)return OASISResultHelper.CopyOASISResultOnlyWithNoInnerResult<bool,CosmicProjectionCompositionPacket>(admission);
            var command=new MongoCqlTranslator().CompileComposition(plan,limits);
            if(!IsProviderActivated || _holonRepository is not HolonRepository repository)
                return SelectedCqlFailure<CosmicProjectionCompositionPacket>("CQL_PROVIDER_NOT_READY","Activate MongoDB before entity-selected composition execution.");
            if(held!=null&&!ReferenceEquals(repository,held.Repository))
                return SelectedCqlFailure<CosmicProjectionCompositionPacket>("COSMIC_TRANSACTION_SOURCE_CHANGED","The captured MongoDB repository changed.");
            var packet=await repository.ExecuteNativeCqlCompositionAsync(command,plan.Query,limits,cancellationToken,held?.Session,held?.Remaining()).ConfigureAwait(false);
            return new OASISResult<CosmicProjectionCompositionPacket>(packet){IsLoaded=true};
        });

    private static class SelectedNumericContract
    {
        private static readonly Type[] Domains = { typeof(int), typeof(int?), typeof(long), typeof(long?), typeof(ulong), typeof(ulong?), typeof(decimal), typeof(decimal?), typeof(float), typeof(float?), typeof(double), typeof(double?) };
        internal static readonly CosmicScalarCapabilities Value = new(Array.Empty<CosmicScalarOperation>(), new[]
        {
            new CosmicScalarSelectionCapability(CosmicScalarOperation.Sum, CqlProjectionCapabilities, Domains),
            new CosmicScalarSelectionCapability(CosmicScalarOperation.Average, CqlProjectionCapabilities, Domains,
                supportsInt32DoubleAverage: true, supportsInt64DoubleAverage: true)
        });
    }
    private static class CompositionContract
    {
        internal static readonly CosmicProjectionCompositionCapabilities Value = new(
            CosmicSelectedStageFeatures.Filter | CosmicSelectedStageFeatures.Ordering | CosmicSelectedStageFeatures.Paging | CosmicSelectedStageFeatures.Reverse | CosmicSelectedStageFeatures.Distinct,
            CqlGroupedCapabilities.FilteringCapabilities.Features, CqlGroupedCapabilities.FilteringCapabilities.Keys,
            CqlGroupedCapabilities.OrderingCapabilities.KeyTypes, 32, supportsAll: true, supportsCardinality: true, numericReductions: SelectedNumericContract.Value, extremaDomains: CqlGroupedCapabilities.OrderingCapabilities.KeyTypes);
    }
    public static CosmicProjectionCompositionCapabilities CqlCompositionCapabilities => CompositionContract.Value;
    public CosmicProjectionCompositionCapabilities CompositionCapabilities => CqlCompositionCapabilities;

    public Task<OASISResult<CosmicProjectionCompositionPacket>> ExecuteCosmicProjectionCompositionAsync<T, TResult>(
        CosmicProjectionCompositionPlan<T, TResult> plan, CosmicProjectionCompositionExecutionLimits limits,
        CancellationToken cancellationToken = default) where T : IHolon
        => ExecuteCompositionReadAsync(plan,limits,cancellationToken);

    private Task<OASISResult<CosmicProjectionCompositionPacket>> ExecuteCompositionReadAsync<T,TResult>(
        CosmicProjectionCompositionPlan<T,TResult> plan,CosmicProjectionCompositionExecutionLimits limits,
        CancellationToken cancellationToken,MongoHeldTransactionCommands held=null) where T:IHolon
        => ExecuteSelectedCqlAsync(async () =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            var admission = CosmicProjectionCompositionPlanner.AdmitExecution(plan, Core.Enums.ProviderType.MongoDBOASIS,
                CqlCapabilities, CqlProjectionCapabilities, CqlCompositionCapabilities, limits);
            if (admission.IsError) return OASISResultHelper.CopyOASISResultOnlyWithNoInnerResult<bool, CosmicProjectionCompositionPacket>(admission);
            var command = new MongoCqlTranslator().CompileComposition(plan, limits);
            if (!IsProviderActivated || _holonRepository is not HolonRepository repository)
                return SelectedCqlFailure<CosmicProjectionCompositionPacket>("CQL_PROVIDER_NOT_READY", "Activate MongoDB before native composition execution.");
            if(held!=null&&!ReferenceEquals(repository,held.Repository))
                return SelectedCqlFailure<CosmicProjectionCompositionPacket>("COSMIC_TRANSACTION_SOURCE_CHANGED","The captured MongoDB repository changed.");
            var packet = await repository.ExecuteNativeCqlCompositionAsync(command, plan.Query, limits, cancellationToken,held?.Session,held?.Remaining()).ConfigureAwait(false);
            return new OASISResult<CosmicProjectionCompositionPacket>(packet) { IsLoaded = true };
        });

    public Task<OASISResult<CosmicProjectedAllPacket>> ExecuteCosmicProjectedAllAsync<T,TResult>(
        CosmicProjectedAllPlan<T,TResult> plan,CosmicProjectionCompositionExecutionLimits limits,CancellationToken cancellationToken=default) where T:IHolon
        => ExecuteProjectedAllReadAsync(plan,limits,cancellationToken,false);

    private Task<OASISResult<CosmicProjectedAllPacket>> ExecuteProjectedAllReadAsync<T,TResult>(
        CosmicProjectedAllPlan<T,TResult> plan,CosmicProjectionCompositionExecutionLimits limits,CancellationToken cancellationToken,bool entity,MongoHeldTransactionCommands held=null) where T:IHolon
        => ExecuteSelectedCqlAsync(async () =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            var admission = entity ? CosmicProjectedAllPlanner.AdmitEntityExecution(plan,this,limits)
                : CosmicProjectedAllPlanner.AdmitExecution(plan, Core.Enums.ProviderType.MongoDBOASIS,
                CqlCapabilities, CqlProjectionCapabilities, CqlCompositionCapabilities, limits);
            if (admission.IsError) return OASISResultHelper.CopyOASISResultOnlyWithNoInnerResult<bool, CosmicProjectedAllPacket>(admission);
            var command = new MongoCqlTranslator().CompileProjectedAll(plan, limits);
            if (!IsProviderActivated || _holonRepository is not HolonRepository repository)
                return SelectedCqlFailure<CosmicProjectedAllPacket>("CQL_PROVIDER_NOT_READY", "Activate MongoDB before native projected All execution.");
            if(held!=null&&!ReferenceEquals(repository,held.Repository))
                return SelectedCqlFailure<CosmicProjectedAllPacket>("COSMIC_TRANSACTION_SOURCE_CHANGED","The captured MongoDB repository changed.");
            var packet = await repository.ExecuteNativeCqlProjectedAllAsync(command, plan.Query.Projection, limits, cancellationToken,held?.Session,held?.Remaining()).ConfigureAwait(false);
            return new OASISResult<CosmicProjectedAllPacket>(packet) { IsLoaded = true };
        });

    // Selected composition and its terminals share one provider error boundary
    // and the repository's one snapshot/deadline owner.
    private static async Task<OASISResult<TOutput>> ExecuteSelectedCqlAsync<TOutput>(Func<Task<OASISResult<TOutput>>> invoke)
    {
        try { return await invoke().ConfigureAwait(false); }
        catch (System.IO.InvalidDataException cause) { return SelectedCqlFailure<TOutput>("CQL_DATA_INVALID", cause.Message, cause); }
        catch (OverflowException cause) { return SelectedCqlFailure<TOutput>("CQL_DATA_INVALID", cause.Message, cause); }
        catch (MongoCqlLimitException cause) { return SelectedCqlFailure<TOutput>("CQL_QUERY_LIMIT", cause.Message, cause); }
        catch (MongoCqlGraphTimeoutException cause) { return SelectedCqlFailure<TOutput>("CQL_QUERY_TIMEOUT", cause.Message, cause); }
        catch (NotSupportedException cause) { return SelectedCqlFailure<TOutput>("CQL_CAPABILITY_UNSUPPORTED", cause.Message, cause); }
        catch (OperationCanceledException cause) { return SelectedCqlFailure<TOutput>("CQL_QUERY_CANCELLED", cause.Message, cause); }
        catch (MongoCommandException cause) when (cause.Code == 146 || cause.Code == 292)
        { return SelectedCqlFailure<TOutput>("CQL_QUERY_LIMIT", "Selected execution exceeded its native in-memory budget.", cause); }
        catch (MongoExecutionTimeoutException cause) { return SelectedCqlFailure<TOutput>("CQL_QUERY_TIMEOUT", cause.Message, cause); }
        catch (Exception cause) { return SelectedCqlFailure<TOutput>("CQL_QUERY_FAILED", "MongoDB native selected execution did not complete.", cause); }
    }

    private static OASISResult<TOutput> SelectedCqlFailure<TOutput>(string code, string message, Exception cause = null)
        => new() { IsError = true, ErrorCode = code, Message = message, Exception = cause };
}
