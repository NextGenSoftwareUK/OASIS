using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Neo4j.Driver;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.Neo4jOASIS;

public partial class Neo4jOASIS : ICosmicQueryScalarStorageProvider
{
    private static class ScalarContract
    {
        internal static readonly CosmicScalarCapabilities Capabilities = new(
            new[] { CosmicScalarOperation.Count, CosmicScalarOperation.LongCount, CosmicScalarOperation.Any, CosmicScalarOperation.All },
            new[]
            {
                new CosmicScalarSelectionCapability(CosmicScalarOperation.Min, CqlProjectionCapabilities),
                new CosmicScalarSelectionCapability(CosmicScalarOperation.Max, CqlProjectionCapabilities),
                new CosmicScalarSelectionCapability(CosmicScalarOperation.Sum, CqlProjectionCapabilities,
                    new[] { typeof(int), typeof(int?), typeof(long), typeof(long?), typeof(ulong), typeof(ulong?), typeof(decimal), typeof(decimal?), typeof(float), typeof(float?), typeof(double), typeof(double?) }),
                new CosmicScalarSelectionCapability(CosmicScalarOperation.Average, CqlProjectionCapabilities,
                    new[] { typeof(int), typeof(int?), typeof(long), typeof(long?), typeof(ulong), typeof(ulong?), typeof(decimal), typeof(decimal?), typeof(float), typeof(float?), typeof(double), typeof(double?) }, supportsInt32DoubleAverage: true, supportsInt64DoubleAverage: true)
            }, supportsAllChildren: true, supportsAllDescendants: true, supportsAllChildDescendants: true, supportsAllDescendantPredicates: true, supportsPostWindowCardinality: true);
    }
    public static CosmicScalarCapabilities CqlScalarCapabilities => ScalarContract.Capabilities;
    public CosmicScalarCapabilities ScalarCapabilities => CqlScalarCapabilities;

