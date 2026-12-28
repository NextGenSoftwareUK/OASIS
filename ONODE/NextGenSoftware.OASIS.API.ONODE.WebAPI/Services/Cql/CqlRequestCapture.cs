using System;
using System.Linq;
using System.Text.Json;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Models.Data;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Cql;

/// <summary>Detach caller-owned wire descriptions before callbacks or awaits. The compiler still
/// owns semantic admission; these larger capture ceilings only bound snapshot allocation.</summary>
internal static class CqlRequestCapture
{
    internal static CqlSetV1Request Capture(CqlSetV1Request value)
    {
        if(value==null)throw new ArgumentException("A set request is required.");
        var leaves=0;
        CqlSetV1Source Source(CqlSetV1Source source,int depth)
        {
            if(depth>CosmicSetQuery<Holon>.MaximumTreeDepth)throw new ArgumentException("Set capture exceeds its depth bound.");
            if(source?.Set==null&&++leaves>CosmicSetQuery<Holon>.MaximumTreeLeaves)throw new ArgumentException("Set capture exceeds its leaf bound.");
            if(source==null || source.Graph!=null)throw new ArgumentException("A set source without graph expansion is required.");
            var copy=Capture(new CqlV1Request {
                Where=source.Where,Filters=source.Filters,AnyOf=source.AnyOf,AnyChildren=source.AnyChildren,
                AnyDescendants=source.AnyDescendants,OrderBy=source.OrderBy,Descending=source.Descending,
                Skip=source.Skip,Take=source.Take??0
            });
            return new CqlSetV1Source {
                Set=source.Set==null?null:Node(source.Set,depth+1),
                Where=copy.Where,Filters=copy.Filters,AnyOf=copy.AnyOf,AnyChildren=copy.AnyChildren,
                AnyDescendants=copy.AnyDescendants,OrderBy=copy.OrderBy,Descending=copy.Descending,
                Skip=copy.Skip,Take=source.Take.HasValue?copy.Take:null,
                EntityStages=CaptureSetEntityStages(source.EntityStages),
                Columns=source.Columns==null?null:CaptureColumns(source.Columns),
                Stages=source.Stages==null?null:CaptureSelectedStages(source.Stages)
            };
        }
        CqlSetV1Node Node(CqlSetV1Node node,int depth)
        {
            if(node==null||depth>CosmicSetQuery<Holon>.MaximumTreeDepth)throw new ArgumentException("Set capture exceeds its depth bound.");
            return new CqlSetV1Node {Kind=node.Kind,Left=Source(node.Left,depth),Right=Source(node.Right,depth),
                Skip=node.Skip,Take=node.Take,Reverse=node.Reverse,
                Ordering=CaptureSetOrdering(node.Ordering),EntityStages=CaptureSetEntityStages(node.EntityStages),
                SelectedStages=node.SelectedStages==null?null:CaptureSelectedStages(node.SelectedStages)};
        }
        return new CqlSetV1Request {
            Provider=value.Provider,Kind=value.Kind,Left=Source(value.Left,1),Right=Source(value.Right,1),
            Reduction=value.Reduction,
            ReductionColumn=value.ReductionColumn,
            ReductionWhere=value.ReductionWhere==null?null:Capture(new CqlV1Request{Where=value.ReductionWhere}).Where,
            MaximumLeftRows=value.MaximumLeftRows,MaximumRightRows=value.MaximumRightRows,
            MaximumResults=value.MaximumResults,Skip=value.Skip,Take=value.Take,
            Ordering=CaptureSetOrdering(value.Ordering),
            Reverse=value.Reverse,IncludeMetadata=value.IncludeMetadata,
            EntityStages=CaptureSetEntityStages(value.EntityStages),
            OutputColumns=value.OutputColumns==null?null:CaptureColumns(value.OutputColumns),
            SelectedStages=value.SelectedStages==null?null:CaptureSelectedStages(value.SelectedStages)
        };
    }

