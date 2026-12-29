using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using Npgsql;

namespace NextGenSoftware.OASIS.API.Providers.PostgreSQLOASIS.IntegrationTests;

[TestClass]
public class PostgreSqlMetadataIndexNativeTests
{
    private const string Index = "ix_oasis_holons_metadata_tokens";

    [TestMethod]
    public async Task MetadataIndexIsBuiltOverExistingDataRepairedWhenInvalidAndUsedByTheLookup()
    {
        var connectionString = Environment.GetEnvironmentVariable("POSTGRESQLOASIS_CONNECTIONSTRING");
        Assert.IsFalse(string.IsNullOrWhiteSpace(connectionString), "POSTGRESQLOASIS_CONNECTIONSTRING is required.");
        var provider = PostgreSQLOASISTestFactory.Create();
        var activated = await provider.ActivateProviderAsync();
        Assert.IsFalse(activated.IsError, activated.Message);
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();

        // Rows written before the index exists, including values longer than a GIN key and text jsonb cannot hold.
        await Execute(connection, $"DROP INDEX {Index}");
        var marker = Guid.NewGuid().ToString("N");
        var longValue = string.Concat(Enumerable.Range(0, 2000).Select(_ => Guid.NewGuid().ToString("N")));
        Holon Make(string name, object value) => new()
        {
            Id = Guid.NewGuid(), Name = name,
            MetaData = new Dictionary<string, object> { ["marker"] = marker, ["value"] = value }
        };
        var holons = new[] { Make("plain", "a b\\c\"d"), Make("long", longValue), Make("number", 7), Make("nul", "x\0y") };
        foreach (var holon in holons)
        {
            var saved = await provider.SaveHolonAsync(holon, saveChildren: false);
            Assert.IsFalse(saved.IsError, saved.Message);
        }

        async Task AssertFinds(Holon expected, string value)
        {
            var found = await provider.LoadHolonsByMetaDataAsync(new Dictionary<string, string> { ["marker"] = marker, ["value"] = value },
                MetaKeyValuePairMatchMode.All, loadChildren: false);
            Assert.IsFalse(found.IsError, found.Message);
            Assert.AreEqual(expected.Id, found.Result.Single().Id);
        }

        activated = await provider.ActivateProviderAsync();
        Assert.IsFalse(activated.IsError, activated.Message);
        await Execute(connection, $"UPDATE pg_index SET indisvalid = false WHERE indexrelid = to_regclass('{Index}')");
        activated = await provider.ActivateProviderAsync();
        Assert.IsFalse(activated.IsError, activated.Message);
        await using (var valid = new NpgsqlCommand($"SELECT indisvalid FROM pg_index WHERE indexrelid = to_regclass('{Index}')", connection))
            Assert.AreEqual(true, await valid.ExecuteScalarAsync());

        await AssertFinds(holons[0], "a b\\c\"d");
        await AssertFinds(holons[1], longValue);
        await AssertFinds(holons[2], "7");
        await AssertFinds(holons[3], "x\0y");

        // A sequential scan is disabled so the small test table still shows whether the index can serve the query.
        await Execute(connection, "ANALYZE oasis_holons");
        await Execute(connection, "SET enable_seqscan = off");
        foreach (var mode in new[] { MetaKeyValuePairMatchMode.All, MetaKeyValuePairMatchMode.Any })
        {
            var (condition, parameters) = PostgreSQLOASIS.MetadataTokenCondition(
                new Dictionary<string, string> { ["marker"] = marker, ["value"] = "7" }, mode);
            await using var explain = new NpgsqlCommand($"EXPLAIN SELECT id,data_json FROM oasis_holons WHERE is_deleted=FALSE AND {condition}", connection);
            foreach (var parameter in parameters) explain.Parameters.AddWithValue(parameter.Key, parameter.Value);
            var plan = new List<string>();
            await using (var reader = await explain.ExecuteReaderAsync())
                while (await reader.ReadAsync()) plan.Add(reader.GetString(0));
            StringAssert.Contains(string.Join("\n", plan), $"Bitmap Index Scan on {Index}");
        }

        foreach (var holon in holons)
            await provider.DeleteHolonAsync(holon.Id);
    }

    private static async Task Execute(NpgsqlConnection connection, string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }
}
