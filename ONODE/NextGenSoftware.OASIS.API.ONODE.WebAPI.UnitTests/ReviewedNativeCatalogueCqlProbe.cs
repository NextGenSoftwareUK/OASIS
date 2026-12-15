using System.Text.Json;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Models.Data;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Cql;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

internal static class ReviewedNativeCatalogueCqlProbe
{
    internal static async Task AssertExactRowsAsync(ReviewedNativeCatalogueQuerySource source, ProviderType provider,
        Guid owner, Guid[] ids, Action<IHolon> assertMetadata, CancellationToken cancellationToken)
    {
        var actor = Guid.NewGuid();
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        var rowsRequest = new
        {
            provider = provider.ToString(),
            orderBy = "None",
            take = ids.Length,
            includeMetadata = true,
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
            Assert.False(plan.IsError, $"{plan.ErrorCode}: {plan.Message}");
            var response = await source.ExecuteCosmicQueryAsync(plan.Result, maximumResults: ids.Length, cancellationToken: cancellationToken);

            Assert.False(response.IsError, response.ErrorCode);
            Assert.Equal(ids.Order(), response.Result.Select(row => row.Id).Order());
            Assert.All(response.Result, row =>
            {
                Assert.True(row.IsPublic);
                Assert.Equal(owner, row.CreatedByAvatarId);
                assertMetadata(row);
            });
        }
    }
}