    private static CqlV1Ordering[] CaptureSetOrdering(CqlV1Ordering[] ordering)
        =>ordering==null?null:Array(ordering,4,term=>term==null?throw new ArgumentException("Missing set ordering.")
            :new CqlV1Ordering{Field=term.Field,Descending=term.Descending});
    private static CqlSetV1EntityStage[] CaptureSetEntityStages(CqlSetV1EntityStage[] stages)
        =>stages==null?null:Array(stages,16,stage=>stage==null?throw new ArgumentException("Missing entity set stage.")
            :new CqlSetV1EntityStage{Operation=stage.Operation,Count=stage.Count,
                Where=stage.Where==null?null:Capture(new CqlV1Request{Where=stage.Where}).Where,
                Ordering=CaptureSetOrdering(stage.Ordering)});

    private static CqlCompositionV1Stage[] CaptureSelectedStages(CqlCompositionV1Stage[] stages)
    {
        var comparisons=0;
        CqlGroupedV1Filter Filter(CqlGroupedV1Filter value)
        {
            if(value==null || ++comparisons>32
                || value.Value.ValueKind is JsonValueKind.Object or JsonValueKind.Array
                || value.Value.ValueKind==JsonValueKind.String && value.Value.GetString()!.Length>512
                || value.Value.ValueKind==JsonValueKind.Number && value.Value.GetRawText().Length>64)
                throw new ArgumentException("Selected stage capture requires at most32 bounded scalar comparisons.");
            return new CqlGroupedV1Filter {Alias=value.Alias,Operator=value.Operator,
                Value=value.Value.ValueKind==JsonValueKind.Undefined ? default : value.Value.Clone()};
        }
        return Array(stages,16,stage=>stage==null ? throw new ArgumentException("Missing selected stage.")
            : new CqlCompositionV1Stage {
                Operation=stage.Operation,Count=stage.Count,
                Filters=stage.Filters==null?null:Array(stage.Filters,32,Filter),
                AnyOf=stage.AnyOf==null?null:Array(stage.AnyOf,32,Filter),
                Order=stage.Order==null?null:Array(stage.Order,8,term=>term==null
                    ?throw new ArgumentException("Missing selected ordering.")
                    :new CqlGroupedV1Ordering {Alias=term.Alias,Descending=term.Descending}),
                Columns=stage.Columns==null?null:Array(stage.Columns,32,column=>column==null
                    ?throw new ArgumentException("Missing selected binding.")
                    :new CqlCompositionV1Column {Alias=column.Alias,SourceAlias=column.SourceAlias})
            });
    }

    internal static CqlFederationV1Request CaptureAndValidateFederation(CqlFederationV1Request value)
    {
        var request = Capture(value);
        if (request.Providers == null || request.ProviderPriority == null
            || request.Providers.Length > 8 || request.ProviderPriority.Length > 8
            || request.Take is < 1 or > 100 || request.Skip is < 0 or > 1000
            || request.MaximumOutputBytes is < 1 or > CqlV1Endpoint.MaximumResponseBytes
            || request.MaximumDurationMilliseconds is < 1 or > 30000
            || request.MaximumRowsPerProvider < 1 || request.MaximumRowsPerProvider > (request.EnableContinuation ? 10000 : 100)
            || request.MaximumInputRows < 1 || request.MaximumInputRows > (request.EnableContinuation ? 10000 : 800)
            || request.MaximumProviderAttempts < 1 || request.MaximumProviderAttempts > (request.EnableContinuation ? 64 : 8)
            || request.Cursor != null && (!request.EnableContinuation || request.Cursor.Length is < 1 or > 4096))
            throw new ArgumentException("Invalid bounded federation request.");
        return request;
    }

    internal static CqlFederationV1Request Capture(CqlFederationV1Request value)
    {
        if (value == null) throw new ArgumentException("A federation request is required.");
        return new CqlFederationV1Request
        {
            Scope = value.Scope, Providers = Array(value.Providers, 8, item => item),
            ProviderPriority = Array(value.ProviderPriority, 8, item => item),
            Source = Capture(value.Source), IdentityMode = value.IdentityMode,
            Skip = value.Skip, Take = value.Take, MaximumInputRows = value.MaximumInputRows,
            MaximumRowsPerProvider = value.MaximumRowsPerProvider, MaximumInputBytes = value.MaximumInputBytes,
            MaximumOutputBytes = value.MaximumOutputBytes, MaximumWork = value.MaximumWork,
            MaximumProviderAttempts = value.MaximumProviderAttempts, MaximumDurationMilliseconds = value.MaximumDurationMilliseconds,
            EnableContinuation = value.EnableContinuation, Cursor = value.Cursor
        };
    }

