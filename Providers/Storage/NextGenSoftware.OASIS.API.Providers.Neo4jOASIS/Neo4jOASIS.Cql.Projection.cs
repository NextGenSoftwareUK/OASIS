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

public partial class Neo4jOASIS : ICosmicQueryEntityProjectionStorageProvider,ICosmicQuerySetProjectionStorageProvider
{
    public static CosmicProjectionCapabilities CqlProjectionCapabilities { get; } = new CosmicProjectionCapabilities(
        CqlCapabilities.CanonicalFields.Select(field => new CosmicProjectionFieldCapability(field.Name, field.ValueType)).ToArray(),
        CqlCapabilities.MetadataTypes.Select(type => type.ValueType).ToArray()).WithFunctions(CosmicProjectionFunction.Utf16Length,CosmicProjectionFunction.TextCoalesce,CosmicProjectionFunction.BooleanTextCase,CosmicProjectionFunction.Int32Coalesce,CosmicProjectionFunction.UtcYear,CosmicProjectionFunction.UtcMonth,CosmicProjectionFunction.UtcDay,CosmicProjectionFunction.UtcDayOfYear,CosmicProjectionFunction.UtcHour,CosmicProjectionFunction.UtcMinute,CosmicProjectionFunction.UtcSecond,CosmicProjectionFunction.TextValueCase,CosmicProjectionFunction.Int32Affine,CosmicProjectionFunction.TextToInt32Case,CosmicProjectionFunction.DoubleAffine,CosmicProjectionFunction.Int64Affine,CosmicProjectionFunction.Int32ToTextCase,CosmicProjectionFunction.UserFunction).WithTypeFragments().WithTypedExpressions(CqlCapabilities);
    public CosmicProjectionCapabilities ProjectionCapabilities => CqlProjectionCapabilities;
    public bool SupportsEntityProjection=>true;
    public bool SupportsSetProjection=>true;

    public Task<OASISResult<IReadOnlyList<CosmicProjectionRow>>> ExecuteCosmicSetProjectionAsync<T,TResult>(
        CosmicSetProjectionPlan<T,TResult> plan,int maximumResults=100,
        int maximumPayloadBytes=CosmicProjectionResults.MaximumPayloadLimit,CancellationToken cancellationToken=default) where T:IHolon
        =>plan==null?Task.FromResult(ProjectionCqlFailure("CQL_PLAN_INVALID","An immutable late set projection is required."))
            :ExecuteProjectionReadAsync(plan.Selection,maximumResults,maximumPayloadBytes,cancellationToken,setProjection:plan);


    public Task<OASISResult<IReadOnlyList<CosmicProjectionRow>>> ExecuteCosmicEntityProjectionAsync<T,TResult>(
        CosmicEntityProjectionPlan<T,TResult> plan,int maximumResults=100,
        int maximumPayloadBytes=CosmicProjectionResults.MaximumPayloadLimit,CancellationToken cancellationToken=default) where T:IHolon
        =>plan==null ? Task.FromResult(ProjectionCqlFailure("CQL_PLAN_INVALID","An immutable entity projection plan is required."))
            : ExecuteProjectionReadAsync(plan.Selection,maximumResults,maximumPayloadBytes,cancellationToken,plan);

    public Task<OASISResult<IReadOnlyList<CosmicProjectionRow>>> ExecuteCosmicProjectionAsync<T, TResult>(
        CosmicProjectionPlan<T, TResult> plan, int maximumResults = 100,
        int maximumPayloadBytes = CosmicProjectionResults.MaximumPayloadLimit,
        CancellationToken cancellationToken = default) where T : IHolon
        =>ExecuteProjectionReadAsync(plan,maximumResults,maximumPayloadBytes,cancellationToken);

