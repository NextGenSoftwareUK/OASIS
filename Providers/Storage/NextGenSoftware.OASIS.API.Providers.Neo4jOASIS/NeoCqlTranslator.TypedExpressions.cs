using System;
using System.Linq;
using NextGenSoftware.OASIS.API.Core.Queries;

namespace NextGenSoftware.OASIS.API.Providers.Neo4jOASIS;

internal sealed partial class NeoCqlTranslator
{
    // Render exact state/value cells entirely inside Cypher. Only the selected branch
    // contributes its state; condition-path admission is local to this CASE node.
    private (string State,string Value) TranslateTypedExpression(CosmicScalarExpression expression,int depth=0)
    {
        var cell=TranslateTypedExpressionCore(expression,depth);
        if((long)cell.State.Length+cell.Value.Length>262144)
            throw new Neo4jOASIS.NeoCqlLimitException("Native typed scalar expression exceeds its 262144-character cell translation budget.");
        return cell;
    }

    private (string State,string Value) TranslateTypedExpressionCore(CosmicScalarExpression expression,int depth=0)
    {
        if(expression==null||depth>32)throw new NotSupportedException("A bounded captured scalar expression is required.");
        switch(expression.Kind)
        {
            case CosmicScalarExpressionKind.Path:
                return TranslateProjectionPath(expression.Path);
            case CosmicScalarExpressionKind.Literal:
                return expression.Literal.Kind==CosmicQueryScalarKind.Null
                    ?("1","null"):("2",Bind(Literal(expression.Literal,expression.ValueType)));
            case CosmicScalarExpressionKind.NullableLift:
                return TranslateTypedExpression(expression.Operand,depth+1);
            case CosmicScalarExpressionKind.Coalesce:
            {
                var left=TranslateTypedExpression(expression.Left,depth+1);
                var right=TranslateTypedExpression(expression.Right,depth+1);
                return ("CASE WHEN ("+left.State+") IN [0,1] THEN ("+right.State+") ELSE ("+left.State+") END",
                    "CASE WHEN ("+left.State+") IN [0,1] THEN ("+right.Value+") WHEN ("+left.State+")=2 THEN ("+left.Value+") ELSE null END");
            }
            case CosmicScalarExpressionKind.Conditional:
            {
                var yes=TranslateTypedExpression(expression.WhenTrue,depth+1);
                var no=TranslateTypedExpression(expression.WhenFalse,depth+1);
                var guards=expression.ConditionPaths.Select(path=>
                {
                    var cell=TranslateProjectionPath(path);
                    var optional=!path.ValueType.IsValueType||Nullable.GetUnderlyingType(path.ValueType)!=null;
                    return "("+cell.State+")"+(optional?" IN [0,1,2]":"=2");
                }).ToArray();
                var valid=guards.Length==0?"true":string.Join(" AND ",guards);
                var predicate=Translate(expression.Condition);
                return ("CASE WHEN ("+valid+") THEN CASE WHEN ("+predicate+") THEN ("+yes.State+") ELSE ("+no.State+") END ELSE 3 END",
                    "CASE WHEN ("+valid+") THEN CASE WHEN ("+predicate+") THEN ("+yes.Value+") ELSE ("+no.Value+") END ELSE null END");
            }
            default:throw new NotSupportedException("The scalar expression kind has no Neo4j native cell renderer.");
        }
    }
}