    internal static CqlV1Request Capture(CqlV1Request value)
    {
        if (value == null) throw new ArgumentException("A source request is required.");
        if (value.MaximumDurationMilliseconds is < 1 or > 30000)
            throw new ArgumentException("Source execution duration is outside its bounded domain.");
        var filterCount = 0;
        CqlV1Filter Filter(CqlV1Filter filter)
        {
            if (filter == null || ++filterCount > 64) throw new ArgumentException("Filter capture is incomplete or oversized.");
            var scalar = filter.Value;
            void BoundScalar(JsonElement item, bool member)
            {
                if (item.ValueKind is JsonValueKind.Object or JsonValueKind.Array
                    || member && item.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined
                    || item.ValueKind == JsonValueKind.String && item.GetString()!.Length > 512
                    || item.ValueKind == JsonValueKind.Number && item.GetRawText().Length > 64)
                    throw new ArgumentException("Filter capture requires bounded scalar literals.");
            }
            // Capture freezes the same bounded membership accepted by the compiler.
            // It does not expand it into point reads or interpret literal types.
            if (filter.Operator == CqlV1Operator.In)
            {
                if (scalar.ValueKind != JsonValueKind.Array || scalar.GetArrayLength() is < 1 or > 100)
                    throw new ArgumentException("Membership capture requires one to100 literals.");
                foreach (var item in scalar.EnumerateArray()) BoundScalar(item, true);
            }
            else BoundScalar(scalar, false);
            return new CqlV1Filter
            {
                Field = filter.Field, MetadataPath = filter.MetadataPath == null ? null : Array(filter.MetadataPath, 8, item => item),
                Scalar = filter.Scalar, Operator = filter.Operator, Function = filter.Function,
                Value = scalar.ValueKind == JsonValueKind.Undefined ? default : scalar.Clone()
            };
        }
        int whereNodes = 0;
        CqlWhereV1Predicate Where(CqlWhereV1Predicate node, int depth)
        {
            if (node == null || depth > 8 || ++whereNodes > 31)
                throw new ArgumentException("WHERE capture exceeds its node/depth bound.");
            return new CqlWhereV1Predicate {
                Kind = node.Kind, Filter = node.Filter == null ? null : Filter(node.Filter),
                Terms = node.Terms == null ? null : Array(node.Terms, 12, term => Where(term, depth + 1)),
                Match = node.Match == null ? null : Where(node.Match, depth + 1),
                MaximumDepth = node.MaximumDepth, MaximumNodes = node.MaximumNodes
            };
        }
        var graph = value.Graph;
        return new CqlV1Request
        {
            Where = value.Where == null ? null : Where(value.Where, 1),
            Provider = value.Provider, OrderBy = value.OrderBy, Descending = value.Descending,
            Ordering = value.Ordering == null ? null : Array(value.Ordering, 4, term => term == null
                ? throw new ArgumentException("Missing row ordering.")
                : new CqlV1Ordering { Field = term.Field, Descending = term.Descending }),
            Skip = value.Skip, Take = value.Take, IncludeMetadata = value.IncludeMetadata, IncludeProofs = value.IncludeProofs,
            MaximumDurationMilliseconds = value.MaximumDurationMilliseconds,
            Filters = Array(value.Filters, 64, Filter), AnyOf = Array(value.AnyOf, 64, Filter),
            AnyChildren = Array(value.AnyChildren, 8, group => group == null
                ? throw new ArgumentException("Missing child group.")
                : new CqlV1ChildExists { Negated = group.Negated, Filters = Array(group.Filters, 64, Filter), AnyOf = Array(group.AnyOf, 64, Filter) }),
            AnyDescendants = Array(value.AnyDescendants, 8, group => group == null
                ? throw new ArgumentException("Missing descendant group.")
                : new CqlV1DescendantExists { Negated = group.Negated, MaximumDepth = group.MaximumDepth, MaximumNodes = group.MaximumNodes,
                    Filters = Array(group.Filters, 64, Filter), AnyOf = Array(group.AnyOf, 64, Filter) }),
            Graph = graph == null ? null : new CqlV1Graph { Recursive = graph.Recursive, MaxChildDepth = graph.MaxChildDepth,
                ChildType = graph.ChildType, MaximumNodes = graph.MaximumNodes,
                MaximumPayloadBytes = graph.MaximumPayloadBytes, Consistency = graph.Consistency }
        };
    }

