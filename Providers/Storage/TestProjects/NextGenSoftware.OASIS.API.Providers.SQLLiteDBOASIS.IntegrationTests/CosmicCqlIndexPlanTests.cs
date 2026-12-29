using FluentAssertions;
using Microsoft.Data.Sqlite;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Queries;
using Xunit;
using Xunit.Abstractions;

namespace NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS.IntegrationTests;

/// <summary>Asks SQLite for the plan of the exact SQL each CQL query compiles to: the holon table must be searched
/// through an index, never scanned.</summary>
public sealed class CosmicCqlIndexPlanTests
{
    private readonly ITestOutputHelper _output;
    public CosmicCqlIndexPlanTests(ITestOutputHelper output) => _output = output;

    [Fact]
    public async Task CqlQueriesSearchTheHolonTableThroughAnIndex()
    {
        var path = Path.Combine(Path.GetTempPath(), "oasis-cql-plan-" + Guid.NewGuid().ToString("N") + ".db");
        var connectionString = $"Data Source={path};Pooling=False";
        try
        {
            using var provider = new SQLLiteDBOASIS(connectionString);
            (await provider.ActivateProviderAsync()).IsError.Should().BeFalse();
            var owner = Guid.NewGuid();
            async Task<Holon> Save(Holon holon)
            {
                var saved = await provider.SaveHolonAsync(holon, saveChildren: false);
                saved.IsError.Should().BeFalse(saved.Message);
                return holon;
            }
            for (var index = 0; index < 50; index++)
                await Save(new Holon { Id = Guid.NewGuid(), Name = "noise", ParentHolonId = Guid.NewGuid(), CreatedByAvatarId = Guid.NewGuid() });
            var parent = await Save(new Holon { Id = Guid.NewGuid(), Name = "parent", HolonType = HolonType.Mission, CreatedByAvatarId = owner });
            var child = await Save(new Holon { Id = Guid.NewGuid(), Name = "child", HolonType = HolonType.Quest, ParentHolonId = parent.Id, CreatedByAvatarId = owner });
            var parentId = parent.Id;

            async Task Check(string name, Common.OASISResult<CosmicQuery<Holon>> built, params Guid[] expected)
            {
                built.IsError.Should().BeFalse(built.Message);
                var plan = CosmicQueryPlanner.Plan(built.Result, ProviderType.SQLLiteDBOASIS,
                    new[] { new CosmicQueryTarget(ProviderType.SQLLiteDBOASIS, SQLLiteDBOASIS.CqlCapabilities) });
                plan.IsError.Should().BeFalse(plan.Message);
                var read = await provider.ExecuteCosmicQueryAsync(plan.Result);
                read.IsError.Should().BeFalse(read.Message + read.Exception);
                read.Result!.Select(row => row.Id).Should().BeEquivalentTo(expected, name);
                var explained = await provider.ExplainCosmicQueryAsync(plan.Result);
                explained.IsError.Should().BeFalse(explained.Message);
                using var connection = new SqliteConnection(connectionString);
                await connection.OpenAsync();
                // The provider registers these on its own connection; planning only needs them to exist.
                connection.CreateFunction<int, int>("cosmic_cql_traversal_guard", _ => 0);
                connection.CreateFunction<string, string, int>("cosmic_cql_membership_valid", (_, _) => 1);
                using var command = connection.CreateCommand();
                command.CommandText = "EXPLAIN QUERY PLAN " + explained.Result.CommandText;
                foreach (var parameter in explained.Result.ParameterNames) command.Parameters.AddWithValue(parameter, 1);
                var steps = new List<string>();
                using (var reader = await command.ExecuteReaderAsync())
                    while (await reader.ReadAsync()) steps.Add(reader.GetString(3));
                _output.WriteLine($"CQL_PLAN|SQLLiteDBOASIS|{name}|{string.Join(" / ", steps)}");
                steps.Should().Contain(step => step.Contains("USING INDEX IX_CqlHolon_", StringComparison.Ordinal), name);
                steps.Should().NotContain(step => step.StartsWith("SCAN Holon", StringComparison.Ordinal), name);
            }

            await Check("id", CosmicQuery<Holon>.Create().Where(h => h.Id == parentId), parent.Id);
            await Check("parent", CosmicQuery<Holon>.Create().Where(h => h.ParentHolonId == parentId), child.Id);
            await Check("owner", CosmicQuery<Holon>.Create().Where(h => h.CreatedByAvatarId == owner), parent.Id, child.Id);
            await Check("type", CosmicQuery<Holon>.Create().Where(h => h.HolonType == HolonType.Quest), child.Id);
            await Check("any child", CosmicQuery<Holon>.Create().Where(h => h.Id == parentId).Result
                .WhereAnyChild(c => c.HolonType == HolonType.Quest), parent.Id);
        }
        finally { File.Delete(path); }
    }
}
