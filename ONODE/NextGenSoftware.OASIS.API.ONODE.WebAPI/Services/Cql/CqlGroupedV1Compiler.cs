using System;
using System.Linq;
using System.Linq.Expressions;
using System.Globalization;
using System.Text.Json;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Models.Data;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Cql;

public static partial class CqlV1Compiler
{
    public static CosmicGroupedSelection<Holon, CosmicProjectionRecord, CosmicProjectionRecord> CompileGrouped(
        CqlGroupedV1Request request, Guid actor, ProviderType? provider)
        =>CompileGrouped(request,actor,provider,null);

    public static CosmicGroupedSelection<Holon, CosmicProjectionRecord, CosmicProjectionRecord> CompileGrouped(
        CqlGroupedV1Request request, Guid actor, ProviderType? provider,CosmicQueryReadAccess access)
    {
        ValidateGroupedDescription(request);
        // Key-only grouping over the full admitted input does not depend on source order.
        var unorderedKeyGrouping = request.OrderBy == "None" && request.Take == null && request.Skip == 0
            && request.Graph == null
            && request.Columns.All(column => column?.KeyAlias != null && column.Operation == null && column.Selection == null);
        var source = CompileSource(actor, provider, request.Filters, request.AnyOf, request.AnyChildren,
            request.AnyDescendants, request.Graph, request.OrderBy, request.Descending, request.Skip, request.Take,access,
            unorderedKeyGrouping: unorderedKeyGrouping, where: request.Where);
        return CompileGroupedSelection(request, source);
    }

    private static void ValidateGroupedDescription(CqlGroupedV1Request request)
    {
        if (request == null || request.Keys == null || request.Keys.Length is < 1 or > 8
            || request.ResultFilters == null || request.ResultFilters.Length > 32
            || request.ResultOrder == null || request.ResultOrder.Length > 32
            || request.Columns == null || request.Columns.Length is < 1 or > 32 || request.MaximumGroups is < 1 or > 100)
            throw new ArgumentException("Grouping requires one to8 keys, one to32 columns and one to100 output groups.");
    }

    /// <summary>Bind grouping to the exact source already captured for both stored and virtual branches.</summary>
    public static CosmicMixedGroupingPlan<Holon, CosmicProjectionRecord, CosmicProjectionRecord> CompileMixedGrouping(
        CosmicProjectionQuery<Holon, CosmicProjectionRecord> projection, CqlMixedGroupingV1Request description)
    {
        if (projection == null || description == null) throw new ArgumentException("A mixed projection and grouping are required.");
        var request = new CqlGroupedV1Request
        {
            Keys = description.Keys, Columns = description.Columns,
            ResultFilters = description.ResultFilters, ResultOrder = description.ResultOrder,
            ResultSkip = description.ResultSkip, ResultTake = description.ResultTake,
            MaximumGroups = description.MaximumGroups
        };
        ValidateGroupedDescription(request);
        var selected = CompileGroupedSelection(request, projection.Source, projection);
        var prepared = CosmicMixedProjectionResults.PrepareGrouping(projection, selected);
        if (prepared.IsError) throw new ArgumentException(prepared.Message);
        return prepared.Result;
    }

