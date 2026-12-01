using System;
using System.Linq;
using MongoDB.Bson;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;

namespace NextGenSoftware.OASIS.API.Providers.MongoDBOASIS;

internal sealed partial class MongoCqlTranslator
{
    // Compilation does not enroll a capability. Actual adapter admission and
    // bounded native packet decoding are required before this can be dispatched.
    internal MongoCqlProjectionCommand CompileGrouped<T, TKey, TResult>(
        CosmicGroupedSelection<T, TKey, TResult> query, int maximumGroups) where T : IHolon
    {
        if (maximumGroups < 0 || maximumGroups > query.Grouping.Options.MaximumGroups)
            throw new ArgumentOutOfRangeException(nameof(maximumGroups));

        var source = CompileSource(query.Source, out var traverses);
        var page = SelectedWindow(query.Source, query.Source.Limit);
        page.Add(new("$limit", (long)CosmicNumericScalarResults.MaximumParticipatingValues + 1));

        var cells = new BsonDocument { { "_id", 0 } };
        var identity = new BsonDocument();
        var reduction = new BsonDocument();
        var invalid = new BsonArray();
        var sort = new BsonDocument();
        BsonValue Bad(Type valueType, string cell)
            => valueType.IsValueType && Nullable.GetUnderlyingType(valueType) == null
                ? Op("$ne", cell + ".s", Literal(2))
                : Op("$eq", cell + ".s", Literal(3));

        for (var index = 0; index < query.Grouping.Key.Columns.Count; index++)
        {
            var key = query.Grouping.Key.Columns[index];
            var name = "k" + index;
            cells.Add(name, ProjectionCell(key, "cqlgroupkey" + index));
            if (key.Function == CosmicProjectionFunction.None)
                cells.Add(name + "order", OrderingKey(key.Path, "cqlgrouporder" + index));
            // Comparable keys own GUID and exact timestamp normalization. Keep
            // one typed cell separately for the detached result decoder.
            identity.Add(name, Choose(Op("$eq", "$" + name + ".s", Literal(2)),
                (BsonValue)(key.Function == CosmicProjectionFunction.None ? "$" + name + "order.value" : "$" + name + ".v"),
                Literal(BsonNull.Value)));
            reduction.Add(name, new BsonDocument("$first", "$" + name));
            invalid.Add(Bad(key.ValueType, "$" + name));
            sort.Add("_id." + name, 1);
        }

        var zero = Literal(new BsonDecimal128(Decimal128.Zero));
        var limb = Literal(new BsonDecimal128(new Decimal128(CosmicNumericScalarResults.LimbBase)));
        var numeric = new BsonDocument();
        var high = new BsonDocument();
        var distinctCounts = new BsonDocument();
        var distinctFields = new BsonArray();
        for (var index = 0; index < query.Columns.Count; index++)
        {
            var column = query.Columns[index];
            if (column.KeyIndex >= 0 || column.InputValueType == null) continue;
            var name = "a" + index;
            cells.Add(name, column.InputProjection is { } projected
                ? ProjectionCell(projected, "cqlgroupaggregate" + index)
                : ProjectionCell(column.Selector, "cqlgroupaggregate" + index));
            invalid.Add(Bad(column.InputValueType, "$" + name));
            var present = Op("$eq", "$" + name + ".s", Literal(2));
            if (column.Operation == CosmicScalarOperation.LongCount && column.Distinct)
            {
                var type = Nullable.GetUnderlyingType(column.InputValueType) ?? column.InputValueType;
                BsonValue identityValue = type == typeof(Guid)
                    ? ComparableGuid("$" + name + ".v") : (BsonValue)("$" + name + ".v");
                reduction.Add(name + "distinct", new BsonDocument("$addToSet",
                    Choose(present, identityValue, Literal(BsonNull.Value))));
                var populated = new BsonDocument("$setDifference", new BsonArray
                    { "$" + name + "distinct", new BsonArray { BsonNull.Value } });
                distinctCounts.Add(name + "present", new BsonDocument("$toLong",
                    new BsonDocument("$size", populated)));
                distinctFields.Add(name + "distinct");
            }
            else reduction.Add(name + "present", new BsonDocument("$sum", Choose(present, Literal(1L), Literal(0L))));
            if (column.Operation == CosmicScalarOperation.LongCount) continue;
            if (column.Operation is CosmicScalarOperation.Sum or CosmicScalarOperation.Average)
            {
                var inputType = Nullable.GetUnderlyingType(column.InputValueType) ?? column.InputValueType;
                var floating = inputType == typeof(float) || inputType == typeof(double);
                numeric.Add(name + "number", Choose(present,
                    floating ? (BsonValue)("$" + name + ".v") : new BsonDocument("$toDecimal", "$" + name + ".v"),
                    floating ? Literal(0d) : zero));
                if (inputType == typeof(decimal))
                {
                    high.Add(name + "parts", DecimalScaledParts("$" + name + "number"));
                    for (var part = 0; part < CosmicDecimalScalarResults.LimbCount; part++)
                        reduction.Add(name + "d" + part, new BsonDocument("$sum", Op("$arrayElemAt", "$" + name + "parts", Literal(part))));
                }
                else if (floating)
                {
                    high.Add(name + "parts", FloatingScaledParts("$" + name + "number", inputType == typeof(float)));
                    var width = inputType == typeof(float) ? CosmicFloatingAggregateResults.SingleLimbCount : CosmicFloatingAggregateResults.DoubleLimbCount;
                    for (var part = 0; part < width; part++)
                        reduction.Add(name + "f" + part, new BsonDocument("$sum", Op("$arrayElemAt", "$" + name + "parts", Literal(part))));
                }
                else
                {
                    high.Add(name + "high", new BsonDocument("$trunc", new BsonArray
                        { Op("$divide", "$" + name + "number", limb), Literal(0) }));
                    reduction.Add(name + "high", new BsonDocument("$sum", "$" + name + "high"));
                    reduction.Add(name + "low", new BsonDocument("$sum", Op("$subtract", "$" + name + "number",
                        Op("$multiply", "$" + name + "high", limb))));
                }
            }
            else if (column.Operation is CosmicScalarOperation.Min or CosmicScalarOperation.Max)
            {
                if (column.InputProjection == null)
                    cells.Add(name + "order", OrderingKey(column.Selector, "cqlgroupextreme" + index));
                var comparable = "$" + name + (column.InputProjection == null ? "order.value" : ".v");
                reduction.Add(name, new BsonDocument(column.Operation == CosmicScalarOperation.Min ? "$min" : "$max",
                    Choose(present, new BsonDocument { { "k", comparable },
                        { "v", "$" + name + ".v" } }, Literal(BsonNull.Value))));
            }
            else throw new NotSupportedException("Unknown grouped native aggregate.");
        }

        page.Add(new("$project", cells));
        if (numeric.ElementCount != 0) page.Add(new("$set", numeric));
        if (high.ElementCount != 0) page.Add(new("$set", high));
        reduction.InsertAt(0, new BsonElement("_id", identity));
        reduction.Add("inputs", new BsonDocument("$sum", Literal(1L)));
        reduction.Add("invalid", new BsonDocument("$sum", Choose(new BsonDocument("$or", invalid), Literal(1L), Literal(0L))));
        page.Add(new("$group", reduction));
        if (distinctCounts.ElementCount != 0)
        {
            page.Add(new("$set", distinctCounts));
            page.Add(new("$unset", distinctFields));
        }
        // Pack native word accumulators before publication. Each floating slot
        // retains one fixed-width array plus participation, rather than exposing
        // seventy independent output fields to the result envelope.
        var floatingPackets = new BsonDocument();
        var floatingFields = new BsonArray();
        for (var index = 0; index < query.Columns.Count; index++)
        {
            var column = query.Columns[index];
            if (column.InputValueType == null || column.Operation is not (CosmicScalarOperation.Sum or CosmicScalarOperation.Average)) continue;
            var type = Nullable.GetUnderlyingType(column.InputValueType) ?? column.InputValueType;
            if (type != typeof(float) && type != typeof(double)) continue;
            var width = type == typeof(float) ? CosmicFloatingAggregateResults.SingleLimbCount : CosmicFloatingAggregateResults.DoubleLimbCount;
            var words = new BsonArray();
            for (var part = 0; part < width; part++)
            {
                var field = "a" + index + "f" + part;
                words.Add("$" + field); floatingFields.Add(field);
            }
            floatingPackets.Add("a" + index + "parts", words);
        }
        if (floatingPackets.ElementCount != 0)
        {
            page.Add(new("$set", floatingPackets));
            page.Add(new("$unset", floatingFields));
        }
        var means = new BsonDocument();
        var floatingPreparation = new BsonDocument();
        var floatingShifts = new BsonDocument();
        var decimalPreparation = new BsonDocument();
        var decimalRounding = new BsonDocument();
        var decimalPublication = new BsonDocument();
        for (var index = 0; index < query.Columns.Count; index++)
        {
            var column = query.Columns[index];
            var inputType = column.InputValueType == null ? null : Nullable.GetUnderlyingType(column.InputValueType) ?? column.InputValueType;
            var decimalInput = inputType == typeof(decimal);
            var floating = inputType == typeof(float) || inputType == typeof(double);
            if (decimalInput && column.Operation is CosmicScalarOperation.Sum or CosmicScalarOperation.Average)
            {
                var average = column.Operation == CosmicScalarOperation.Average;
                var output = (average ? "cqlGroupAverage" : "cqlDecimalSum") + index;
                var parts = new BsonArray(Enumerable.Range(0, CosmicDecimalScalarResults.LimbCount)
                    .Select(part => (BsonValue)("$a" + index + "d" + part)));
                AddDecimalAggregate(decimalPreparation, decimalRounding, decimalPublication,
                    output, parts, "$a" + index + "present", average);
            }
            else if (floating && column.Operation is CosmicScalarOperation.Sum or CosmicScalarOperation.Average)
            {
                var average = column.Operation == CosmicScalarOperation.Average;
                var output = (average ? "cqlGroupAverage" : "cqlFloatingSum") + index;
                AddFloatingAggregate(floatingPreparation, floatingShifts, means, output,
                    "$a" + index + "parts", "$a" + index + "present", average, inputType == typeof(float));
            }
            else if (column.Operation == CosmicScalarOperation.Average)
                means.Add("cqlGroupAverage" + index, GroupedAverageValue(index));
        }
        // Keep the Decimal expressions below hosted BSON nesting limits.
        if (decimalPublication.ElementCount != 0)
        {
            page.Add(new("$set", decimalPreparation));
            page.Add(new("$set", decimalRounding));
            page.Add(new("$set", decimalPublication));
            page.Add(new("$unset", new BsonArray(decimalPreparation.Names.Concat(decimalRounding.Names))));
        }
        if (floatingPreparation.ElementCount != 0)
        {
            // Bound expression nesting by materializing the exact arithmetic and bit shift as separate native stages.
            page.Add(new("$set", floatingPreparation));
            page.Add(new("$set", floatingShifts));
        }
        if (means.ElementCount != 0) page.Add(new("$set", means));
        if (floatingPreparation.ElementCount != 0)
            page.Add(new("$unset", new BsonArray(floatingPreparation.Names.Concat(floatingShifts.Names))));
        // Compute global participation before the group output sentinel. Neither
        // excess work nor excess groups can silently become a partial success.
        page.Add(new("$setWindowFields", new BsonDocument("output", new BsonDocument("work", new BsonDocument
        {
            { "$sum", "$inputs" },
            { "window", new BsonDocument("documents", new BsonArray { "unbounded", "unbounded" }) }
        }))));
        var sortFields = new BsonDocument();
        var selectedSort = new BsonDocument();
        for (var index = 0; index < query.Orderings.Count; index++)
        {
            var ordering = query.Orderings[index];
            var column = query.Columns[ordering.ColumnIndex];
            BsonValue value;
            if (column.KeyIndex >= 0) value = "$_id.k" + column.KeyIndex;
            else if (column.Operation is CosmicScalarOperation.Count or CosmicScalarOperation.LongCount)
                value = column.InputValueType == null ? "$inputs" : "$a" + ordering.ColumnIndex + "present";
            else if (column.Operation is CosmicScalarOperation.Min or CosmicScalarOperation.Max)
                value = "$a" + ordering.ColumnIndex + ".k";
            else if (column.Operation == CosmicScalarOperation.Sum)
                // Integer limbs rejoin exactly; Decimal/floating domains use
                // their independently normalized native result values.
                value = GroupedSumValue(column, ordering.ColumnIndex);
            else if (column.Operation == CosmicScalarOperation.Average)
                value = "$cqlGroupAverage" + ordering.ColumnIndex;
            else throw new NotSupportedException("Exact native ordering is not enrolled for this aggregate.");
            var alias = "cqlGroupSort" + index;
            sortFields.Add(alias, value);
            selectedSort.Add(alias, ordering.Descending ? -1 : 1);
        }
        if (sortFields.ElementCount != 0)
        {
            page.Add(new("$set", sortFields));
            // The complete normalized identity is always the final stable tie.
            selectedSort.AddRange(sort);
            sort = selectedSort;
        }
        page.Add(new("$set", new BsonDocument("cqlGroupFilter", query.ResultPredicates.Count == 0 ? Literal(true)
            : Op("$and", query.ResultPredicates.Select(predicate => GroupFilterPredicate(query, predicate)).ToArray()))));
        // Page membership is computed natively, while every bounded group
        // packet remains available to prove off-page domains and arithmetic.
        page.Add(new("$setWindowFields", new BsonDocument
        {
            { "sortBy", sort },
            { "output", new BsonDocument("cqlGroupPosition", new BsonDocument
                { { "$sum", Choose("$cqlGroupFilter", Literal(1L), Literal(0L)) }, { "window", new BsonDocument("documents", new BsonArray { "unbounded", "current" }) } }) }
        }));
        page.Add(new("$set", new BsonDocument("resultMember", Op("$and", "$cqlGroupFilter",
            Op("$gt", "$cqlGroupPosition", Literal(query.ResultOffset)),
            query.ResultLimit.HasValue
                ? Op("$lte", "$cqlGroupPosition", Literal((long)query.ResultOffset + query.ResultLimit.Value))
                : Literal(true)))));
        page.Add(new("$sort", sort));
        page.Add(new("$limit", maximumGroups + 1));
        page.Add(new("$unset", new BsonArray(sortFields.Names.Concat(means.Names).Concat(decimalPublication.Names).Concat(new[] { "cqlGroupPosition", "cqlGroupFilter" }))));
        if (traverses) FinishDescendantEnvelope(source, page); else source.AddRange(page);
        ValidatePipeline(source);
        var membership = query.Source.Predicates.Any(p => p is CosmicQueryAnyChild || p is CosmicQueryAnyDescendant);
        return new MongoCqlProjectionCommand(source.ToArray(), membership,
            membership || query.Source.GraphOptions != null, traverses, query.Source.Limit == 0);
    }
}