    private async Task<OASISResult<IReadOnlyList<CosmicProjectionRow>>> ExecuteProjectionReadAsync<T,TResult>(
        CosmicProjectionPlan<T,TResult> plan,int maximumResults,int maximumPayloadBytes,CancellationToken cancellationToken,
        CosmicEntityProjectionPlan<T,TResult> entityProjection=null,
        CosmicSetProjectionPlan<T,TResult> setProjection=null,
        Func<IAsyncTransaction,NeoCqlReadBudget,IReadOnlyList<CosmicProjectionRow>,IReadOnlyList<object>,Task> selectedContinuation=null,NeoHeldTransactionCommands held=null) where T:IHolon
    {
        NeoCqlReadBudget readBudget = null;
        try
        {
            var admission = CosmicProjectionPlanner.Admit(plan, Core.Enums.ProviderType.Neo4jOASIS, CqlCapabilities, CqlProjectionCapabilities);
            if (admission.IsError) return OASISResultHelper.CopyOASISResultOnlyWithNoInnerResult<bool, IReadOnlyList<CosmicProjectionRow>>(admission);
            if (maximumResults < 0 || maximumResults > CosmicProjectionResults.MaximumResultLimit
                || maximumPayloadBytes < 0 || maximumPayloadBytes > CosmicProjectionResults.MaximumPayloadLimit)
                return ProjectionCqlFailure("CQL_QUERY_LIMIT", "Projection output bounds are invalid.");
            if(entityProjection!=null)
            {
                var sourceAdmission=CqlCapabilities.AdmitPlan(entityProjection.Source.Source);
                if(sourceAdmission.IsError)return ProjectionCqlFailure(sourceAdmission.ErrorCode,sourceAdmission.Message,sourceAdmission.Exception);
                var stageAdmission=EntityCompositionCapabilities.Admit(entityProjection.Source.Query);
                if(stageAdmission.IsError)return ProjectionCqlFailure(stageAdmission.ErrorCode,stageAdmission.Message,stageAdmission.Exception);
            }
            if(entityProjection!=null && setProjection!=null)
                return ProjectionCqlFailure("CQL_PLAN_INVALID","Select one native projection source kind.");
            if(setProjection!=null)
            {
                var actual=CosmicSetProjectionPlanner.Plan(setProjection.Query,Core.Enums.ProviderType.Neo4jOASIS,
                    new CosmicProjectionTarget(Core.Enums.ProviderType.Neo4jOASIS,CqlCapabilities,CqlProjectionCapabilities),
                    SetQueryCapabilities,setProjection.Source.Options);
                if(actual.IsError)return ProjectionCqlFailure(actual.ErrorCode,actual.Message,actual.Exception);
                setProjection=actual.Result;
                maximumResults=Math.Min(maximumResults,setProjection.Source.Options.MaximumResultRows);
            }
            var source = plan.Query.Source;
            var compiled = CompileCqlSource(setProjection?.Query.Source.Anchor??source);
            var translator = compiled.Translator;
            var columns = translator.TranslateProjection(plan.Query.Columns);
            var keys = translator.TranslateOrdering(source.Orderings);
            var aliases = keys.Select((_, index) => "cqlSelectSort" + index).ToArray();
            var keyValues = string.Concat(keys.Select((key, index) => "," + key.Expression + " AS " + aliases[index]));
            var returnedKeys = string.Concat(aliases.Select(alias => "," + alias));
            var emptyKeys = string.Concat(aliases.Select(alias => ",null AS " + alias));
            var directions = keys.Select((key, index) => aliases[index] + (key.Descending ? " DESC" : " ASC")).ToArray();
            var pageOrder = string.Join(",", directions.Concat(new[] { "p.f_Id ASC" }));
            var finalOrder = string.Join(",", new[] { "valid ASC" }.Concat(directions).Concat(new[] { "id ASC" }));
            var nativeColumns = string.Concat(columns.Select((column, index) => "," + column.State + " AS cqlSelectState" + index
                + "," + column.Value + " AS cqlSelectValue" + index));
            var cells = "[" + string.Join(",", columns.Select((_, index) => "{s:cqlSelectState" + index + ",v:cqlSelectValue" + index + "}")) + "]";
            // Character count is a lower bound on UTF-8 bytes. Reject impossible
            // rows before transferring values; the budget owner checks exact bytes.
            var lowerBytes = ProjectionLowerBytes(plan.Query.Columns,columns.Select((_,i)=>"cqlSelectValue"+i).ToArray());
            var fetch = source.Limit.HasValue ? Math.Min(source.Limit.Value, maximumResults + 1) : maximumResults + 1;
            translator.Parameters.Add("projectionLimit", fetch); translator.Parameters.Add("projectionOffset", source.Offset);
            translator.Parameters.Add("projectionBytes", maximumPayloadBytes);
            cancellationToken.ThrowIfCancellationRequested();
            if (!CqlCapabilities.SupportsConcreteTypePartitions && entityProjection==null && setProjection==null && fetch == 0 && !translator.HasRelationship && !compiled.RequiresSourceValidation) return new OASISResult<IReadOnlyList<CosmicProjectionRow>>(Array.Empty<CosmicProjectionRow>()) { IsLoaded = true };
            if (!IsQuerySourceActivated || _driver == null) return ProjectionCqlFailure("CQL_PROVIDER_INACTIVE", "Neo4j provider is not activated.");

            // Invalid ownership/traversal branches remain outside the page and
            // selected columns. No entity snapshot is returned or hydrated.
            var traversalError = translator.TraversalClauses.Count == 0 ? "" : " UNION ALL " + compiled.EligibleSource
                + "WHERE " + compiled.Cycle + " OR " + compiled.TraversalLimit
                + " RETURN h.Id AS id,false AS valid," + compiled.Cycle + " AS traversalCycle,"
                + compiled.TraversalLimit + " AS traversalLimit,false AS payloadLimit,[] AS cells" + emptyKeys + " LIMIT 1";
            var query = "CALL { " + compiled.Source
                + "WHERE NOT valid RETURN h.Id AS id,false AS valid,false AS traversalCycle,false AS traversalLimit,false AS payloadLimit,[] AS cells"
                + emptyKeys + " LIMIT 1" + traversalError + " UNION ALL " + compiled.EligibleSource
                + "WHERE (" + compiled.DescendantPredicate + ") AND NOT(" + compiled.Cycle + " OR " + compiled.TraversalLimit + ") "
                + "WITH h,p" + keyValues + " ORDER BY " + pageOrder + " SKIP $projectionOffset LIMIT $projectionLimit "
                + "WITH h,p" + returnedKeys + nativeColumns + " WITH h,p" + returnedKeys + "," + cells + " AS cqlSelectCells,"
                + lowerBytes + " AS cqlSelectBytes "
                + "RETURN p.f_Id AS id,true AS valid,false AS traversalCycle,false AS traversalLimit,"
                + "cqlSelectBytes > $projectionBytes AS payloadLimit,"
                + "CASE WHEN cqlSelectBytes > $projectionBytes THEN [] ELSE cqlSelectCells END AS cells" + returnedKeys
                + " } RETURN id,valid,traversalCycle,traversalLimit,payloadLimit,cells" + returnedKeys + " ORDER BY " + finalOrder;
            if(entityProjection!=null)
                query=CompileCqlEntityComposition(compiled,entityProjection.Source,maximumResults,
                    projection:plan.Query.Columns,maximumProjectionBytes:maximumPayloadBytes);
            if(setProjection!=null)
                query=CompileCqlSet(compiled,setProjection.Source,maximumResults,
                    projection:plan.Query.Columns,maximumProjectionBytes:maximumPayloadBytes);
            using var budget = readBudget = new NeoCqlReadBudget(maximumPayloadBytes, cancellationToken);
            budget.Check();
            async Task<OASISResult<IReadOnlyList<CosmicProjectionRow>>> ReadWithinOwner(IAsyncTransaction readTransaction, Uri endpoint)
            {
                budget.Check();
                var boundQuery = query;
                var boundParameters = translator.Parameters;
                if (CqlCapabilities.SupportsConcreteTypePartitions)
                {
                    var concrete = await CaptureConcreteReadOwnerAsync(readTransaction, endpoint,
                        ConcreteRequirements(source, setProjection?.Source), budget.Check, budget.Token).ConfigureAwait(false);
                    boundQuery = concrete.Bind(boundQuery, boundParameters);
                }
                var cursor = await readTransaction.RunAsync(boundQuery, boundParameters).ConfigureAwait(false);
                var rows = new List<CosmicProjectionRow>();
                var nativeRows=selectedContinuation==null?null:new List<object>();
                var entityOptions=entityProjection?.Source.Options??(setProjection==null?null:
                    new CosmicEntityCompositionOptions(Math.Max(setProjection.Source.Options.MaximumLeftInputRows,
                        setProjection.Source.Options.MaximumRightInputRows),setProjection.Source.Options.MaximumInputPayloadBytes));
                var inputProof=entityOptions==null?null:new NeoCqlEntityInputProof(entityOptions,
                    setProjection==null?null:checked((int)setProjection.Source.MaximumLeafRows));
                while (true)
                {
                    budget.Check();
                    if (!await cursor.FetchAsync().ConfigureAwait(false)) break;
                    budget.Check();
                    var record = cursor.Current;
                    if (record["traversalCycle"].As<bool>()) throw new InvalidDataException("Projection traversal encountered a cycle.");
                    if (record["traversalLimit"].As<bool>()) throw new NeoCqlLimitException("Projection traversal exceeds its visited-node budget.");
                    if (!record["valid"].As<bool>()) throw new InvalidDataException("Projection ownership or membership is invalid.");
                    if(inputProof!=null && record["entityInput"].As<bool>()){inputProof.Observe(record);continue;}
                    if (record["payloadLimit"].As<bool>()) throw new NeoCqlLimitException("Projection row exceeds its native payload bound.");
                    if (rows.Count >= maximumResults) throw new NeoCqlLimitException("Projection exceeds its result-count budget.");
                    if (record["cells"] is not IReadOnlyList<object> native) throw new InvalidDataException("Projection cell buffer is invalid.");
                    var row = ReadNativeProjectionRow(native, plan.Query.Columns);
                    budget.ReserveProjection(row.Values);
                    rows.Add(row);
                    nativeRows?.Add(new Dictionary<string,object>{{"values",native}});
                }
                budget.Check();
                if(selectedContinuation!=null)
                {
                    if(setProjection==null)throw new InvalidDataException("Selected set continuation requires its admitted native set read owner.");
                    await selectedContinuation(readTransaction,budget,rows.AsReadOnly(),nativeRows.AsReadOnly()).ConfigureAwait(false);
                    budget.Check();
                }
                return new OASISResult<IReadOnlyList<CosmicProjectionRow>>(rows.AsReadOnly()) { IsLoaded = true };
            }
            if(held!=null)
            {
                if(!ReferenceEquals(_driver,held.Driver))return ProjectionCqlFailure("COSMIC_TRANSACTION_SOURCE_CHANGED","The captured Neo4j driver changed.");
                return await ReadWithinOwner(held.Transaction, held.StorageEndpoint).ConfigureAwait(false);
            }
            await using var readOwner = await LeaseCqlReadAsync(budget.Token).ConfigureAwait(false);
            using var session = readOwner.Driver.AsyncSession(config => config.WithDefaultAccessMode(AccessMode.Read).WithFetchSize(1));
            using var transaction = await session.BeginTransactionAsync(config => config.WithTimeout(TimeSpan.FromSeconds(30))).ConfigureAwait(false);
            budget.Check();
            var result=await ReadWithinOwner(transaction, readOwner.Endpoint).ConfigureAwait(false);
            await transaction.CommitAsync().ConfigureAwait(false);budget.Check();return result;
        }
        catch (Exception cause) when (cancellationToken.IsCancellationRequested)
        { return ProjectionCqlFailure("CQL_QUERY_CANCELLED", "Neo4j CQL read was cancelled.", cause); }
        catch (Exception cause) when (readBudget?.IsTimedOut == true)
        { return ProjectionCqlFailure("CQL_QUERY_TIMEOUT", "Neo4j CQL read exceeded its cumulative deadline.", cause); }
        catch (NeoCqlNotReadyException cause)
        { return ProjectionCqlFailure("CQL_PROVIDER_NOT_READY", cause.Message, cause); }
        catch (NeoCqlLimitException cause) { return ProjectionCqlFailure("CQL_QUERY_LIMIT", cause.Message, cause); }
        catch (NeoCqlTimeoutException cause) { return ProjectionCqlFailure("CQL_QUERY_TIMEOUT", cause.Message, cause); }
        catch (Neo4jException cause) when (cause.Code == "Neo.ClientError.Transaction.TransactionTimedOut"
            || cause.Code == "Neo.TransientError.Transaction.TransactionTimedOut" || cause.Code == "Neo.ClientError.Transaction.TransactionTimedOutClientConfiguration")
        { return ProjectionCqlFailure(cancellationToken.IsCancellationRequested ? "CQL_QUERY_CANCELLED" : "CQL_QUERY_TIMEOUT", cause.Message, cause); }
        catch (OperationCanceledException cause) { return ProjectionCqlFailure("CQL_QUERY_CANCELLED", cause.Message, cause); }
        catch (NotSupportedException cause) { return ProjectionCqlFailure("CQL_CAPABILITY_UNSUPPORTED", cause.Message, cause); }
        catch (OverflowException cause) { return ProjectionCqlFailure("CQL_DATA_INVALID", "Projection scalar exceeds its declared CLR domain.", cause); }
        catch (InvalidDataException cause) { return ProjectionCqlFailure("CQL_DATA_INVALID", cause.Message, cause); }
        catch (Exception cause) { return ProjectionCqlFailure("CQL_PROVIDER_ERROR", cause.Message, cause); }
    }

