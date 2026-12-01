using System;
using System.Linq;
using System.Linq.Expressions;
using System.Text.Json;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Models.Data;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Cql;

public static partial class CqlV1Compiler
{
    public static CosmicProjectionQuery<Holon, CosmicProjectionRecord> CompileProjection(
        CqlProjectionV1Request request, Guid actor, ProviderType? provider)
        =>CompileProjection(request,actor,provider,null);

    public static CosmicProjectionQuery<Holon, CosmicProjectionRecord> CompileProjection(
        CqlProjectionV1Request request, Guid actor, ProviderType? provider,CosmicQueryReadAccess access)
    {
        if (request?.VirtualMappingId.HasValue == true || request?.Grouping != null || request?.ResultOperation != CqlProjectionV1ResultOperation.Rows)
            throw new ArgumentException("A virtual mapping requires the direct mixed projection route.");
        return CompileProjection(request, actor, provider, access, null);
    }

    internal static CosmicProjectionQuery<Holon, CosmicProjectionRecord> CompileProjection(
        CqlProjectionV1Request request, Guid actor, ProviderType? provider, CosmicQueryReadAccess access, int? branchLimit, Guid? excludedVirtualMappingId = null)
    {
        if (request == null || request.Take is < 0 or > 100 || request.Columns == null
            || request.Columns.Length is < 1 or > CosmicProjectionQuery<Holon, CosmicProjectionRecord>.MaximumColumns)
            throw new ArgumentException("Projection requires one to32 columns and Take0–100.");
        if (excludedVirtualMappingId.HasValue && (!branchLimit.HasValue ||
                request.VirtualMappingId != excludedVirtualMappingId))
            throw new ArgumentException("Cache authority must bind the same mixed mapping.");
        var order = branchLimit.HasValue ? null : request.SelectedOrder;
        if (order != null && (order.Length is < 1 or > CosmicQuery<Holon>.MaximumOrderings
            || request.OrderBy != "None" || request.Descending || request.Skip is < 0 or > 1000))
            throw new ArgumentException("SelectedOrder requires one to eight aliases, OrderBy None and Skip 0–1000.");

        var source = CompileSource(actor, provider, request.Filters, request.AnyOf, request.AnyChildren,
            request.AnyDescendants, request.Graph, branchLimit.HasValue ? "Id" : order == null ? request.OrderBy : "Id",
            branchLimit == null && request.Descending,
            order == null && branchLimit == null ? request.Skip : 0, order == null ? branchLimit ?? request.Take : null, access,
            includeCloudReadProfile: true, excludedVirtualMappingId: excludedVirtualMappingId, where: request.Where);
        if (request.Columns.Any(column => column?.Expression != null)
            && (branchLimit.HasValue || request.VirtualMappingId.HasValue || request.ResultOperation != CqlProjectionV1ResultOperation.Rows))
            throw new ArgumentException("Computed expression trees require ordinary stored row projections.");
        var columns = request.Columns.Select(column => column?.Expression is JsonElement expression
            ? CompileRowExpression(column, expression) : ProjectionColumn(column)).ToArray();
        if (order != null && order.Any(term => request.Columns.Any(column =>
            column.Alias == term?.Alias && (column.Function.HasValue || column.Expression.HasValue))))
        {
            if (branchLimit.HasValue)
                throw new ArgumentException("Computed ordering requires the stored composition route.");
            var captured = source.SelectColumns(columns);
            if (captured.IsError) throw new ArgumentException(captured.Message);
            var composed = captured.Result;
            var seenComputed = new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal);
            for (var index = 0; index < order.Length; index++)
            {
                var term = order[index];
                if (term?.Alias == null || !seenComputed.Add(term.Alias))
                    throw new ArgumentException("Selected ordering aliases must be non-null and unique.");
                var column = composed.Columns.SingleOrDefault(item => item.Alias == term.Alias)
                    ?? throw new ArgumentException("Selected ordering must name an exact selected alias.");
                composed = BindSelectedOrdering(column.ValueType, column.Alias, term.Descending, index > 0,
                    new CompositionOrderingConsumer(composed));
            }
            // Preserve complete source participation; apply paging only after the computed sort.
            // The composition executor rejects an input-budget overflow, rather than sorting a prefix.
            return RequiredComposition(composed.Skip(request.Skip).Take(request.Take));
        }
        if (order != null)
        {
            // Bind selected aliases to source fields before any paging or projection is applied.
            var seen = new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal);
            for (var i = 0; i < order.Length; i++)
            {
                var term = order[i];
                if (term?.Alias == null || !seen.Add(term.Alias))
                    throw new ArgumentException("Selected ordering aliases must be non-null and unique.");
                var column = request.Columns.FirstOrDefault(item => item.Alias == term.Alias)
                    ?? throw new ArgumentException("Selected ordering must name an exact selected alias.");
                source = CompileSelection(column, new SourceOrderingConsumer(source, term.Descending, i > 0));
            }
            var page = source.Skip(request.Skip).Take(request.Take);
            if (page.IsError) throw new ArgumentException(page.Message);
            source = page.Result;
        }
        var selected = source.SelectColumns(columns);
        if (selected.IsError) throw new ArgumentException(selected.Message);
        return selected.Result;
    }

    internal static CosmicProjectionQuery<Holon,CosmicProjectionRecord> CompileIndexedProjection(
        CosmicQuery<Holon> source,CqlProjectionV1Column[] columns)
    {
        if(columns==null||columns.Length is <1 or >32)throw new ArgumentException("Select one to32 indexed columns.");
        var selected=source.SelectColumns(columns.Select(ProjectionColumn).ToArray());
        if(selected.IsError)throw new ArgumentException(selected.Message);
        return selected.Result;
    }

    internal interface ISelectionConsumer<TResult>
    {
        TResult Bind<TValue>(string alias, Expression<Func<Holon, TValue>> selector);
    }

    private sealed class SourceOrderingConsumer(CosmicQuery<Holon> source, bool descending, bool append)
        : ISelectionConsumer<CosmicQuery<Holon>>
    {
        public CosmicQuery<Holon> Bind<TValue>(string alias, Expression<Func<Holon, TValue>> selector)
        {
            var ordered = append
                ? (descending ? source.ThenByDescending(selector) : source.ThenBy(selector))
                : (descending ? source.OrderByDescending(selector) : source.OrderBy(selector));
            if (ordered.IsError) throw new ArgumentException(ordered.Message);
            return ordered.Result;
        }
    }

    private sealed class LengthSelectionConsumer<TResult>(ISelectionConsumer<TResult> consumer, bool nullable)
        : ISelectionConsumer<TResult>
    {
        public TResult Bind<TValue>(string alias, Expression<Func<Holon, TValue>> selector)
        {
            if (typeof(TValue) != typeof(string))
                throw new ArgumentException("Selected LENGTH requires an exact string input.");
            Expression length = Expression.Property(selector.Body, nameof(string.Length));
            if (nullable)
                return consumer.Bind(alias, Expression.Lambda<Func<Holon, int?>>(
                    Expression.Convert(length, typeof(int?)), selector.Parameters));
            return consumer.Bind(alias, Expression.Lambda<Func<Holon, int>>(length, selector.Parameters));
        }
    }

    private sealed class UtcDatePartSelectionConsumer<TResult>(
        ISelectionConsumer<TResult> consumer,string property,bool nullable):ISelectionConsumer<TResult>
    {
        public TResult Bind<TValue>(string alias,Expression<Func<Holon,TValue>> selector)
        {
            if(typeof(TValue)!=typeof(DateTime))
                throw new ArgumentException("UTC date parts require an exact DateTime input.");
            var value=Expression.Property(selector.Body,property);
            return nullable
                ? consumer.Bind(alias,Expression.Lambda<Func<Holon,int?>>(
                    Expression.Convert(value,typeof(int?)),selector.Parameters))
                : consumer.Bind(alias,Expression.Lambda<Func<Holon,int>>(value,selector.Parameters));
        }
    }

    private sealed class BooleanTextCaseSelectionConsumer<TResult>(ISelectionConsumer<TResult> consumer,string whenTrue,string whenFalse)
        :ISelectionConsumer<TResult>
    {
        public TResult Bind<TValue>(string alias,Expression<Func<Holon,TValue>> selector)
        {
            if(typeof(TValue)!=typeof(bool))
                throw new ArgumentException("Conditional text requires an exact Boolean input.");
            return consumer.Bind(alias,Expression.Lambda<Func<Holon,string>>(
                Expression.Condition(selector.Body,Expression.Constant(whenTrue,typeof(string)),
                    Expression.Constant(whenFalse,typeof(string))),selector.Parameters));
        }
    }

    private sealed class Int32CoalesceSelectionConsumer<TResult>(ISelectionConsumer<TResult> consumer,int replacement)
        :ISelectionConsumer<TResult>
    {
        public TResult Bind<TValue>(string alias,Expression<Func<Holon,TValue>> selector)
        {
            if(typeof(TValue)!=typeof(int?))
                throw new ArgumentException("Int32 coalescing requires an exact nullable Int32 input.");
            return consumer.Bind(alias,Expression.Lambda<Func<Holon,int>>(
                Expression.Coalesce(selector.Body,Expression.Constant(replacement,typeof(int))),selector.Parameters));
        }
    }

    private sealed class TextCoalesceSelectionConsumer<TResult>(ISelectionConsumer<TResult> consumer,string replacement)
        :ISelectionConsumer<TResult>
    {
        public TResult Bind<TValue>(string alias,Expression<Func<Holon,TValue>> selector)
        {
            if(typeof(TValue)!=typeof(string))
                throw new ArgumentException("Text coalescing requires an exact String input.");
            return consumer.Bind(alias,Expression.Lambda<Func<Holon,string>>(
                Expression.Coalesce(selector.Body,Expression.Constant(replacement,typeof(string))),selector.Parameters));
        }
    }

    private sealed class ProjectionSelectionConsumer : ISelectionConsumer<CosmicProjectionSelection<Holon>>
    {
        public CosmicProjectionSelection<Holon> Bind<TValue>(string alias, Expression<Func<Holon, TValue>> selector)
            => Required(CosmicProjectionSelection<Holon>.Create(alias, selector));
    }

    private static CosmicProjectionSelection<Holon> ProjectionColumn(CqlProjectionV1Column column)
        => CompileSelection(column, new ProjectionSelectionConsumer());

    // HTTP selection shapes bind one bounded typed expression. No delegate is compiled
    // or invoked; the Core selector compiler remains the path authority.
    internal static TResult CompileSelection<TResult>(CqlProjectionV1Column column, ISelectionConsumer<TResult> consumer)
    {
        if (column == null) throw new ArgumentException("A column is required.");
        ValidateSelectionAlias(column.Alias);
        if (column.Expression.HasValue)
            throw new ArgumentException("Computed expression trees require ordinary stored row projections.");
        var alias = column.Alias;
        if(column.Function!=CqlV1Function.Int32Coalesce && column.Int32Replacement.HasValue)
            throw new ArgumentException("Only Int32 coalescing accepts an integer replacement.");
        if(column.Function!=CqlV1Function.BooleanTextCase && (column.WhenTrue!=null || column.WhenFalse!=null))
            throw new ArgumentException("Only conditional text accepts branch literals.");
        var dateProperty=column.Function switch {
            CqlV1Function.UtcYear=>nameof(DateTime.Year),CqlV1Function.UtcMonth=>nameof(DateTime.Month),
            CqlV1Function.UtcDay=>nameof(DateTime.Day),CqlV1Function.UtcDayOfYear=>nameof(DateTime.DayOfYear),
            CqlV1Function.UtcHour=>nameof(DateTime.Hour),CqlV1Function.UtcMinute=>nameof(DateTime.Minute),
            CqlV1Function.UtcSecond=>nameof(DateTime.Second),_=>null };
        if(dateProperty!=null)
        {
            if(column.MetadataPath==null || column.Field!=null || column.ValueType!="DateTime" || column.NullReplacement!=null)
                throw new ArgumentException("UTC date parts require exact DateTime metadata without replacement literals.");
            var input=new CqlProjectionV1Column{
                Alias=column.Alias,MetadataPath=column.MetadataPath,ValueType="DateTime",Nullable=false};
            return CompileSelection(input,new UtcDatePartSelectionConsumer<TResult>(consumer,dateProperty,column.Nullable==true));
        }
        if(column.Function==CqlV1Function.BooleanTextCase)
        {
            if(column.WhenTrue==null || column.WhenFalse==null || column.WhenTrue.Length>512 || column.WhenFalse.Length>512
                || column.Nullable==true || column.NullReplacement!=null)
                throw new ArgumentException("Conditional text requires an exact nonnullable Boolean field and two bounded literal strings.");
            var input=new CqlProjectionV1Column {
                Alias=column.Alias,Field=column.Field,MetadataPath=column.MetadataPath,ValueType=column.ValueType,Nullable=column.Nullable
            };
            return CompileSelection(input,new BooleanTextCaseSelectionConsumer<TResult>(consumer,column.WhenTrue,column.WhenFalse));
        }
        if(column.Function!=CqlV1Function.TextCoalesce && column.NullReplacement!=null)
            throw new ArgumentException("Only text coalescing accepts a replacement.");
        if(column.Function==CqlV1Function.TextCoalesce)
        {
            if(column.NullReplacement==null || column.NullReplacement.Length>512)
                throw new ArgumentException("Text coalescing needs a literal replacement of at most512 characters.");
            var input=new CqlProjectionV1Column {
                Alias=column.Alias,Field=column.Field,MetadataPath=column.MetadataPath,
                ValueType=column.ValueType,Nullable=column.MetadataPath==null?null:true
            };
            return CompileSelection(input,new TextCoalesceSelectionConsumer<TResult>(consumer,column.NullReplacement));
        }
        if(column.Function==CqlV1Function.Int32Coalesce)
        {
            if(!column.Int32Replacement.HasValue || column.MetadataPath==null || column.Nullable!=true)
                throw new ArgumentException("Int32 coalescing requires a typed nullable metadata path and captured replacement.");
            var input=new CqlProjectionV1Column {
                Alias=column.Alias,MetadataPath=column.MetadataPath,Field=column.Field,
                ValueType=column.ValueType,Nullable=column.Nullable
            };
            return CompileSelection(input,new Int32CoalesceSelectionConsumer<TResult>(consumer,column.Int32Replacement.Value));
        }
        if (column.Function.HasValue)
        {
            if (column.Function != CqlV1Function.Utf16Length)
                throw new ArgumentException("Unsupported selected function.");
            var input = new CqlProjectionV1Column
            {
                Alias = column.Alias, Field = column.Field, MetadataPath = column.MetadataPath,
                ValueType = column.ValueType, Nullable = column.MetadataPath == null ? null : true
            };
            return CompileSelection(input, new LengthSelectionConsumer<TResult>(consumer, column.Nullable == true));
        }

        if (column.MetadataPath == null)
        {
            if (column.ValueType != null || column.Nullable.HasValue)
                throw new ArgumentException("Canonical column types are inferred and cannot be overridden.");
            return column.Field switch
            {
                "Id" => consumer.Bind(alias, (Expression<Func<Holon, Guid>>)(h => h.Id)),
                "Name" => consumer.Bind(alias, (Expression<Func<Holon, string>>)(h => h.Name)),
                "Description" => consumer.Bind(alias, (Expression<Func<Holon, string>>)(h => h.Description)),
                "Version" => consumer.Bind(alias, (Expression<Func<Holon, int>>)(h => h.Version)),
                "HolonType" => consumer.Bind(alias, (Expression<Func<Holon, HolonType>>)(h => h.HolonType)),
                "IsActive" => consumer.Bind(alias, (Expression<Func<Holon, bool>>)(h => h.IsActive)),
                "IsPublic" => consumer.Bind(alias, (Expression<Func<Holon, bool>>)(h => h.IsPublic)),
                "IsDeleted" => consumer.Bind(alias, (Expression<Func<Holon, bool>>)(h => h.IsDeleted)),
                "ParentHolonId" => consumer.Bind(alias, (Expression<Func<Holon, Guid>>)(h => h.ParentHolonId)),
                "VersionId" => consumer.Bind(alias, (Expression<Func<Holon, Guid>>)(h => h.VersionId)),
                "PreviousVersionId" => consumer.Bind(alias, (Expression<Func<Holon, Guid>>)(h => h.PreviousVersionId)),
                "CreatedByAvatarId" => consumer.Bind(alias, (Expression<Func<Holon, Guid>>)(h => h.CreatedByAvatarId)),
                "ModifiedByAvatarId" => consumer.Bind(alias, (Expression<Func<Holon, Guid>>)(h => h.ModifiedByAvatarId)),
                _ => throw new ArgumentException("Unsupported canonical projection field.")
            };
        }
        if (column.Field != null || column.MetadataPath.Length is < 1 or > 4
            || column.MetadataPath.Any(segment => string.IsNullOrEmpty(segment) || segment.Length > 64 || segment.Any(char.IsControl)))
            throw new ArgumentException("Select exactly one field or a metadata path of one to4 bounded segments.");
        var path = (string[])column.MetadataPath.Clone();
        if (column.ValueType == "String")
        {
            if (column.Nullable == false) throw new ArgumentException("String projection retains the nullable string contract.");
            return MetadataSelection<string, TResult>(alias, path, consumer);
        }
        var nullable = column.Nullable == true;
        return column.ValueType switch
        {
            "Boolean" => MetadataSelection<bool, TResult>(alias, path, nullable, consumer),
            "Int32" => MetadataSelection<int, TResult>(alias, path, nullable, consumer),
            "Int64" => MetadataSelection<long, TResult>(alias, path, nullable, consumer),
            "UInt64" => MetadataSelection<ulong, TResult>(alias, path, nullable, consumer),
            "Single" => MetadataSelection<float, TResult>(alias, path, nullable, consumer),
            "Double" => MetadataSelection<double, TResult>(alias, path, nullable, consumer),
            "Decimal" => MetadataSelection<decimal, TResult>(alias, path, nullable, consumer),
            "Byte" => MetadataSelection<byte, TResult>(alias, path, nullable, consumer),
            "SByte" => MetadataSelection<sbyte, TResult>(alias, path, nullable, consumer),
            "Int16" => MetadataSelection<short, TResult>(alias, path, nullable, consumer),
            "UInt16" => MetadataSelection<ushort, TResult>(alias, path, nullable, consumer),
            "UInt32" => MetadataSelection<uint, TResult>(alias, path, nullable, consumer),
            "Guid" => MetadataSelection<Guid, TResult>(alias, path, nullable, consumer),
            "DateTime" => MetadataSelection<DateTime, TResult>(alias, path, nullable, consumer),
            "HolonType" => MetadataSelection<HolonType, TResult>(alias, path, nullable, consumer),
            "ProviderType" => MetadataSelection<ProviderType, TResult>(alias, path, nullable, consumer),
            _ => throw new ArgumentException("Unsupported exact metadata projection type.")
        };
    }

    private static readonly JsonSerializerOptions RowExpressionJson = new(JsonSerializerDefaults.Web);

    private static CosmicProjectionSelection<Holon> CompileRowExpression(CqlProjectionV1Column column, JsonElement expression)
    {
        ValidateSelectionAlias(column.Alias);
        if (column.Field != null || column.MetadataPath != null || column.ValueType != null || column.Nullable.HasValue
            || column.Function.HasValue || column.NullReplacement != null || column.Int32Replacement.HasValue
            || column.WhenTrue != null || column.WhenFalse != null)
            throw new ArgumentException("A computed column accepts only its alias and expression.");

        var row = Expression.Parameter(typeof(Holon), "h");
        var nodes = 0;

        Expression Visit(JsonElement node, int depth)
        {
            if (depth > 8 || ++nodes > 63 || node.ValueKind != JsonValueKind.Object)
                throw new ArgumentException("A computed expression requires a bounded object tree of at most 63 nodes and eight levels.");
            var fields = node.EnumerateObject().ToDictionary(item => item.Name, item => item.Value, StringComparer.Ordinal);
            JsonElement Require(string name) => fields.TryGetValue(name, out var found)
                ? found : throw new ArgumentException("A computed expression is missing " + name + ".");
            string Text(string name) => Require(name).ValueKind == JsonValueKind.String
                ? Require(name).GetString() : throw new ArgumentException("A computed expression requires text for " + name + ".");
            void Only(params string[] names)
            {
                if (fields.Keys.Any(name => name != "kind" && !names.Contains(name, StringComparer.Ordinal)))
                    throw new ArgumentException("Unexpected computed expression property.");
            }

            switch (Text("kind"))
            {
                case "Path":
                    Only("field", "metadataPath", "valueType", "nullable");
                    T Optional<T>(string name) => fields.TryGetValue(name, out var member)
                        ? member.Deserialize<T>(RowExpressionJson) : default;
                    var expressionPath = new CqlProjectionV1Column
                    {
                        Alias = column.Alias, Field = Optional<string>("field"),
                        MetadataPath = Optional<string[]>("metadataPath"), ValueType = Optional<string>("valueType"),
                        Nullable = Optional<bool?>("nullable")
                    };
                    return CompileSelection(expressionPath, new ExpressionBodyConsumer(row));
                case "Literal":
                    Only("valueType", "value");
                    var type = Text("valueType") switch
                    {
                        "String" => typeof(string), "Boolean" => typeof(bool), "Int32" => typeof(int),
                        "Int64" => typeof(long), "UInt64" => typeof(ulong), "Single" => typeof(float),
                        "Double" => typeof(double), "Decimal" => typeof(decimal), "Guid" => typeof(Guid),
                        "DateTime" => typeof(DateTime),
                        _ => throw new ArgumentException("Unsupported computed literal domain.")
                    };
                    var value = Require("value");
                    if (value.ValueKind == JsonValueKind.Null)
                        return Expression.Constant(null, type.IsValueType ? typeof(Nullable<>).MakeGenericType(type) : type);
                    return Literal(value, type);
                case "Case":
                    Only("condition", "whenTrue", "whenFalse");
                    var condition = Require("condition").Deserialize<CqlWhereV1Predicate>(RowExpressionJson);
                    var filters = 0;
                    var relationships = 0;
                    ValidateWhere(condition, ref filters, ref relationships);
                    if (relationships != 0)
                        throw new ArgumentException("Computed CASE conditions require scalar predicates.");
                    var yes = Visit(Require("whenTrue"), depth + 1);
                    var no = Visit(Require("whenFalse"), depth + 1);
                    if (Nullable.GetUnderlyingType(yes.Type) == no.Type) no = Expression.Convert(no, yes.Type);
                    if (Nullable.GetUnderlyingType(no.Type) == yes.Type) yes = Expression.Convert(yes, no.Type);
                    if (yes.Type != no.Type)
                        throw new ArgumentException("Computed CASE branches need matching scalar domains.");
                    return Expression.Condition(WhereExpression(condition, row, projectionCondition: true), yes, no);
                case "Coalesce":
                    Only("left", "right");
                    var left = Visit(Require("left"), depth + 1);
                    var right = Visit(Require("right"), depth + 1);
                    var underlying = Nullable.GetUnderlyingType(left.Type);
                    if ((left.Type.IsValueType && underlying == null)
                        || (left.Type != right.Type && underlying != right.Type))
                        throw new ArgumentException("Computed COALESCE requires compatible nullable or reference scalar domains.");
                    return Expression.Coalesce(left, right);
                default:
                    throw new ArgumentException("Unsupported computed expression kind.");
            }
        }

        if (expression.ValueKind != JsonValueKind.Object || !expression.TryGetProperty("kind", out var rootKind)
            || rootKind.ValueKind != JsonValueKind.String || rootKind.GetString() is not ("Case" or "Coalesce"))
            throw new ArgumentException("A computed column starts with CASE or COALESCE.");

        try
        {
            return Required(CosmicProjectionSelection<Holon>.Create(column.Alias, Expression.Lambda(Visit(expression, 1), row)));
        }
        catch (JsonException error)
        {
            throw new ArgumentException("Invalid typed computed expression.", error);
        }
    }

    private sealed class ExpressionBodyConsumer(ParameterExpression row) : ISelectionConsumer<Expression>
    {
        public Expression Bind<TValue>(string alias, Expression<Func<Holon, TValue>> selector)
            => new RebindSelector(selector.Parameters[0], row).Visit(selector.Body);
    }

    private sealed class RebindSelector(ParameterExpression source, ParameterExpression target) : ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node) => node == source ? target : node;
    }

    internal static void ValidateSelectionAlias(string alias)
    {
        if (string.IsNullOrEmpty(alias) || alias.Length > 64
            || !AsciiLetter(alias[0]) || alias.Any(c => !AsciiLetter(c) && c is not (>= '0' and <= '9') && c != '_'))
            throw new ArgumentException("Column alias requires one to64 ASCII letters/digits/underscores, starting with a letter.");
    }

    private static bool AsciiLetter(char value) => value is >= 'A' and <= 'Z' or >= 'a' and <= 'z';
    private static TResult MetadataSelection<TValue, TResult>(string alias, string[] segments, bool nullable,
        ISelectionConsumer<TResult> consumer) where TValue : struct
        => nullable ? MetadataSelection<TValue?, TResult>(alias, segments, consumer)
            : MetadataSelection<TValue, TResult>(alias, segments, consumer);

    private static TResult MetadataSelection<TValue, TResult>(string alias, string[] segments, ISelectionConsumer<TResult> consumer)
    {
        var parameter = Expression.Parameter(typeof(Holon), "holon");
        var path = Expression.NewArrayInit(typeof(string), segments.Select(segment => Expression.Constant(segment)));
        var value = Expression.Call(typeof(CosmicQueryMetadata), "Value", new[] { typeof(TValue) }, parameter, path);
        return consumer.Bind(alias, Expression.Lambda<Func<Holon, TValue>>(value, parameter));
    }
    private static CosmicProjectionSelection<Holon> Required(OASISResult<CosmicProjectionSelection<Holon>> selection)
    {
        if (selection.IsError) throw new ArgumentException(selection.Message);
        return selection.Result;
    }
}