    private static CosmicGroupedSelection<Holon, CosmicProjectionRecord, CosmicProjectionRecord> CompileGroupedSelection(
        CqlGroupedV1Request request, CosmicQuery<Holon> source, CosmicProjectionQuery<Holon, CosmicProjectionRecord>? mixedProjection = null)
    {
        var options = CosmicGroupingOptions.Create(request.MaximumGroups, 1024 * 1024).Result;
        var keys = request.Keys.Select(column =>
            mixedProjection == null && column?.Expression is JsonElement expression
                ? CompileRowExpression(column, expression)
                : ProjectionColumn(column)).ToArray();
        var groupingResult = mixedProjection != null ? source.GroupByMixedProjectionColumns(keys, options)
            : source.GroupByColumns(keys, options);
        if (groupingResult.IsError) throw new ArgumentException(groupingResult.Message);
        var grouping = groupingResult.Result;
        var bindings = request.Columns.Select(column =>
        {
            if (column == null) throw new ArgumentException("Grouped columns cannot be null.");
            // Reuse the public alias grammar even for columns with no selector.
            ValidateSelectionAlias(column.Alias);
            if (column.KeyAlias != null)
            {
                if (column.Operation != null || column.Selection != null || column.ProjectedInputAlias != null || column.Distinct) throw new ArgumentException("A key column cannot also aggregate.");
                var index = grouping.Key.Columns.ToList().FindIndex(key => key.Alias == column.KeyAlias);
                return RequiredBinding(CosmicGroupedBinding<Holon, CosmicProjectionRecord>.Key(grouping, column.Alias, index));
            }
            if (column.Operation == "Count" || column.Operation == "LongCount" && column.Selection == null && column.ProjectedInputAlias == null)
            {
                if (column.Selection != null || column.ProjectedInputAlias != null || column.Distinct) throw new ArgumentException("Grouped row counts do not select paths or distinct values.");
                return column.Operation == "Count"
                    ? RequiredBinding(CosmicGroupedBinding<Holon, CosmicProjectionRecord>.Aggregate(grouping, column.Alias, source.Count().Result))
                    : RequiredBinding(CosmicGroupedBinding<Holon, CosmicProjectionRecord>.Aggregate(grouping, column.Alias, source.LongCount().Result));
            }
            var operation = column.Operation switch
            {
                "LongCount" => CosmicScalarOperation.LongCount,
                "Min" => CosmicScalarOperation.Min, "Max" => CosmicScalarOperation.Max,
                "Sum" => CosmicScalarOperation.Sum, "Average" => CosmicScalarOperation.Average,
                _ => throw new ArgumentException("Select an explicit key or supported grouped aggregate.")
            };
            if (column.Distinct && operation != CosmicScalarOperation.LongCount)
                throw new ArgumentException("Distinct grouped values require selected LongCount.");
            if (column.ProjectedInputAlias != null)
            {
                if (mixedProjection == null || column.Selection != null)
                    throw new ArgumentException("A projected aggregate input requires a mixed source and one selector.");
                var input = mixedProjection.Columns.SingleOrDefault(candidate =>
                    string.Equals(candidate.Alias, column.ProjectedInputAlias, StringComparison.Ordinal))
                    ?? throw new ArgumentException("The grouped input alias must name an exact captured projection column.");
                return RequiredBinding(CosmicGroupedBinding<Holon, CosmicProjectionRecord>.MixedAggregate(
                    grouping, column.Alias, input, operation, column.Distinct));
            }
            var selected = column.Selection ?? throw new ArgumentException("This aggregate requires a selection.");
            if (selected.Function.HasValue) throw new ArgumentException("Computed grouped selections require native function enrollment.");
            return CompileSelection(new CqlProjectionV1Column { Alias = column.Alias, Field = selected.Field,
                MetadataPath = selected.MetadataPath, ValueType = selected.ValueType, Nullable = selected.Nullable },
                new GroupedSelectionConsumer(grouping, column.Alias, operation, column.Distinct));
        }).ToArray();
        var result = grouping.SelectColumns(bindings);
        if (result.IsError) throw new ArgumentException(result.Message);
        var ordered = result.Result;
        foreach (var filter in request.ResultFilters)
            ordered = BindGroupedFilter(ordered, filter);
        foreach (var order in request.ResultOrder)
        {
            if (order == null) throw new ArgumentException("Result ordering cannot contain null entries.");
            var column = ordered.Columns.SingleOrDefault(candidate => candidate.Alias == order.Alias)
                ?? throw new ArgumentException("Result ordering must name an exact selected output alias.");
            ordered = BindGroupedOrdering(ordered, column.ValueType, column.Alias, order.Descending);
        }
        var page = ordered.Skip(request.ResultSkip);
        if (page.IsError) throw new ArgumentException(page.Message);
        if (request.ResultTake.HasValue) page = page.Take(request.ResultTake.Value);
        if (page.IsError) throw new ArgumentException(page.Message);
        return page.Result;
    }

