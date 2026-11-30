using System;
using MongoDB.Bson;
using NextGenSoftware.OASIS.API.Core.Queries;

namespace NextGenSoftware.OASIS.API.Providers.MongoDBOASIS;

internal sealed partial class MongoCqlTranslator
{
    // Preserve the existing typed projection cell contract: 0 missing, 1 null,
    // 2 admitted native scalar, 3 invalid. Only the chosen branch is evaluated.
    private static BsonValue TypedExpressionCell(CosmicScalarExpression expression, string prefix)
    {
        if (expression == null) throw new ArgumentNullException(nameof(expression));
        switch (expression.Kind)
        {
            case CosmicScalarExpressionKind.Path:
                return ProjectionCell(expression.Path, prefix + "path");
            case CosmicScalarExpressionKind.Literal:
                return new BsonDocument {
                    { "s", Literal(expression.Literal.Kind == CosmicQueryScalarKind.Null ? 1 : 2) },
                    { "v", Constant(expression.Literal) }
                };
            case CosmicScalarExpressionKind.NullableLift:
                return TypedExpressionCell(expression.Operand, prefix + "lift");
            case CosmicScalarExpressionKind.Coalesce:
            {
                var name = prefix + "coalesced";
                return SingleLet(name, TypedExpressionCell(expression.Left, prefix + "left"),
                    Choose(Op("$lte", "$$" + name + ".s", Literal(1)),
                        TypedExpressionCell(expression.Right, prefix + "right"), "$$" + name));
            }
            case CosmicScalarExpressionKind.Conditional:
            {
                var valid = new BsonArray();
                for (var index = 0; index < expression.ConditionPaths.Count; index++)
                {
                    var path = expression.ConditionPaths[index];
                    var name = prefix + "condition" + index;
                    var state = "$$" + name + ".s";
                    var acceptsNull = !path.ValueType.IsValueType || Nullable.GetUnderlyingType(path.ValueType) != null;
                    valid.Add(SingleLet(name, ProjectionCell(path, name + "path"),
                        acceptsNull ? Op("$in", state, new BsonArray { Literal(0), Literal(1), Literal(2) })
                            : Op("$eq", state, Literal(2))));
                }
                // The immutable Core grammar admits only root-local predicates;
                // reuse its normal native compiler, never a managed evaluator.
                var predicate = new MongoCqlTranslator().Translate(expression.Condition, 0);
                var selected = Choose(predicate,
                    TypedExpressionCell(expression.WhenTrue, prefix + "yes"),
                    TypedExpressionCell(expression.WhenFalse, prefix + "no"));
                var invalid = new BsonDocument { { "s", Literal(3) }, { "v", Literal(BsonNull.Value) } };
                return valid.Count == 0 ? selected : Choose(new BsonDocument("$and", valid), selected, invalid);
            }
            default:
                throw new NotSupportedException("The typed scalar expression has no MongoDB native renderer.");
        }
    }
}