    public Task<OASISResult<TResult>> ExecuteCosmicScalarAsync<T, TResult>(CosmicScalarPlan<T, TResult> plan,
        CancellationToken cancellationToken = default) where T : IHolon
        =>ExecuteCqlScalarAsync(plan,cancellationToken);
    private async Task<OASISResult<TResult>> ExecuteCqlScalarAsync<T,TResult>(CosmicScalarPlan<T,TResult> plan,
        CancellationToken cancellationToken,NeoHeldTransactionCommands held=null) where T:IHolon
    {
        NeoCqlReadBudget readBudget = null;
        try
        {
            var admission = CosmicScalarPlanner.Admit(plan, Core.Enums.ProviderType.Neo4jOASIS, CqlCapabilities, CqlScalarCapabilities);
            if (admission.IsError) return OASISResultHelper.CopyOASISResultOnlyWithNoInnerResult<bool, TResult>(admission);
            var source = plan.Query.Source;
            var compiled = CompileCqlSource(source);
            cancellationToken.ThrowIfCancellationRequested();
            var numeric = plan.Query.Operation == CosmicScalarOperation.Sum || plan.Query.Operation == CosmicScalarOperation.Average;
            var selected = plan.Query.Selector != null;
            var inputType = numeric ? Nullable.GetUnderlyingType(plan.Query.Selector.ValueType) ?? plan.Query.Selector.ValueType : null;
            var decimalInput = inputType == typeof(decimal);
            var floatingWidth = inputType == typeof(float) ? CosmicFloatingAggregateResults.SingleLimbCount
                : inputType == typeof(double) ? CosmicFloatingAggregateResults.DoubleLimbCount : 0;
            // An empty result window cannot suppress protected relationship
            // validation. Only an unprotected empty query can avoid native I/O.
            var plainEmpty = !CqlCapabilities.SupportsConcreteTypePartitions && source.Limit == 0 && !compiled.Translator.HasRelationship && !compiled.RequiresSourceValidation;
            if (plainEmpty && plan.Query.UsesInt64DoubleAverage)
                return CosmicNumericScalarResults.FromCheckedInt64AverageParts(plan.Query, 0, 0, 0, false);
            if (plainEmpty && numeric && floatingWidth != 0)
                return CosmicFloatingAggregateResults.FromParts(plan.Query, new long[floatingWidth], 0);
            if (plainEmpty && numeric) return decimalInput
                ? CosmicDecimalScalarResults.FromParts(plan.Query, new long[7], 0)
                : CosmicNumericScalarResults.FromParts(plan.Query, 0, 0, 0);
            if (plainEmpty) return selected ? CosmicSelectedScalarResults.FromValue(plan.Query, null, false)
                : CosmicScalarResults.FromCount(plan.Query, 0);
            if (!IsQuerySourceActivated || _driver == null) return ScalarCqlFailure<TResult>("CQL_PROVIDER_INACTIVE", "Neo4j provider is not activated.");

            if(held!=null&&!ReferenceEquals(_driver,held.Driver))
                return ScalarCqlFailure<TResult>("COSMIC_TRANSACTION_SOURCE_CHANGED","The captured Neo4j driver changed.");
            var parameters = compiled.Translator.Parameters;
            parameters.Add("countOffset", (long)source.Offset);
            parameters.Add("countTake", source.Limit.HasValue ? (long)source.Limit.Value : long.MaxValue);
            var traversalError = compiled.Translator.TraversalClauses.Count == 0 ? "" :
                " UNION ALL " + compiled.EligibleSource + "WHERE " + compiled.Cycle + " OR " + compiled.TraversalLimit
                + " RETURN 0 AS value,false AS valid," + compiled.Cycle + " AS traversalCycle,"
                + compiled.TraversalLimit + " AS traversalLimit LIMIT 1";
            var query = "CALL { " + compiled.Source
                + "WHERE NOT valid RETURN 0 AS value,false AS valid,false AS traversalCycle,false AS traversalLimit LIMIT 1"
                + traversalError + " UNION ALL " + compiled.EligibleSource + "WHERE (" + compiled.DescendantPredicate
                + ") AND NOT(" + compiled.Cycle + " OR " + compiled.TraversalLimit + ") "
                + "WITH count(*) AS total RETURN CASE WHEN total <= $countOffset THEN 0 "
                + "WHEN total-$countOffset > $countTake THEN $countTake ELSE total-$countOffset END AS value,"
                + "true AS valid,false AS traversalCycle,false AS traversalLimit } RETURN value,valid,traversalCycle,traversalLimit";

            if (plan.Query.CardinalityPredicate != null) query = CompileCqlCardinalityPredicate(compiled, plan.Query);
            else if (plan.Query.Operation == CosmicScalarOperation.All) query = CompileCqlAll(compiled, plan.Query);
            else if (numeric) query = CompileCqlNumeric(compiled, plan.Query);
            else if (selected) query = CompileCqlExtremum(compiled, plan.Query);
            // ReserveProjection includes 32 bytes of envelope overhead; the
            // selected scalar itself retains the common exact 32 MiB bound.
            using var budget = readBudget = new NeoCqlReadBudget(selected ? CosmicProjectionResults.MaximumPayloadLimit + 32 : 1024, cancellationToken);
            budget.Check();
            async Task<OASISResult<TResult>> ReadWithinOwner(IAsyncTransaction readTransaction, Uri endpoint)
            {
                budget.Check();
                var boundQuery = query;
                var boundParameters = parameters;
                if (CqlCapabilities.SupportsConcreteTypePartitions)
                {
                    var concrete = await CaptureConcreteReadOwnerAsync(readTransaction, endpoint,
                        source.ConcreteTypeManifests, budget.Check, budget.Token).ConfigureAwait(false);
                    boundQuery = concrete.Bind(boundQuery, boundParameters);
                }
                var cursor = await readTransaction.RunAsync(boundQuery, boundParameters).ConfigureAwait(false);
                var observed = false;
                long count = 0;
                object selectedValue = null;
                var hasSelectedValue = false;
                NeoCqlNumericValue numericValue = null;
                while (true)
                {
                    budget.Check();
                    if (!await cursor.FetchAsync().ConfigureAwait(false)) break;
                    budget.Check();
                    var row = cursor.Current;
                    if (row["traversalCycle"].As<bool>()) throw new InvalidDataException("Neo4j scalar traversal encountered a cycle.");
                    if (row["traversalLimit"].As<bool>()) throw new NeoCqlLimitException("Neo4j scalar traversal exceeds its visited-node budget.");
                    if (!row["valid"].As<bool>()) throw new InvalidDataException("Neo4j scalar ownership, membership or selected-value domain is invalid.");
                    if (observed) throw new InvalidDataException("Neo4j scalar returned multiple native values.");
                    if (numeric)
                    {
                        numericValue = plan.Query.UsesInt64DoubleAverage
                            ? DecodeCqlCheckedNumeric(row.Values, Nullable.GetUnderlyingType(plan.Query.Selector.ValueType) == null)
                            : DecodeCqlNumeric(row.Values, decimalInput, Nullable.GetUnderlyingType(plan.Query.Selector.ValueType) == null, floatingWidth);
                    }
                    else if (selected)
                    {
                        if (row["payloadLimit"].As<bool>()) throw new NeoCqlLimitException("Selected scalar exceeds its native payload bound.");
                        if (row["present"] is not long present || present < 0)
                            throw new InvalidDataException("Selected scalar requires a nonnegative participating-value count.");
                        hasSelectedValue = present != 0;
                        if ((!hasSelectedValue && row["value"] != null) || (hasSelectedValue && row["value"] == null))
                            throw new InvalidDataException("Selected scalar value/presence disagree.");
                        if (hasSelectedValue)
                        {
                            selectedValue = DecodeNativeProjectionValue(row["value"],
                                Nullable.GetUnderlyingType(plan.Query.Selector.ValueType) ?? plan.Query.Selector.ValueType);
                            budget.ReserveProjection(new[] { selectedValue });
                        }
                    }
                    else
                    {
                        if (row["value"] is not long value || value < 0)
                            throw new InvalidDataException("Neo4j scalar requires exactly one nonnegative Int64 result.");
                        count = value;
                    }
                    observed = true;
                }
                budget.Check();
                if (!observed) throw new InvalidDataException("Neo4j scalar reduction did not return its empty/nonempty result.");
                if (plan.Query.UsesInt64DoubleAverage)
                    return CosmicNumericScalarResults.FromCheckedInt64AverageParts(plan.Query, numericValue.High, numericValue.Low,
                        numericValue.Count, numericValue.PrefixOverflow ?? throw new InvalidDataException("Missing checked-prefix acknowledgement."));
                if (numeric && floatingWidth != 0)
                    return CosmicFloatingAggregateResults.FromParts(plan.Query, numericValue.FloatingParts, numericValue.Count);
                if (numeric) return decimalInput
                    ? CosmicDecimalScalarResults.FromParts(plan.Query, numericValue.DecimalParts, numericValue.Count)
                    : CosmicNumericScalarResults.FromParts(plan.Query, numericValue.High, numericValue.Low, numericValue.Count);
                return selected ? CosmicSelectedScalarResults.FromValue(plan.Query, selectedValue, hasSelectedValue)
                    : CosmicScalarResults.FromCount(plan.Query, count);
            }
            if(held!=null)return await ReadWithinOwner(held.Transaction, held.StorageEndpoint).ConfigureAwait(false);
            await using var readOwner = await LeaseCqlReadAsync(budget.Token).ConfigureAwait(false);
            using var session = readOwner.Driver.AsyncSession(config => config.WithDefaultAccessMode(AccessMode.Read).WithFetchSize(1));
            using var transaction = await session.BeginTransactionAsync(config => config.WithTimeout(TimeSpan.FromSeconds(30))).ConfigureAwait(false);
            budget.Check();
            var result=await ReadWithinOwner(transaction, readOwner.Endpoint).ConfigureAwait(false);
            await transaction.CommitAsync().ConfigureAwait(false);budget.Check();return result;
        }
        catch (Exception cause) when (cancellationToken.IsCancellationRequested)
        { return ScalarCqlFailure<TResult>("CQL_QUERY_CANCELLED", "Neo4j CQL read was cancelled.", cause); }
        catch (Exception cause) when (readBudget?.IsTimedOut == true)
        { return ScalarCqlFailure<TResult>("CQL_QUERY_TIMEOUT", "Neo4j CQL read exceeded its cumulative deadline.", cause); }
        catch (NeoCqlNotReadyException cause)
        { return ScalarCqlFailure<TResult>("CQL_PROVIDER_NOT_READY", cause.Message, cause); }
        catch (NeoCqlLimitException cause) { return ScalarCqlFailure<TResult>("CQL_QUERY_LIMIT", cause.Message, cause); }
        catch (NeoCqlTimeoutException cause) { return ScalarCqlFailure<TResult>("CQL_QUERY_TIMEOUT", cause.Message, cause); }
        catch (Neo4jException cause) when (cause.Code == "Neo.ClientError.Transaction.TransactionTimedOut"
            || cause.Code == "Neo.TransientError.Transaction.TransactionTimedOut" || cause.Code == "Neo.ClientError.Transaction.TransactionTimedOutClientConfiguration")
        { return ScalarCqlFailure<TResult>(cancellationToken.IsCancellationRequested ? "CQL_QUERY_CANCELLED" : "CQL_QUERY_TIMEOUT", cause.Message, cause); }
        catch (OperationCanceledException cause) { return ScalarCqlFailure<TResult>("CQL_QUERY_CANCELLED", cause.Message, cause); }
        catch (NotSupportedException cause) { return ScalarCqlFailure<TResult>("CQL_CAPABILITY_UNSUPPORTED", cause.Message, cause); }
        catch (InvalidDataException cause) { return ScalarCqlFailure<TResult>("CQL_DATA_INVALID", cause.Message, cause); }
        catch (Exception cause) { return ScalarCqlFailure<TResult>("CQL_PROVIDER_ERROR", cause.Message, cause); }
    }

    private static OASISResult<T> ScalarCqlFailure<T>(string code, string message, Exception cause = null)
        => new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message, Exception = cause };
}
