using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.Core.Enums;

namespace NextGenSoftware.OASIS.API.Providers.Neo4jOASIS;

internal sealed partial class NeoCqlTranslator
{
    internal readonly Dictionary<string, object> Parameters;
    internal bool HasRelationship { get; private set; }
    private readonly int _relationshipDepth;
    private readonly string _node;
    private readonly string _projection;
    private readonly CosmicQueryReadAccess _access;
    internal NeoCqlTranslator(CosmicQueryReadAccess access=null):this("h","p",new Dictionary<string,object>(StringComparer.Ordinal),access){}
    internal NeoCqlTranslator(string node,string projection,Dictionary<string,object> parameters,CosmicQueryReadAccess access,int relationshipDepth=0)
    {_node=node;_projection=projection;Parameters=parameters;_access=access;_relationshipDepth=relationshipDepth;}
    internal string Bind(object value)
    {
        if (Parameters.Count >= 900) throw new NotSupportedException("Neo4j CQL exceeds its 900-parameter budget.");
        var name = "cql" + Parameters.Count; Parameters.Add(name, value); return "$" + name;
    }
    private static bool NullablePath(CosmicQueryPath path)
        => !path.ValueType.IsValueType || Nullable.GetUnderlyingType(path.ValueType) != null;
    private (string Value, string Guard, string Null) Operand(CosmicQueryPath path)
    {
        if (!path.IsMetadata)
        {
            var name = path.Segments.Single();
            if (!new[] { "Id", "Name", "Description", "Version", "HolonType", "IsActive", "IsPublic", "ParentHolonId", "VersionId",
                "PreviousVersionId", "CreatedByAvatarId", "ModifiedByAvatarId" }.Contains(name, StringComparer.Ordinal))
                throw new NotSupportedException("Neo4j CQL canonical path is unsupported.");
            var column = _projection+"[" + Bind("f_" + name) + "]";
            return (column, "true", column + " IS NULL");
        }
        var key = NeoCqlProjection.PathKey(path.Segments);
        var projection = ProjectionFor(path);
        var kind = projection+"[" + Bind(key + "_kind") + "]";
        var value = projection+"[" + Bind(key + "_value") + "]";
        var type = Nullable.GetUnderlyingType(path.ValueType) ?? path.ValueType;
        string guard;
        if (type == typeof(string)) guard = kind + "='string'";
        else if (type == typeof(DateTime))
        {
            var date = NeoCqlDate.Operand(kind, value, Bind);
            guard = date.Guard; value = date.Value;
        }
        else if (type == typeof(ulong))
        {
            var unsigned = NeoCqlUInt64.Operand(kind, value, Bind);
            guard = unsigned.Guard; value = unsigned.Value;
        }
        else if (type == typeof(float))
        {
            var number = NeoCqlSingle.Operand(kind, value, Bind);
            guard = number.Guard; value = number.Value;
        }
        else if (type == typeof(double))
        {
            var number = NeoCqlDouble.Operand(kind, value, Bind);
            guard = number.Guard; value = number.Value;
        }
        else if (type == typeof(decimal))
        {
            var number = NeoCqlDecimal.Operand(kind, value, Bind);
            guard = number.Guard; value = number.Value;
        }
        else if (type == typeof(bool)) guard = kind + "='boolean'";
        else if (type == typeof(Guid))
        {
            var text="CASE WHEN "+kind+"='string' THEN "+value+" ELSE null END";
            guard=kind+"='string' AND "+text+" =~ "+Bind(NeoCqlProjection.GuidTextPattern);
            value="toLower("+text+")";
        }
        else if (type == typeof(HolonType) || type == typeof(ProviderType))
        {
            var defined=Enum.GetValues(type).Cast<object>().Select(item=>Convert.ToInt64(item,CultureInfo.InvariantCulture)).Distinct().ToArray();
            guard=kind+"='integer' AND "+value+" IN "+Bind(defined);
        }
        else if (NeoCqlIntegerDomain.TryBounds(type,out var bounds))
        {
            guard = kind + "='integer'";
            if (type != typeof(long)) guard += " AND " + value + ">="+bounds.Minimum.ToString(CultureInfo.InvariantCulture)+
                " AND " + value + "<="+bounds.Maximum.ToString(CultureInfo.InvariantCulture);
        }
        else throw new NotSupportedException("Neo4j CQL metadata scalar domain is unsupported.");
        return (value, "(" + guard + ")", kind + "='null'");
    }
    internal static string Symbol(CosmicQueryComparisonOperator operation) => operation switch {
        CosmicQueryComparisonOperator.Equal => "=", CosmicQueryComparisonOperator.NotEqual => "<>",
        CosmicQueryComparisonOperator.GreaterThan => ">", CosmicQueryComparisonOperator.GreaterThanOrEqual => ">=",
        CosmicQueryComparisonOperator.LessThan => "<", CosmicQueryComparisonOperator.LessThanOrEqual => "<=",
        _ => throw new NotSupportedException("Unknown Neo4j CQL comparison.") };
    internal static object Literal(CosmicQueryLiteral literal) => literal.Kind switch {
        CosmicQueryScalarKind.Double or CosmicQueryScalarKind.String or CosmicQueryScalarKind.Boolean or CosmicQueryScalarKind.Int64 => literal.Value,
        CosmicQueryScalarKind.Guid => ((Guid)literal.Value).ToString("D"),
        CosmicQueryScalarKind.UtcDateTime => NeoCqlDate.Literal((DateTime)literal.Value),
        _ => throw new NotSupportedException("Neo4j CQL literal domain is unsupported.") };
    private static object Literal(CosmicQueryLiteral literal, Type declared)
        => (Nullable.GetUnderlyingType(declared) ?? declared) == typeof(ulong)
            ? NeoCqlUInt64.Literal(literal.Value)
            : (Nullable.GetUnderlyingType(declared) ?? declared) == typeof(decimal)
                ? NeoCqlDecimal.Literal(literal.Value) : Literal(literal);
    private static string Total(string predicate) => "coalesce((" + predicate + "),false)";