    private static string ProjectionLowerBytes(IReadOnlyList<CosmicProjectionColumn> columns,IReadOnlyList<string> values)
        =>(16+columns.Count*16).ToString(CultureInfo.InvariantCulture)
            +string.Concat(columns.Select((column,i)=>column.ValueType==typeof(string)
                ? "+CASE WHEN "+values[i]+" IS NULL THEN 16 ELSE size("+values[i]+") END" : "+16"));

    internal static CosmicProjectionRow ReadNativeProjectionRow(IReadOnlyList<object> native, IReadOnlyList<CosmicProjectionColumn> columns)
    {
        if (native.Count != columns.Count) throw new InvalidDataException("Native projection width differs from its admitted shape.");
        var values = new object[columns.Count];
        for (var index = 0; index < values.Length; index++)
        {
            if (native[index] is not IDictionary<string, object> cell || cell.Count != 2
                || !cell.TryGetValue("s", out var rawState) || rawState is not long state || state is < 0 or > 2
                || !cell.TryGetValue("v", out var value))
                throw new InvalidDataException("Selected projection cell has an invalid native domain.");
            var declared = columns[index].ValueType;
            if (state < 2)
            {
                if (value != null || declared.IsValueType && Nullable.GetUnderlyingType(declared) == null)
                    throw new InvalidDataException("Selected required value is null or missing.");
                values[index] = null;
            }
            else values[index] = DecodeNativeProjectionValue(value, Nullable.GetUnderlyingType(declared) ?? declared);
        }
        return new CosmicProjectionRow(values);
    }

