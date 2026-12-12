using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Data.Sqlite;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage.UnitTests;

/// <summary>Runs the compiled SQL on the real SQLite engine (the engine under Turso, D1 and edge SQLite) over rows
/// serialized exactly as TursoOASIS stores them (camelCase, nulls omitted).</summary>
[TestClass]
public class SqliteDialectCqlCompilerTests
{
    private static readonly JsonSerializerOptions Stored = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };
    private static string Camel(string name) => JsonNamingPolicy.CamelCase.ConvertName(name);

    [TestMethod]
    public void ComparisonsStringOperatorsNotTypedMetadataAndOrderingRunOnSqlite()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        using (var create = db.CreateCommand())
        {
            create.CommandText = "CREATE TABLE oasis_holons (id TEXT PRIMARY KEY, parent_holon_id TEXT, holon_type INTEGER DEFAULT 0, is_deleted INTEGER DEFAULT 0, data_json TEXT)";
            create.ExecuteNonQuery();
        }
        var actor = Guid.NewGuid();
        var names = new[] { "Apple", "Banana", "Cherry", "apple", "Damson" };
        var ids = new Guid[names.Length];
        for (var index = 0; index < names.Length; index++)
        {
            var metadata = new Dictionary<string, object> { ["rank"] = (long)(index * 10), ["ripe"] = index % 2 == 0, ["tag"] = "t" + index };
            if (index == 4) metadata["rank"] = 2.5; // a double never matches a long path
            ids[index] = Guid.NewGuid();
            var holon = new Holon { Id = ids[index], Name = names[index], Description = index == 2 ? null! : "fruit " + index, MetaData = metadata, CreatedByAvatarId = actor };
            using var insert = db.CreateCommand();
            insert.CommandText = "INSERT INTO oasis_holons(id,is_deleted,data_json) VALUES($id,0,$json)";
            insert.Parameters.AddWithValue("$id", ids[index].ToString("D"));
            insert.Parameters.AddWithValue("$json", JsonSerializer.Serialize(holon, Stored));
            insert.ExecuteNonQuery();
        }

        CosmicQuery<Holon> Query() => CosmicQuery<Holon>.Create(CosmicQueryScope.Named(ProviderType.TursoOASIS).Result)
            .WithReadAccess(CosmicQueryReadAccess.AuthoritativeRecords(actor, ProviderType.TursoOASIS, ids).Result).Result;
        string[] Run(OASISResult<CosmicQuery<Holon>> query)
        {
            Assert.IsFalse(query.IsError, query.Message);
            var compiled = SqliteDialectCqlCompiler.Compile(query.Result, ProviderType.TursoOASIS, Camel);
            Assert.IsFalse(compiled.IsError, compiled.Message);
            using var select = db.CreateCommand();
            select.CommandText = compiled.Result.Sql;
            for (var i = 0; i < compiled.Result.Arguments.Count; i++)
            {
                var argument = compiled.Result.Arguments[i];
                select.Parameters.AddWithValue("?" + (i + 1), argument.Type == "integer" ? long.Parse(argument.Value) : argument.Value);
            }
            var names = new List<string>();
            using var reader = select.ExecuteReader();
            while (reader.Read()) names.Add(JsonSerializer.Deserialize<Holon>(reader.GetString(1), Stored)!.Name);
            return names.ToArray();
        }
        void Set(OASISResult<CosmicQuery<Holon>> query, params string[] expected) { var actual = Run(query); CollectionAssert.AreEquivalent(expected, actual, "Actual: " + string.Join(",", actual)); }
        void Ordered(OASISResult<CosmicQuery<Holon>> query, params string[] expected) { var actual = Run(query); CollectionAssert.AreEqual(expected, actual, "Actual: " + string.Join(",", actual)); }

        Set(Query().Where(h => h.Name != "Apple"), "Banana", "Cherry", "apple", "Damson");
        Set(Query().Where(h => h.Name.StartsWith("Ap", StringComparison.Ordinal)), "Apple");
        Set(Query().Where(h => h.Name.EndsWith("an", StringComparison.Ordinal)), Array.Empty<string>());
        Set(Query().Where(h => h.Name.EndsWith("na", StringComparison.Ordinal)), "Banana");
        Set(Query().Where(h => !(h.Name == "Apple" || h.Name == "Banana")), "Cherry", "apple", "Damson");
        Set(Query().Where(h => h.Description != "fruit 0"), "Banana", "Cherry", "apple", "Damson");
        Set(Query().Where(h => !h.Description.Contains("fruit")), "Cherry");
        Set(Query().Where(h => CosmicQueryMetadata.Value<long>(h, "rank") >= 20), "Cherry", "apple");
        Set(Query().Where(h => CosmicQueryMetadata.Value<long>(h, "rank") != 0), "Banana", "Cherry", "apple");
        Set(Query().Where(h => CosmicQueryMetadata.Value<bool>(h, "ripe") == true), "Apple", "Cherry", "Damson");
        Set(Query().Where(h => CosmicQueryMetadata.Value<string>(h, "tag").StartsWith("t1", StringComparison.Ordinal)), "Banana");
        var firstId = ids[0];
        Set(Query().Where(h => h.Id != firstId), "Banana", "Cherry", "apple", "Damson");
        Ordered(Query().OrderBy(h => h.Name), "Apple", "Banana", "Cherry", "Damson", "apple");
        Ordered(Query().OrderByDescending(h => h.Name), "apple", "Damson", "Cherry", "Banana", "Apple");
        Ordered(Query().OrderBy(h => h.Description).Result.ThenBy(h => h.Name), "Cherry", "Apple", "Banana", "apple", "Damson");
        Ordered(Query().OrderBy(h => h.Name).Result.Skip(1).Result.Take(2), "Banana", "Cherry");
    }
}