    internal IReadOnlyList<(string Expression,bool Descending)> TranslateOrdering(IReadOnlyList<CosmicQueryOrdering> orderings)
    {
        var keys=new List<(string,bool)>();
        foreach(var ordering in orderings)
        {
            var operand=Operand(ordering.Path);
            var rank=ordering.Path.IsMetadata
                ? "CASE WHEN "+ProjectionFor(ordering.Path)+"["+Bind(NeoCqlProjection.PathKey(ordering.Path.Segments)+"_kind")+"] IS NULL THEN 0 WHEN "+operand.Null+
                    " THEN 1 WHEN "+operand.Guard+" THEN 2 ELSE 3 END"
                : "CASE WHEN "+operand.Null+" THEN 1 ELSE 2 END";
            keys.Add((rank,ordering.Descending));
            keys.Add(("CASE WHEN "+operand.Guard+" THEN "+operand.Value+" ELSE null END",ordering.Descending));
        }
        return keys;
    }

    internal string Translate(CosmicQueryPredicate predicate)
    {
        switch (predicate)
        {
            case CosmicQueryAnyAncestor ancestor:
                return TranslateAncestor(ancestor);
            case CosmicQueryAnyDescendant descendant:
                HasRelationship = true;
                return TranslateDescendant(descendant);
            case CosmicQueryChildAggregate aggregate:
                HasRelationship = true;
                return TranslateChildAggregate(aggregate);
            case CosmicQueryAnyChild child:
            {
                HasRelationship = true;
                if (CosmicScalarCapabilities.HasAllDescendants(new[] { child.Predicate })) return TranslateProtectedChild(child);
                var suffix=_relationshipDepth.ToString(CultureInfo.InvariantCulture)+"_"+Parameters.Count.ToString(CultureInfo.InvariantCulture);
                var node="rh"+suffix;var projection="rp"+suffix;
                var inner=new NeoCqlTranslator(node,projection,Parameters,_access,_relationshipDepth+1);
                var visibility="true";
                if(_access!=null)
                {
                    var secured=CosmicQuery<Core.Holons.Holon>.Create().WithReadAccess(_access);
                    if(secured.IsError)throw new NotSupportedException(secured.Message);
                    visibility=inner.Translate(secured.Result.Predicates.Single());
                }
                var match=inner.Translate(child.Predicate);
                return "EXISTS { MATCH ("+_node+")-[:HAS_CHILD]->("+node+":Holon)-["+projection+":HAS_CQL_PROJECTION]->("+node+") "
                    + "WHERE " + ChildScopeCondition(node, projection, visibility) + " AND (" + match + ") }";
            }
            case CosmicQueryBoolean constant: return constant.Value ? "true" : "false";
            case CosmicQueryLogical logical:
                return "(" + Translate(logical.Left) + (logical.IsAnd ? " AND " : " OR ") + Translate(logical.Right) + ")";
            case CosmicQueryNot not: return "(NOT " + Translate(not.Operand) + ")";
            case CosmicQueryFieldComparison fields:
                var left = Operand(fields.Left); var right = Operand(fields.Right);
                var leftValid = NullablePath(fields.Left) ? "(" + left.Guard + " OR " + left.Null + ")" : left.Guard;
                var rightValid = NullablePath(fields.Right) ? "(" + right.Guard + " OR " + right.Null + ")" : right.Guard;
                string fieldTest;
                if (fields.Operator == CosmicQueryComparisonOperator.Equal || fields.Operator == CosmicQueryComparisonOperator.NotEqual)
                {
                    var equal = "(" + Total(left.Null + " AND " + right.Null) + " OR "
                        + Total(left.Value + "=" + right.Value) + ")";
                    fieldTest = fields.Operator == CosmicQueryComparisonOperator.Equal ? equal : "NOT " + equal;
                }
                else fieldTest = Total(left.Value + Symbol(fields.Operator) + right.Value);
                return Total(leftValid + " AND " + rightValid + " AND (" + fieldTest + ")");
            case CosmicQueryGeoDistance geo:
            {
                // O16: haversine great-circle distance in Cypher.
                var latitude = Operand(geo.Latitude); var longitude = Operand(geo.Longitude);
                var lat = "radians(toFloat(" + latitude.Value + "))"; var lon = "radians(toFloat(" + longitude.Value + "))";
                var cLat = "radians(" + Bind(geo.CentreLatitude) + ")"; var cLon = "radians(" + Bind(geo.CentreLongitude) + ")";
                var hav = "(sin((" + lat + "-" + cLat + ")/2)^2+cos(" + lat + ")*cos(" + cLat + ")*sin((" + lon + "-" + cLon + ")/2)^2)";
                var distance = "(2*" + Bind(CosmicQueryGeoDistance.EarthRadiusKilometres) + "*asin(sqrt(CASE WHEN " + hav + ">1.0 THEN 1.0 ELSE " + hav + " END)))";
                return Total(latitude.Guard + " AND " + longitude.Guard + " AND coalesce(" + distance + " <= " + Bind(geo.Kilometres) + ",false)");
            }
            case CosmicQueryFunctionComparison userFunction:
                // Q56: the registered Cypher template; literals are parameters.
                if (userFunction.Function.CypherTemplate == null)
                    throw new NotSupportedException("CQL_CAPABILITY_UNSUPPORTED: the user-defined function has no Cypher translation.");
                var functionSource = Operand(userFunction.Path);
                return Total(functionSource.Guard + " AND coalesce((" + CosmicQueryFunction.Substitute(userFunction.Function.CypherTemplate, functionSource.Value,
                    index => Bind(userFunction.Arguments[index])) + ")" + Symbol(userFunction.Operator) + Bind(userFunction.Value) + ",false)");
            case CosmicQueryFullText fullText:
                var words = Operand(fullText.Path);
                // O16: Java regex full match; each term is a whole word of letter/digit runs, case-insensitive.
                return Total(words.Guard + " AND " + string.Join(" AND ", fullText.Terms.Select(term =>
                    words.Value + " =~ " + Bind("(?isu)(?:.*[^\\p{L}\\p{Nd}])?" + term + "(?:[^\\p{L}\\p{Nd}].*)?"))));
            case CosmicQueryStringTransform transform:
                var source = Operand(transform.Path);
                var changed = transform.Kind == CosmicQueryStringTransformKind.Replace
                    ? "replace(" + source.Value + "," + Bind(transform.First) + "," + Bind(transform.Second) + ")"
                    : "btrim(" + source.Value + "," + Bind(transform.First) + ")";
                return Total(source.Guard + " AND " + changed + (transform.Equal ? " = " : " <> ") + Bind(transform.Value));
            case CosmicQueryMetadataContains contains:
                var arrayKey = NeoCqlProjection.PathKey(contains.Segments);
                return "(coalesce(" + _projection + "[" + Bind(arrayKey + "_kind") + "]='array' AND " + Bind(contains.Element)
                    + " IN " + _projection + "[" + Bind(arrayKey + "_strings") + "],false))";
            case CosmicQueryMetadataTest test:
                var kind = _projection+"[" + Bind(NeoCqlProjection.PathKey(test.Segments) + "_kind") + "]";
                return test.Kind == CosmicQueryMetadataTestKind.Exists ? "(" + kind + " IS NOT NULL)" : Total(kind + "='null'");
            case CosmicQueryComparison comparison:
                var operand = Operand(comparison.Path);
                if (comparison.Literal.Kind == CosmicQueryScalarKind.Null)
                {
                    if (!NullablePath(comparison.Path)) throw new NotSupportedException("Nonnullable CQL path cannot compare with null.");
                    return comparison.Operator switch {
                        CosmicQueryComparisonOperator.Equal => Total(operand.Null),
                        CosmicQueryComparisonOperator.NotEqual => Total(operand.Guard + " AND NOT (" + operand.Null + ")"),
                        _ => throw new NotSupportedException("CQL null ordering is unsupported.") };
                }
                var compared = operand.Guard + " AND " + operand.Value + Symbol(comparison.Operator) + Bind(Literal(comparison.Literal, comparison.Path.ValueType));
                if (comparison.Operator == CosmicQueryComparisonOperator.NotEqual && NullablePath(comparison.Path))
                    compared = "(" + compared + ") OR (" + operand.Null + ")";
                return Total(compared);
            case CosmicQueryStringLength length:
                var lengthText = Operand(length.Path);
                var supplementary = Bind(@"[\x{10000}-\x{10FFFF}]");
                var units = Utf16LengthUnits(lengthText.Value, supplementary);
                return Total("CASE WHEN " + lengthText.Guard + " THEN " + units
                    + Symbol(length.Operator) + Bind(length.Value) + " ELSE false END");
            case CosmicQueryLike like:
                var likeText = Operand(like.Path);
                return Total(likeText.Guard + " AND " + likeText.Value
                    + " =~ " + Bind(like.Parsed.ToAnchoredNativeRegex()));
            case CosmicQueryStringMatch match:
                var text = Operand(match.Path);
                var operation = match.Operator switch {
                    CosmicQueryStringOperator.Contains => " CONTAINS ", CosmicQueryStringOperator.StartsWith => " STARTS WITH ",
                    CosmicQueryStringOperator.EndsWith => " ENDS WITH ", _ => throw new NotSupportedException("Unknown CQL string operation.") };
                return Total(text.Guard + " AND " + text.Value + operation + Bind(match.Value));
            case CosmicQueryMembership membership:
                var member = Operand(membership.Path);
                var values = membership.Values.Where(value => value.Kind != CosmicQueryScalarKind.Null).Select(value => Literal(value, membership.Path.ValueType)).ToArray();
                var included = member.Guard + " AND " + member.Value + " IN " + Bind(values);
                if (NullablePath(membership.Path) && membership.Values.Any(value => value.Kind == CosmicQueryScalarKind.Null))
                    included = "(" + included + ") OR (" + member.Null + ")";
                return Total(included);
            default: throw new NotSupportedException("Neo4j CQL predicate has no admitted native translation.");
        }
    }
    private string ChildScopeCondition(string node, string projection, string visibility)
        => projection + ".SchemaVersion=" + NeoCqlProjection.SchemaVersion.ToString(CultureInfo.InvariantCulture)
            + " AND " + projection + ".f_Id=toLower(" + node + ".Id) AND " + projection + ".f_Id<>" + _projection + ".f_Id"
            + " AND " + projection + ".f_ParentHolonId=" + _projection + ".f_Id"
            + " AND coalesce(" + projection + ".ProviderRevisionId,'')=coalesce(" + node + ".ProviderRevisionId,'')"
            + " AND (NOT " + _projection + ".f_HasChildManifest OR " + projection + ".f_Id IN " + _projection + ".f_ChildIds)"
            + " AND (" + visibility + ")";


    internal static string Utf16LengthUnits(string value, string supplementaryParameter) =>
        "reduce(cqlUnits = 0, cqlCharacter IN split(" + value
                    + ", '') | cqlUnits + CASE WHEN cqlCharacter = '' THEN 0 WHEN cqlCharacter =~ "
                    + supplementaryParameter + " THEN 2 ELSE 1 END)";
}
