using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Neo4j.Driver;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.Neo4jOASIS;

public partial class Neo4jOASIS : ICosmicQueryGroupedStorageProvider
{
    private static class GroupContract
    {
        internal static readonly CosmicGroupedCapabilities Value = Create();
        private static CosmicGroupedCapabilities Create()
        {
            var keys = CqlCapabilities.CanonicalFields.Select(field => field.ValueType)
                .Concat(CqlCapabilities.MetadataTypes.Select(type => type.ValueType)).Distinct().ToArray();
            // Grouped admission owns its implementation domains independently:
            // enrolling a scalar must not silently enroll an unfinished group path.
            var numericInputs = new[] { typeof(int), typeof(int?), typeof(long), typeof(long?),
                typeof(ulong), typeof(ulong?), typeof(decimal), typeof(decimal?),
                typeof(float), typeof(float?), typeof(double), typeof(double?) };
            var aggregateCapabilities = new CosmicScalarCapabilities(
                new[] { CosmicScalarOperation.Count, CosmicScalarOperation.LongCount, CosmicScalarOperation.Any },
                new[]
                {
                    new CosmicScalarSelectionCapability(CosmicScalarOperation.Min, CqlProjectionCapabilities),
                    new CosmicScalarSelectionCapability(CosmicScalarOperation.Max, CqlProjectionCapabilities),
                    new CosmicScalarSelectionCapability(CosmicScalarOperation.Sum, CqlProjectionCapabilities, numericInputs),
                    new CosmicScalarSelectionCapability(CosmicScalarOperation.Average, CqlProjectionCapabilities, numericInputs)
                });
            var aggregates = keys.SelectMany(type => new[]
            {
                new CosmicGroupedAggregateOrderingCapability(CosmicScalarOperation.Min, type),
                new CosmicGroupedAggregateOrderingCapability(CosmicScalarOperation.Max, type)
            }).Concat(new[]
            {
                new CosmicGroupedAggregateOrderingCapability(CosmicScalarOperation.Count, typeof(int)),
                new CosmicGroupedAggregateOrderingCapability(CosmicScalarOperation.LongCount, typeof(long))
            }).Concat(numericInputs
                .Select(type => new CosmicGroupedAggregateOrderingCapability(CosmicScalarOperation.Sum, type)))
                .Concat(new[] { typeof(decimal), typeof(decimal?), typeof(float), typeof(float?), typeof(double), typeof(double?) }.Select(type =>
                    new CosmicGroupedAggregateOrderingCapability(CosmicScalarOperation.Average, type))).ToArray();
            var comparisons = System.Enum.GetValues<CosmicQueryComparisonOperator>();
            CosmicQueryMetadataCapability Scalar(Type declared)
            {
                var type = Nullable.GetUnderlyingType(declared) ?? declared;
                var integral = !type.IsEnum && (type == typeof(byte) || type == typeof(sbyte) || type == typeof(short)
                    || type == typeof(ushort) || type == typeof(int) || type == typeof(uint) || type == typeof(long));
                return new CosmicQueryMetadataCapability(declared, comparisons,
                    type == typeof(string) ? System.Enum.GetValues<CosmicQueryStringOperator>() : null,
                    supportsMembership: true, supportsMixedNumericComparison: integral);
            }
            var filters = new CosmicGroupedFilteringCapabilities(CosmicQueryFeatures.And | CosmicQueryFeatures.Or | CosmicQueryFeatures.Not
                | CosmicQueryFeatures.NullLiteral | CosmicQueryFeatures.BooleanConstant | CosmicQueryFeatures.StringContains
                | CosmicQueryFeatures.StringStartsWith | CosmicQueryFeatures.StringEndsWith | CosmicQueryFeatures.Membership
                | CosmicQueryFeatures.MixedNumericComparison | CosmicQueryFeatures.FieldComparison,
                keys.Select(Scalar).ToArray(), aggregates.Select(value =>
                    new CosmicGroupedAggregateFilteringCapability(value.Operation, Scalar(value.ValueType))).ToArray());
            // Distinct equality is enrolled independently from ordinary participation counts.
            var distinctTypes = new[] { typeof(Guid), typeof(Guid?), typeof(string), typeof(bool), typeof(bool?),
                typeof(int), typeof(int?), typeof(long), typeof(long?),
                typeof(float), typeof(float?), typeof(double), typeof(double?) };
            var distinct = new CosmicProjectionCapabilities(
                CqlProjectionCapabilities.CanonicalFields.Where(field => distinctTypes.Contains(field.ValueType)).ToArray(),
                CqlProjectionCapabilities.MetadataTypes.Where(distinctTypes.Contains).ToArray(),
                CqlProjectionCapabilities.MaximumColumns);
            if (CqlProjectionCapabilities.MetadataRootKeys != null)
                distinct = distinct.WithMetadataRoots(CqlProjectionCapabilities.MetadataRootKeys);
            return new CosmicGroupedCapabilities(CqlProjectionCapabilities, aggregateCapabilities,
                new CosmicGroupedOrderingCapabilities(keys, aggregates), supportsResultPaging: true, filtering: filters,
                selectedCountCapabilities: CqlProjectionCapabilities, distinctSelectedCountCapabilities: distinct) { SupportsComputedKeys = true, SupportsComputedInt32Reductions = true, SupportsComputedInt32Counts = true };
        }
    }
    public static CosmicGroupedCapabilities CqlGroupedCapabilities => GroupContract.Value;
    public CosmicGroupedCapabilities GroupedCapabilities => CqlGroupedCapabilities;