    private static CosmicGroupedSelection<Holon, CosmicProjectionRecord, CosmicProjectionRecord> BindGroupedFilter(
        CosmicGroupedSelection<Holon, CosmicProjectionRecord, CosmicProjectionRecord> query, CqlGroupedV1Filter filter)
    {
        if (filter == null) throw new ArgumentException("A selected filter is required.");
        var column = query.Columns.SingleOrDefault(candidate => candidate.Alias == filter.Alias)
            ?? throw new ArgumentException("Result filtering must name an exact selected output alias.");
        var filtered = query.Where(CompileSelectedFilter(column.ValueType, column.Alias, filter.Operator, filter.Value));
        if (filtered.IsError) throw new ArgumentException(filtered.Message);
        return filtered.Result;
    }

    private static CosmicGroupedSelection<Holon, CosmicProjectionRecord, CosmicProjectionRecord> BindGroupedOrdering(
        CosmicGroupedSelection<Holon, CosmicProjectionRecord, CosmicProjectionRecord> query, Type type, string alias, bool descending)
        => BindSelectedOrdering(type, alias, descending, query.Orderings.Count > 0, new GroupedOrderingConsumer(query));

    private sealed class GroupedOrderingConsumer : ISelectedOrderingConsumer<CosmicGroupedSelection<Holon, CosmicProjectionRecord, CosmicProjectionRecord>>
    {
        private readonly CosmicGroupedSelection<Holon, CosmicProjectionRecord, CosmicProjectionRecord> query;
        internal GroupedOrderingConsumer(CosmicGroupedSelection<Holon, CosmicProjectionRecord, CosmicProjectionRecord> query) { this.query = query; }
        public CosmicGroupedSelection<Holon, CosmicProjectionRecord, CosmicProjectionRecord> Bind<TValue>(
            Expression<Func<CosmicProjectionRecord, TValue>> selector, bool descending, bool append)
        {
            var result = append ? (descending ? query.ThenByDescending(selector) : query.ThenBy(selector))
                : (descending ? query.OrderByDescending(selector) : query.OrderBy(selector));
            if (result.IsError) throw new ArgumentException(result.Message);
            return result.Result;
        }
    }

    private static CosmicGroupedBinding<Holon, CosmicProjectionRecord> RequiredBinding(
        OASISResult<CosmicGroupedBinding<Holon, CosmicProjectionRecord>> result)
    {
        if (result.IsError) throw new ArgumentException(result.Message);
        return result.Result;
    }

    private sealed class GroupedSelectionConsumer : ISelectionConsumer<CosmicGroupedBinding<Holon, CosmicProjectionRecord>>,
        IScalarConsumer<CosmicGroupedBinding<Holon, CosmicProjectionRecord>>
    {
        private readonly CosmicGroupedQuery<Holon, CosmicProjectionRecord> grouping;
        private readonly string alias;
        private readonly CosmicScalarOperation operation;
        private readonly bool distinct;
        internal GroupedSelectionConsumer(CosmicGroupedQuery<Holon, CosmicProjectionRecord> grouping, string alias, CosmicScalarOperation operation, bool distinct)
        { this.grouping = grouping; this.alias = alias; this.operation = operation; this.distinct = distinct; }
        public CosmicGroupedBinding<Holon, CosmicProjectionRecord> Bind<TValue>(string unused, Expression<Func<Holon, TValue>> selector)
            => operation == CosmicScalarOperation.LongCount
                ? RequiredBinding(CosmicGroupedBinding<Holon, CosmicProjectionRecord>.CountValues(grouping, alias, selector, distinct))
                : BindScalar(grouping.Source, operation, selector, this);
        public CosmicGroupedBinding<Holon, CosmicProjectionRecord> Consume<TResult>(OASISResult<CosmicScalarQuery<Holon, TResult>> intent)
        {
            if (intent.IsError) throw new ArgumentException(intent.Message);
            return RequiredBinding(CosmicGroupedBinding<Holon, CosmicProjectionRecord>.Aggregate(grouping, alias, intent.Result));
        }
    }
}