    private static object DecodeNativeProjectionValue(object value, Type type)
    {
        if (type == typeof(string) && value is string text) return text;
        if (type == typeof(bool) && value is bool boolean) return boolean;
        if (type == typeof(Guid) && value is string guid && Guid.TryParseExact(guid, "D", out var id)) return id;
        if (type == typeof(DateTime) && value is string date && DateTime.TryParseExact(date, NeoCqlDate.Format,
            CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var utc)) return utc;
        if (type == typeof(ulong) && value is string unsigned
            && ulong.TryParse(unsigned, NumberStyles.None, CultureInfo.InvariantCulture, out var unsignedValue)) return unsignedValue;
        if (type == typeof(float) && value is double widened)
        {
            var single = (float)widened;
            if (!float.IsNaN(single) && !float.IsInfinity(single) && (double)single == widened)
                return single == 0f ? 0f : single;
            throw new InvalidDataException("Native Single packet is not an exact widened binary32 value.");
        }
        if (type == typeof(double) && value is double number && !double.IsNaN(number) && !double.IsInfinity(number))
            return number == 0d ? 0d : number;
        if (type == typeof(decimal) && value is string decimalKey)
        {
            var decoded = CosmicNumericScalarResults.DecimalFromOrderKey(decimalKey);
            if (decoded.IsError) throw new InvalidDataException(decoded.Message);
            return decoded.Result;
        }
        if (value is long integer)
        {
            if (type.IsEnum)
            {
                var member = Convert.ChangeType(integer, Enum.GetUnderlyingType(type), CultureInfo.InvariantCulture);
                if (Enum.IsDefined(type, member)) return Enum.ToObject(type, member);
            }
            else if (type == typeof(byte) || type == typeof(sbyte) || type == typeof(short) || type == typeof(ushort)
                || type == typeof(uint) || type == typeof(int) || type == typeof(long))
                return Convert.ChangeType(integer, type, CultureInfo.InvariantCulture);
        }
        throw new InvalidDataException("Native selected value does not match its exact CLR domain.");
    }

    private static OASISResult<IReadOnlyList<CosmicProjectionRow>> ProjectionCqlFailure(string code, string message, Exception cause = null)
        => new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message, Exception = cause };
}