    public Task<OASISResult<IReadOnlyList<CosmicGroupedRow>>> ExecuteCosmicGroupedAsync<T,TKey,TResult>(
        CosmicGroupedPlan<T,TKey,TResult> plan,int maximumGroups=1000,int maximumPayloadBytes=CosmicProjectionResults.MaximumPayloadLimit,
        CancellationToken cancellationToken=default) where T:IHolon
        =>ExecuteCqlGroupedAsync(plan,maximumGroups,maximumPayloadBytes,cancellationToken);
    private async Task<OASISResult<IReadOnlyList<CosmicGroupedRow>>> ExecuteCqlGroupedAsync<T,TKey,TResult>(
        CosmicGroupedPlan<T,TKey,TResult> plan,int maximumGroups,int maximumPayloadBytes,
        CancellationToken cancellationToken,NeoHeldTransactionCommands held=null) where T:IHolon
    {
        NeoCqlReadBudget readBudget = null;
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            var admission = CosmicGroupedPlanner.Admit(plan, Core.Enums.ProviderType.Neo4jOASIS, CqlCapabilities, CqlGroupedCapabilities);
            if (admission.IsError) return OASISResultHelper.CopyOASISResultOnlyWithNoInnerResult<bool, IReadOnlyList<CosmicGroupedRow>>(admission);
            if (maximumGroups < 0 || maximumGroups > plan.Query.Grouping.Options.MaximumGroups
                || maximumPayloadBytes < 0 || maximumPayloadBytes > plan.Query.Grouping.Options.MaximumPayloadBytes)
                return GroupedCqlFailure("CQL_QUERY_LIMIT", "Grouped output bounds are invalid.");
            if (!IsQuerySourceActivated || _driver == null)
                return GroupedCqlFailure("CQL_PROVIDER_INACTIVE", "Neo4j provider is not activated.");
            var command = CompileCqlGrouped(plan.Query, maximumGroups, maximumPayloadBytes);
            using var budget = readBudget = new NeoCqlReadBudget(maximumPayloadBytes, cancellationToken);
            budget.Check();
            async Task<OASISResult<IReadOnlyList<CosmicGroupedRow>>> ReadWithinOwner(IAsyncTransaction readTransaction, Uri endpoint)
            {
                budget.Check();
                var boundQuery = command.Query;
                var boundParameters = command.Parameters;
                if (CqlCapabilities.SupportsConcreteTypePartitions)
                {
                    var concrete = await CaptureConcreteReadOwnerAsync(readTransaction, endpoint,
                        plan.Query.Source.ConcreteTypeManifests, budget.Check, budget.Token).ConfigureAwait(false);
                    var mutableParameters = new Dictionary<string, object>(command.Parameters);
                    boundQuery = concrete.Bind(boundQuery, mutableParameters);
                    boundParameters = mutableParameters;
                }
                var cursor = await readTransaction.RunAsync(boundQuery, boundParameters).ConfigureAwait(false);
                var rows = new List<CosmicGroupedRow>();
                long work = 0;
                while (true)
                {
                    budget.Check();
                    if (!await cursor.FetchAsync().ConfigureAwait(false)) break;
                    budget.Check();
                    var row = DecodeCqlGrouped(cursor.Current.Values, plan.Query);
                    if (rows.Count >= maximumGroups) throw new NeoCqlLimitException("Grouping exceeds its output-group budget.");
                    work = checked(work + row.InputCount);
                    if (work > CosmicNumericScalarResults.MaximumParticipatingValues)
                        throw new NeoCqlLimitException("Grouping exceeds its cumulative input-work budget.");
                    // Two projection envelopes equal the grouped proof overhead;
                    // keys and selected values are both charged, including repeats.
                    budget.ReserveProjection(row.Keys);
                    budget.ReserveProjection(row.Values);
                    rows.Add(row);
                }
                budget.Check();
                return new OASISResult<IReadOnlyList<CosmicGroupedRow>>(rows.AsReadOnly()) { IsLoaded = true };
            }
            if(held!=null)
            {
                if(!ReferenceEquals(_driver,held.Driver))return GroupedCqlFailure("COSMIC_TRANSACTION_SOURCE_CHANGED","The captured Neo4j driver changed.");
                return await ReadWithinOwner(held.Transaction, held.StorageEndpoint).ConfigureAwait(false);
            }
            await using var readOwner = await LeaseCqlReadAsync(budget.Token).ConfigureAwait(false);
            using var session = readOwner.Driver.AsyncSession(config => config.WithDefaultAccessMode(AccessMode.Read).WithFetchSize(1));
            using var transaction = await session.BeginTransactionAsync(config => config.WithTimeout(TimeSpan.FromSeconds(30))).ConfigureAwait(false);
            budget.Check();
            var result=await ReadWithinOwner(transaction, readOwner.Endpoint).ConfigureAwait(false);
            await transaction.RollbackAsync().ConfigureAwait(false);budget.Check();return result;
        }
        catch (Exception cause) when (cancellationToken.IsCancellationRequested)
        { return GroupedCqlFailure("CQL_QUERY_CANCELLED", "Neo4j CQL read was cancelled.", cause); }
        catch (Exception cause) when (readBudget?.IsTimedOut == true)
        { return GroupedCqlFailure("CQL_QUERY_TIMEOUT", "Neo4j CQL read exceeded its cumulative deadline.", cause); }
        catch (NeoCqlNotReadyException cause)
        { return GroupedCqlFailure("CQL_PROVIDER_NOT_READY", cause.Message, cause); }
        catch (NeoCqlGroupedException cause) { return GroupedCqlFailure(cause.Code, cause.Message, cause); }
        catch (NeoCqlLimitException cause) { return GroupedCqlFailure("CQL_QUERY_LIMIT", cause.Message, cause); }
        catch (NeoCqlTimeoutException cause) { return GroupedCqlFailure("CQL_QUERY_TIMEOUT", cause.Message, cause); }
        catch (Neo4jException cause) when (cause.Code == "Neo.ClientError.Transaction.TransactionTimedOut"
            || cause.Code == "Neo.TransientError.Transaction.TransactionTimedOut" || cause.Code == "Neo.ClientError.Transaction.TransactionTimedOutClientConfiguration")
        { return GroupedCqlFailure(cancellationToken.IsCancellationRequested ? "CQL_QUERY_CANCELLED" : "CQL_QUERY_TIMEOUT", cause.Message, cause); }
        catch (OperationCanceledException cause) { return GroupedCqlFailure("CQL_QUERY_CANCELLED", cause.Message, cause); }
        catch (NotSupportedException cause) { return GroupedCqlFailure("CQL_CAPABILITY_UNSUPPORTED", cause.Message, cause); }
        catch (OverflowException cause) { return GroupedCqlFailure("CQL_DATA_INVALID", "Grouped scalar exceeds its declared CLR domain.", cause); }
        catch (InvalidDataException cause) { return GroupedCqlFailure("CQL_DATA_INVALID", cause.Message, cause); }
        catch (Exception cause) { return GroupedCqlFailure("CQL_PROVIDER_ERROR", cause.Message, cause); }
    }

    private static OASISResult<IReadOnlyList<CosmicGroupedRow>> GroupedCqlFailure(string code, string message, Exception cause = null)
        => new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message, Exception = cause };
}
