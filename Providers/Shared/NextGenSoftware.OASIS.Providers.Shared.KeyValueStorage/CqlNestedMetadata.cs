using System;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using NextGenSoftware.OASIS.API.Core.Queries;

namespace NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage
{
    /// <summary>MetaData scalars as nested {k, s|n|b} entries for search engines: one static mapping, typed values that
    /// never cross domains, and no field explosion from dynamic metadata names.</summary>
    public static class CqlNestedMetadata
    {
        public const string Field = "cqlMeta";

        public static object Mapping(int maximumTextLength) => new
        {
            type = "nested",
            dynamic = "strict",
            properties = new
            {
                k = new { type = "keyword" },
                s = new { type = "keyword", ignore_above = maximumTextLength },
                n = new { type = "long" },
                b = new { type = "boolean" }
            }
        };

        public static JsonArray Entries(string recordJson)
        {
            using var document = JsonDocument.Parse(recordJson);
            var entries = new JsonArray();
            foreach (var scalar in CqlMetadataScalars.Read(document.RootElement))
            {
                var entry = new JsonObject { ["k"] = CqlMetadataScalars.EncodePath(scalar.Path) };
                if (scalar.Value is string text) entry["s"] = text;
                else if (scalar.Value is long number) entry["n"] = number;
                else entry["b"] = (bool)scalar.Value;
                entries.Add(entry);
            }
            return entries;
        }

        /// <summary>Text the keyword field would not index, which a filter would silently miss.</summary>
        public static bool ExceedsIndexedText(string recordJson, int maximumTextLength)
        {
            using var document = JsonDocument.Parse(recordJson);
            return CqlMetadataScalars.Read(document.RootElement).Any(scalar => scalar.Value is string text && text.Length > maximumTextLength);
        }

        /// <summary>One entry with this path satisfying every clause.</summary>
        public static JsonObject Match(CosmicQueryPath path, params JsonNode[] clauses)
        {
            var filter = new JsonArray(new JsonObject { ["term"] = new JsonObject { [Field + ".k"] = CqlMetadataScalars.EncodePath(path.Segments) } });
            foreach (var clause in clauses) filter.Add(clause);
            return new JsonObject { ["nested"] = new JsonObject { ["path"] = Field, ["query"] = new JsonObject { ["bool"] = new JsonObject { ["filter"] = filter } } } };
        }

        private static JsonObject Not(JsonNode inner) => new JsonObject { ["bool"] = new JsonObject { ["must_not"] = new JsonArray(inner) } };

        /// <summary>Text inequality is the complement of equality. A missing or wrong-typed value matches no number or
        /// boolean comparison, including !=. Callers validate text literals.</summary>
        public static JsonObject Comparison(CosmicQueryPath path, CosmicQueryComparisonOperator operation, object literal)
        {
            var name = Field + (literal is string ? ".s" : literal is long ? ".n" : ".b");
            var value = literal is string text ? JsonValue.Create(text) : literal is long number ? (JsonNode)JsonValue.Create(number) : JsonValue.Create((bool)literal);
            if (operation == CosmicQueryComparisonOperator.Equal || operation == CosmicQueryComparisonOperator.NotEqual)
            {
                var term = new JsonObject { ["term"] = new JsonObject { [name] = value } };
                if (operation == CosmicQueryComparisonOperator.Equal) return Match(path, term);
                return literal is string ? Not(Match(path, term))
                    : Match(path, new JsonObject { ["exists"] = new JsonObject { ["field"] = name } }, Not(term));
            }
            var bound = operation == CosmicQueryComparisonOperator.GreaterThan ? "gt"
                : operation == CosmicQueryComparisonOperator.GreaterThanOrEqual ? "gte"
                : operation == CosmicQueryComparisonOperator.LessThan ? "lt" : "lte";
            return Match(path, new JsonObject { ["range"] = new JsonObject { [name] = new JsonObject { [bound] = value } } });
        }
    }
}
