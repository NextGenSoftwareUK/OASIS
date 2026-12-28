using System;
using System.Collections.Generic;
using System.Linq;
using MongoDB.Bson;
using NextGenSoftware.OASIS.API.Core.Queries;

namespace NextGenSoftware.OASIS.API.Providers.MongoDBOASIS;

internal sealed partial class MongoCqlTranslator
{
    // A seek may only select a superset of what the expression admits. Every case the expression reads as a value while
    // the field is absent (the empty Guid, zero, null) is therefore left to the expression alone.
    private static void AddSeeks(BsonDocument filter, IEnumerable<CosmicQueryPredicate> conjunction)
    {
        var seeks = new List<BsonElement>();
        var pending = new Stack<CosmicQueryPredicate>(conjunction.Reverse());
        while (pending.Count != 0)
        {
            var predicate = pending.Pop();
            if (predicate is CosmicQueryLogical { IsAnd: true } both) { pending.Push(both.Right); pending.Push(both.Left); }
            else if (Seek(predicate) is { } seek) seeks.Add(seek);
        }
        var repeated = new BsonArray();
        foreach (var seek in seeks)
            if (seeks.Count(other => other.Name == seek.Name) == 1) filter.Add(seek);
            else repeated.Add(new BsonDocument(seek));
        if (repeated.Count != 0) filter.Add("$and", repeated);
    }

    private static BsonElement? Seek(CosmicQueryPredicate predicate)
    {
        var path = predicate is CosmicQueryComparison c ? c.Path : (predicate as CosmicQueryMembership)?.Path;
        if (path == null || path.IsMetadata || path.Segments.Count != 1) return null;
        var name = path.Segments[0];
        var field = name switch
        {
            "Id" => "HolonId",
            "ParentHolonId" or "CreatedByAvatarId" or "HolonType" or "Version" or "Name" or "Description" => name,
            _ => null
        };
        if (field == null) return null;
        var type = Nullable.GetUnderlyingType(path.ValueType) ?? path.ValueType;

        BsonValue Stored(CosmicQueryLiteral literal) => literal.Kind switch
        {
            CosmicQueryScalarKind.Guid when literal.Value is Guid id && id != Guid.Empty => new BsonString(id.ToString("D")),
            CosmicQueryScalarKind.String when type == typeof(string) => new BsonString((string)literal.Value),
            CosmicQueryScalarKind.Int64 when type == typeof(int) || type == typeof(long) || type.IsEnum
                => new BsonInt64(Convert.ToInt64(literal.Value, System.Globalization.CultureInfo.InvariantCulture)),
            _ => null
        };
        // The partial unique model indexes are only usable when the query itself states the stored type.
        BsonElement Condition(BsonDocument condition)
            => new(field, type == typeof(string) ? condition.Add("$type", "string") : condition);
        static bool IsZero(BsonValue value) => value.IsInt64 && value.AsInt64 == 0;

        if (predicate is CosmicQueryMembership membership)
        {
            var values = membership.Values.Select(Stored).ToArray();
            if (values.Length == 0 || values.Any(value => value == null || IsZero(value))) return null;
            return Condition(new BsonDocument("$in", new BsonArray(values.Distinct())));
        }

        var comparison = (CosmicQueryComparison)predicate;
        var expected = Stored(comparison.Literal);
        if (expected == null) return null;
        if (comparison.Operator == CosmicQueryComparisonOperator.Equal)
            return IsZero(expected) ? null
                : type == typeof(string) ? Condition(new BsonDocument("$eq", expected)) : new BsonElement(field, expected);
        var symbol = comparison.Operator switch
        {
            CosmicQueryComparisonOperator.GreaterThan => "$gt", CosmicQueryComparisonOperator.GreaterThanOrEqual => "$gte",
            CosmicQueryComparisonOperator.LessThan => "$lt", CosmicQueryComparisonOperator.LessThanOrEqual => "$lte",
            _ => null
        };
        if (symbol == null || expected.IsString && type != typeof(string)) return null;
        // A numeric range is implied only when it cannot include the zero an absent field reads as.
        if (expected.IsInt64 && !(symbol == "$gt" && expected.AsInt64 >= 0 || symbol == "$gte" && expected.AsInt64 > 0)) return null;
        return Condition(new BsonDocument(symbol, expected));
    }
}