    // Scalar windows deliberately retain null: omitted Take means the complete
    // eligible source, whereas zero means an empty source window.
    internal static CqlScalarV1Request Capture(CqlScalarV1Request value)
    {
        if (value == null) throw new ArgumentException("A scalar request is required.");
        var operation = value.Operation;
        var take = value.Take;
        var selection = value.Selection;
        var copiedSelection = selection == null ? null : new CqlScalarV1Selection
        {
            Field = selection.Field, ValueType = selection.ValueType, Nullable = selection.Nullable, Function = selection.Function,
            MetadataPath = selection.MetadataPath == null ? null : Array(selection.MetadataPath, 8, item => item)
        };
        var source = Capture(new CqlV1Request
        {
            Where = value.Where,
            Provider = value.Provider, Filters = value.Filters, AnyOf = value.AnyOf,
            AnyChildren = value.AnyChildren, AnyDescendants = value.AnyDescendants,
            Graph = value.Graph, OrderBy = value.OrderBy, Descending = value.Descending,
            Skip = value.Skip, Take = take ?? 0
        });
        return new CqlScalarV1Request
        {
            Operation = operation, Selection = copiedSelection, Provider = source.Provider,
            Where = source.Where,
            Filters = source.Filters, AnyOf = source.AnyOf, AnyChildren = source.AnyChildren,
            AnyDescendants = source.AnyDescendants, Graph = source.Graph,
            OrderBy = source.OrderBy, Descending = source.Descending, Skip = source.Skip, Take = take
        };
    }

    internal static CqlProjectionV1Request Capture(CqlProjectionV1Request value)
    {
        if (value == null) throw new ArgumentException("A projection request is required.");
        var operation = value.ResultOperation;
        var mapping = value.VirtualMappingId;
        var grouping = value.Grouping == null ? null : Capture(value.Grouping);
        var columns = CaptureColumns(value.Columns);
        var ordering = value.SelectedOrder == null ? null : Array(value.SelectedOrder, 8, term => term == null
            ? throw new ArgumentException("Missing selected ordering.")
            : new CqlGroupedV1Ordering { Alias = term.Alias, Descending = term.Descending });
        var source = Capture(new CqlV1Request
        {
            Where = value.Where,
            Provider = value.Provider, Filters = value.Filters, AnyOf = value.AnyOf,
            AnyChildren = value.AnyChildren, AnyDescendants = value.AnyDescendants,
            Graph = value.Graph, OrderBy = value.OrderBy, Descending = value.Descending,
            Skip = value.Skip, Take = value.Take
        });
        return new CqlProjectionV1Request
        {
            Provider = source.Provider, VirtualMappingId = mapping, ResultOperation = operation,
            Where = source.Where,
            Filters = source.Filters, AnyOf = source.AnyOf, AnyChildren = source.AnyChildren,
            AnyDescendants = source.AnyDescendants, Graph = source.Graph,
            OrderBy = source.OrderBy, Descending = source.Descending, Skip = source.Skip, Take = source.Take,
            Columns = columns, SelectedOrder = ordering, Grouping = grouping
        };
    }

