using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MongoDB.Driver;
using NextGenSoftware.Logging;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.Repositories;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.MongoDBOASIS;

public partial class MongoDBOASIS : ICosmicQueryGroupedStorageProvider
{
    private static class GroupContract
    {
        internal static readonly CosmicGroupedCapabilities Value = Create();
        private static CosmicGroupedCapabilities Create()
        {
            var keys = CqlCapabilities.CanonicalFields.Select(field => field.ValueType)
                .Concat(CqlCapabilities.MetadataTypes.Select(type => type.ValueType)).Distinct().ToArray();
            var aggregates = keys.SelectMany(type => new[]
            {
                new CosmicGroupedAggregateOrderingCapability(CosmicScalarOperation.Min, type),
                new CosmicGroupedAggregateOrderingCapability(CosmicScalarOperation.Max, type)
            }).Concat(new[]
            {
                new CosmicGroupedAggregateOrderingCapability(CosmicScalarOperation.Count, typeof(int)),
                new CosmicGroupedAggregateOrderingCapability(CosmicScalarOperation.LongCount, typeof(long))
            }).Concat(new[] { typeof(int), typeof(int?), typeof(long), typeof(long?), typeof(ulong), typeof(ulong?), typeof(decimal), typeof(decimal?), typeof(float), typeof(float?), typeof(double), typeof(double?) }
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
            return new CosmicGroupedCapabilities(CqlProjectionCapabilities, CqlScalarCapabilities,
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
        CancellationToken cancellationToken,MongoHeldTransactionCommands held=null) where T:IHolon
    {
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            var admission = CosmicGroupedPlanner.Admit(plan, Core.Enums.ProviderType.MongoDBOASIS, CqlCapabilities, CqlGroupedCapabilities);
            if (admission.IsError) return OASISResultHelper.CopyOASISResultOnlyWithNoInnerResult<bool, IReadOnlyList<CosmicGroupedRow>>(admission);
            if (maximumGroups < 0 || maximumGroups > plan.Query.Grouping.Options.MaximumGroups
                || maximumPayloadBytes < 0 || maximumPayloadBytes > plan.Query.Grouping.Options.MaximumPayloadBytes)
                return GroupedCqlFailure("CQL_QUERY_LIMIT", "Grouped output bounds are invalid.");
            var command = new MongoCqlTranslator().CompileGrouped(plan.Query, maximumGroups);
            if (!IsProviderActivated || _holonRepository is not HolonRepository repository)
                return GroupedCqlFailure("CQL_PROVIDER_NOT_READY", "Activate MongoDB before native grouping execution.");
            if(held!=null&&!ReferenceEquals(repository,held.Repository))return GroupedCqlFailure("COSMIC_TRANSACTION_SOURCE_CHANGED","The captured MongoDB storage instance changed.");
            var rows = await repository.ExecuteNativeCqlGroupedAsync(command, plan.Query, maximumGroups, maximumPayloadBytes, cancellationToken,held?.Session,held?.Remaining()).ConfigureAwait(false);
            return new OASISResult<IReadOnlyList<CosmicGroupedRow>>(rows) { IsLoaded = true };
        }
        catch (MongoCqlGroupedException cause) { return GroupedCqlFailure(cause.Code, cause.Message, cause); }
        catch (System.IO.InvalidDataException cause) { return GroupedCqlFailure("CQL_DATA_INVALID", cause.Message, cause); }
        catch (OverflowException cause) { return GroupedCqlFailure("CQL_DATA_INVALID", "Native grouping exceeds its declared CLR domain.", cause); }
        catch (MongoCqlLimitException cause) { return GroupedCqlFailure("CQL_QUERY_LIMIT", cause.Message, cause); }
        catch (MongoCqlGraphTimeoutException cause) { return GroupedCqlFailure("CQL_QUERY_TIMEOUT", cause.Message, cause); }
        catch (NotSupportedException cause) { return GroupedCqlFailure("CQL_CAPABILITY_UNSUPPORTED", cause.Message, cause); }
        catch (OperationCanceledException cause) { return GroupedCqlFailure("CQL_QUERY_CANCELLED", cause.Message, cause); }
        catch (MongoCommandException cause) when (cause.Code == 146 || cause.Code == 292)
        { return GroupedCqlFailure("CQL_QUERY_LIMIT", "Projection exceeded its native in-memory budget.", cause); }
        catch (MongoExecutionTimeoutException cause) { return GroupedCqlFailure("CQL_QUERY_TIMEOUT", cause.Message, cause); }
        catch (Exception cause)
        {
            var diagnostic = cause is MongoCommandException command
                ? $"MongoDB grouped CQL command failed with server code {command.Code}."
                : $"MongoDB grouped CQL failed with {cause.GetType().Name}.";
            LoggingManager.Log(diagnostic, LogType.Error);
            return GroupedCqlFailure("CQL_QUERY_FAILED", "MongoDB grouping did not complete.", cause);
        }
    }

    private static OASISResult<IReadOnlyList<CosmicGroupedRow>> GroupedCqlFailure(string code, string message, Exception cause = null)
        => new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message, Exception = cause };
}
