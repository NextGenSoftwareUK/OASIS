using System.Globalization;
using System.Text.Json;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Models.Data;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Cql;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

public sealed class CqlInfuraNativeCatalogueTests
{
    [Fact]
    [Trait("Category", "RequiresSetting")]
    public async Task FinalizedInfuraHeadersMatchInTypedCqlAndSql()
    {
        const ProviderType provider = ProviderType.InfuraOASIS;
        var providerName = provider.ToString();
        var project = Environment.GetEnvironmentVariable("OASIS_INFURA_COMMUNITY_PROJECT_ID")
            ?? throw new InvalidOperationException("The bounded Infura CI project is required.");
        var owner = Guid.NewGuid();
        var expected = new Dictionary<Guid, (long Height, string Hash)>
        {
            [Guid.ParseExact("b3fe255de78bf8e6a02b61623870a19a", "N")] = (19694600, "0x0e42ed6929ae5178e03ad73fec225dd0dceace864efda637a64b7d6074ab04bc"),
            [Guid.ParseExact("78a19798d5b4fb32500fe89632804507", "N")] = (24031164, "0xe52523d65054dcb0285fee8409e42de0dd8a237dce8689d2778ef3d84c309156"),
            [Guid.ParseExact("db4f01cfd5378bd1fbc98a632e7e4f7b", "N")] = (24031165, "0xf6a00ec06b11da4a8a449feb5ffa63b5511b42b391798a70a5c356ba8fb21168")
        };
        var source = new InfuraEthereumFinalizedBlockQuerySource(owner, project, null);
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        var activation = await source.ActivateQuerySourceAsync(deadline.Token);
        Assert.True(activation.Result && !activation.IsError, activation.ErrorCode);

        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        var request = new
        {
            provider = providerName, orderBy = "None", take = expected.Count, includeMetadata = true,
            filters = new[] { new { field = "Id", scalar = "Guid", @operator = "In", value = expected.Keys } }
        };
        var catalogue = JsonSerializer.Serialize(new[] { new
        {
            provider = providerName, available = true, queryOnly = true, federationAvailable = true,
            examples = new[] { new { id = "public-records", operation = "Rows", request } }
        } }, options);
        var compiler = new CqlTextCompiler();
        var sql = compiler.ExampleTexts(catalogue)[$"{providerName}/public-records"];
        var compiled = compiler.Compile(sql, sourcesJson: catalogue);
        Assert.Equal("data/query-cql", compiled.Path);
        Assert.True(compiler.MatchesPublicExample(compiled, catalogue, providerName));

        var actor = Guid.NewGuid();
        foreach (var body in new[] { JsonSerializer.SerializeToElement(request, options), compiled.Body })
        {
            var access = new CqlPublicReadCatalogue(provider, expected.Keys.ToArray()).Authorize(actor, provider);
            Assert.False(access.IsError, access.Message);
            var query = CqlV1Compiler.Compile(body.Deserialize<CqlV1Request>(options)!, actor, provider, access.Result);
            var plan = CosmicQueryPlanner.Plan(query, provider, new[] { new CosmicQueryTarget(provider, source.QueryCapabilities) });
            Assert.False(plan.IsError, $"{plan.ErrorCode}: {plan.Message}");
            var response = await source.ExecuteCosmicQueryAsync(plan.Result, maximumResults: expected.Count, cancellationToken: deadline.Token);
            Assert.False(response.IsError, response.ErrorCode);
            Assert.Equal(expected.Keys.Order(), response.Result.Select(row => row.Id).Order());
            Assert.All(response.Result, row =>
            {
                var header = expected[row.Id];
                Assert.Equal("Ethereum block " + header.Height.ToString(CultureInfo.InvariantCulture), row.Name);
                Assert.Equal(header.Hash, row.MetaData["EthereumBlockHash"]?.ToString());
                Assert.True(row.IsPublic);
                Assert.Equal(owner, row.CreatedByAvatarId);
            });
        }
    }
}