    private static CqlMixedGroupingV1Request Capture(CqlMixedGroupingV1Request value)
    {
        return new CqlMixedGroupingV1Request
        {
            Keys = CaptureColumns(value.Keys),
            Columns = Array(value.Columns, 32, column => column == null
                ? throw new ArgumentException("Missing grouped column.")
                : new CqlGroupedV1Column
                {
                    Alias = column.Alias, KeyAlias = column.KeyAlias, Operation = column.Operation, Distinct = column.Distinct,
                    ProjectedInputAlias = column.ProjectedInputAlias,
                    Selection = column.Selection == null ? null : new CqlScalarV1Selection
                    {
                        Field = column.Selection.Field, ValueType = column.Selection.ValueType,
                        Nullable = column.Selection.Nullable, Function = column.Selection.Function,
                        MetadataPath = column.Selection.MetadataPath == null ? null
                            : Array(column.Selection.MetadataPath, 8, item => item)
                    }
                }),
            ResultFilters = Array(value.ResultFilters, 32, filter =>
            {
                if (filter == null || filter.Value.ValueKind is JsonValueKind.Object or JsonValueKind.Array
                    || filter.Value.ValueKind == JsonValueKind.String && filter.Value.GetString()!.Length > 512
                    || filter.Value.ValueKind == JsonValueKind.Number && filter.Value.GetRawText().Length > 64)
                    throw new ArgumentException("Grouped filters require bounded scalar literals.");
                return new CqlGroupedV1Filter { Alias = filter.Alias, Operator = filter.Operator,
                    Value = filter.Value.ValueKind == JsonValueKind.Undefined ? default : filter.Value.Clone() };
            }),
            ResultOrder = Array(value.ResultOrder, 32, order => order == null
                ? throw new ArgumentException("Missing grouped ordering.")
                : new CqlGroupedV1Ordering { Alias = order.Alias, Descending = order.Descending }),
            ResultSkip = value.ResultSkip, ResultTake = value.ResultTake, MaximumGroups = value.MaximumGroups
        };
    }

    internal static CqlProjectionV1Column[] CaptureColumns(CqlProjectionV1Column[] columns)
    {
        if(columns==null)return null;
        if(columns.Length==0)throw new ArgumentException("Selected indexed intent requires at least one column.");
        return Array(columns,32,column=>column==null?throw new ArgumentException("Missing selected column."):
            new CqlProjectionV1Column{Alias=column.Alias,Field=column.Field,ValueType=column.ValueType,Nullable=column.Nullable,Function=column.Function,
                Expression=column.Expression?.Clone(),
                Int32Replacement=CaptureInt32Replacement(column),NullReplacement=CaptureTextReplacement(column),WhenTrue=CaptureConditionalBranch(column,true),WhenFalse=CaptureConditionalBranch(column,false),
                MetadataPath=column.MetadataPath==null?null:Array(column.MetadataPath,8,item=>item)});
    }

    private static string CaptureConditionalBranch(CqlProjectionV1Column column,bool whenTrue)
    {
        var value=whenTrue?column.WhenTrue:column.WhenFalse;
        if(column.Function==CqlV1Function.BooleanTextCase)
        {
            if(value==null || value.Length>512)
                throw new ArgumentException("Conditional text requires two literal branches of at most512 characters.");
        }
        else if(value!=null) throw new ArgumentException("Only conditional text accepts branch literals.");
        return value;
    }

    private static int? CaptureInt32Replacement(CqlProjectionV1Column column)
    {
        if(column.Function==CqlV1Function.Int32Coalesce)
        {
            if(!column.Int32Replacement.HasValue)
                throw new ArgumentException("Int32 coalescing requires a captured integer replacement.");
        }
        else if(column.Int32Replacement.HasValue)
            throw new ArgumentException("Only Int32 coalescing accepts an integer replacement.");
        return column.Int32Replacement;
    }

    private static string CaptureTextReplacement(CqlProjectionV1Column column)
    {
        if(column.Function==CqlV1Function.TextCoalesce)
        {
            if(column.NullReplacement==null || column.NullReplacement.Length>512)
                throw new ArgumentException("Text coalescing needs a literal replacement of at most512 characters.");
        }
        else if(column.NullReplacement!=null)
            throw new ArgumentException("Only text coalescing accepts a replacement.");
        return column.NullReplacement;
    }

    private static TOutput[] Array<TInput, TOutput>(TInput[] values, int maximum, Func<TInput, TOutput> copy)
    {
        if (values == null || values.Length > maximum) throw new ArgumentException("Request collection capture is incomplete or oversized.");
        // Capture references once, then copy every nested mutable descriptor.
        return ((TInput[])values.Clone()).Select(copy).ToArray();
    }
}
