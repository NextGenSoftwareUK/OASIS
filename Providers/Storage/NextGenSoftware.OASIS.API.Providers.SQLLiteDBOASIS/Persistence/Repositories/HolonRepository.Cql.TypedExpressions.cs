using System;
using System.Globalization;
using System.Linq;
using NextGenSoftware.OASIS.API.Core.Queries;

namespace NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS.Persistence.Repositories;

public partial class HolonRepository
{
    private sealed partial class CqlSqlTranslator
    {
        // Native cell state is0 missing,1 null,2 exact value,3 invalid. Branch selection owns
        // validation: an invalid value in an unselected CASE/COALESCE branch is not an input error.
        private (string State,string Value) TypedExpressionOperand(CosmicScalarExpression expression,string prefix,
            bool comparable=false,int depth=0)
        {
            var cell=TypedExpressionOperandCore(expression,prefix,comparable,depth);
            if((long)cell.State.Length+cell.Value.Length>262144)
                throw new CqlTranslationLimitException("Native typed scalar expression exceeds its 262144-character cell translation budget.");
            return cell;
        }

        private (string State,string Value) TypedExpressionOperandCore(CosmicScalarExpression expression,string prefix,
            bool comparable=false,int depth=0)
        {
            if(expression==null||depth>32)throw new NotSupportedException("A bounded captured scalar expression is required.");
            switch(expression.Kind)
            {
                case CosmicScalarExpressionKind.Path:
                    return ProjectionOperand(expression.Path,prefix,comparable);
                case CosmicScalarExpressionKind.Literal:
                    return expression.Literal.Kind==CosmicQueryScalarKind.Null
                        ?("1","NULL"):("2",Bind(TypedExpressionLiteral(expression)));
                case CosmicScalarExpressionKind.NullableLift:
                    return TypedExpressionOperand(expression.Operand,prefix+"n",comparable,depth+1);
                case CosmicScalarExpressionKind.Coalesce:
                {
                    var left=TypedExpressionOperand(expression.Left,prefix+"l",comparable,depth+1);
                    var right=TypedExpressionOperand(expression.Right,prefix+"r",comparable,depth+1);
                    return ("CASE WHEN ("+left.State+") IN (0,1) THEN ("+right.State+") ELSE ("+left.State+") END",
                        "CASE WHEN ("+left.State+") IN (0,1) THEN ("+right.Value+") WHEN ("+left.State+")=2 THEN ("+left.Value+") ELSE NULL END");
                }
                case CosmicScalarExpressionKind.Conditional:
                {
                    var yes=TypedExpressionOperand(expression.WhenTrue,prefix+"t",comparable,depth+1);
                    var no=TypedExpressionOperand(expression.WhenFalse,prefix+"f",comparable,depth+1);
                    var guards=expression.ConditionPaths.Select((path,index)=>
                    {
                        var cell=ProjectionOperand(path,prefix+"c"+index,comparable);
                        var optional=!path.ValueType.IsValueType||Nullable.GetUnderlyingType(path.ValueType)!=null;
                        return "("+cell.State+")"+(optional?" IN (0,1,2)":"=2");
                    }).ToArray();
                    var valid=guards.Length==0?"1":string.Join(" AND ",guards);
                    var predicate=Translate(expression.Condition);
                    return ("CASE WHEN ("+valid+") THEN CASE WHEN ("+predicate+") THEN ("+yes.State+") ELSE ("+no.State+") END ELSE 3 END",
                        "CASE WHEN ("+valid+") THEN CASE WHEN ("+predicate+") THEN ("+yes.Value+") ELSE ("+no.Value+") END ELSE NULL END");
                }
                default:throw new NotSupportedException("The scalar expression kind has no SQLite native cell renderer.");
            }
        }

        private static object TypedExpressionLiteral(CosmicScalarExpression expression)
        {
            var value=expression.Literal.Value;var type=Nullable.GetUnderlyingType(expression.ValueType)??expression.ValueType;
            // Match the existing path projection's value-cell representation, including exact
            // Decimal/UInt64/floating order keys. Never route precise literals through Double.
            if(type==typeof(decimal))return CosmicNumericScalarResults.DecimalOrderKey((decimal)value);
            if(type==typeof(ulong))return SqliteCqlUInt64.Literal(value);
            if(type==typeof(float))return CosmicFloatingScalarResults.SingleOrderKey(Convert.ToSingle(value,CultureInfo.InvariantCulture));
            if(type==typeof(double))return CosmicFloatingScalarResults.DoubleOrderKey((double)value);
            if(type==typeof(Guid))return ((Guid)value).ToString("D");
            if(type==typeof(DateTime))return SqliteCqlDate.Literal((DateTime)value);
            if(type==typeof(bool))return (bool)value?1L:0L;
            return value;
        }
    }
}
