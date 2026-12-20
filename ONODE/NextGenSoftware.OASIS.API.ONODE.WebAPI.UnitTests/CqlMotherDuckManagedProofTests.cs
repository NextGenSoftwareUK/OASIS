using System.Text.Json;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Models.Data;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Cql;
using NextGenSoftware.OASIS.API.Providers.MotherDuckOASIS;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

public sealed class CqlMotherDuckManagedProofTests
{
    [Fact]
    public async Task OwnedReadScalingTokenReturnsExactRowsThroughTypedAndSqlCql()
    {
        Assert.Equal("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        var ids = JsonSerializer.Deserialize<Guid[]>(Required("OASIS_MOTHERDUCK_OWNED_KEYS"))!;
        Assert.Equal(3, ids.Distinct().Count());
        var owner = Guid.ParseExact(Required("OASIS_MOTHERDUCK_OWNED_OWNER"), "D");
        Assert.NotEqual(Guid.Empty, owner);
        const ProviderType provider = ProviderType.MotherDuckOASIS;
        var source = new MotherDuckQuerySource(Required("CQL_MOTHERDUCK_QUERY_DATABASE"),
            Required("CQL_MOTHERDUCK_QUERY_READER_TOKEN"), ids[0]);
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(4));

        var activation = await source.ActivateQuerySourceAsync(deadline.Token);
        Assert.False(activation.IsError, activation.ErrorCode);
        Assert.True(activation.Result);

        var actor = Guid.NewGuid();
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        var rowsRequest = new
        {
            provider = provider.ToString(), orderBy = "None", take = ids.Length, includeMetadata = true,
            filters = new[] { new { field = "Id", scalar = "Guid", @operator = "In", value = ids } }
        };
        var catalogue = JsonSerializer.Serialize(new[] { new
        {
            provider = provider.ToString(), available = true, queryOnly = true, federationAvailable = true,
            examples = new[] { new { id = "public-records", operation = "Rows", request = rowsRequest } }
        } }, options);
        var compiler = new CqlTextCompiler();
        var sql = compiler.ExampleTexts(catalogue)[$"{provider}/public-records"];
        var compiled = compiler.Compile(sql, sourcesJson: catalogue);
        Assert.Equal("data/query-cql", compiled.Path);
        Assert.True(compiler.MatchesPublicExample(compiled, catalogue, provider.ToString()));

        foreach (var request in new[] { JsonSerializer.SerializeToElement(rowsRequest, options), compiled.Body })
        {
            var typed = request.Deserialize<CqlV1Request>(options)!;
            var access = new CqlPublicReadCatalogue(provider, ids).Authorize(actor, provider);
            Assert.False(access.IsError, access.Message);
            var query = CqlV1Compiler.Compile(typed, actor, provider, access.Result);
            var plan = CosmicQueryPlanner.Plan(query, provider, new[] { new CosmicQueryTarget(provider, source.QueryCapabilities) });
            Assert.False(plan.IsError, plan.ErrorCode);
            var response = await source.ExecuteCosmicQueryAsync(plan.Result, ids.Length, deadline.Token);
            Assert.False(response.IsError, response.ErrorCode);
            Assert.Equal(ids.Order(), response.Result.Select(row => row.Id).Order());
            Assert.All(response.Result, row =>
            {
                Assert.True(row.IsPublic);
                Assert.Equal(owner, row.CreatedByAvatarId);
                Assert.Equal("Owned MotherDuck lesson " + (Array.IndexOf(ids, row.Id) + 1), row.Name);
            });
        }
    }

    private static string Required(string name) => Environment.GetEnvironmentVariable(name)
        ?? throw new InvalidOperationException(name + " is required for the owned managed fixture.");
}
