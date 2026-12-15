using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Models.Data;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Cql;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

public sealed class CqlOrionNativeSettlementCatalogueTests
{
    [Fact]
    [Trait("Category", "RequiresSetting")]
    public async Task ActualOrionSettlementsReturnExactRowsThroughTypedCqlAndSql()
    {
        const ProviderType provider = ProviderType.OrionProtocolOASIS;
        var configuration = Environment.GetEnvironmentVariable("CQL_ORION_SETTLEMENTS_JSON")
            ?? throw new InvalidOperationException("The reviewed Orion settlement fixture is required.");
        using var fixture = JsonDocument.Parse(configuration);
        var owner = fixture.RootElement.GetProperty("sourceOwner").GetGuid();
        var expected = fixture.RootElement.GetProperty("events").EnumerateArray().ToDictionary(
            receipt => SettlementId(receipt.GetProperty("transactionHash").GetString()!, receipt.GetProperty("logIndex").GetInt32()));
        Assert.Equal(3, expected.Count);

        var source = ReviewedNativeCatalogueQuerySource.OrionSettlements(configuration);
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        var activation = await source.ActivateQuerySourceAsync(deadline.Token);
        Assert.True(activation.Result && !activation.IsError, activation.ErrorCode);

        var actor = Guid.NewGuid();
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        var ids = expected.Keys.ToArray();
        var rowsRequest = new
        {
            provider = provider.ToString(),
            orderBy = "None",
            take = 3,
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
            var response = await source.ExecuteCosmicQueryAsync(plan.Result, maximumResults: 3, cancellationToken: deadline.Token);

            Assert.False(response.IsError, response.ErrorCode);
            Assert.Equal(ids.Order(), response.Result.Select(row => row.Id).Order());
            Assert.All(response.Result, row =>
            {
                var receipt = expected[row.Id];
                Assert.True(row.IsPublic);
                Assert.Equal(owner, row.CreatedByAvatarId);
                Assert.Equal(receipt.GetProperty("transactionHash").GetString(), row.MetaData["OrionTransactionHash"]?.ToString());
                Assert.Equal(receipt.GetProperty("blockHash").GetString(), row.MetaData["OrionBlockHash"]?.ToString());
                Assert.Equal(receipt.GetProperty("blockNumber").GetInt64(), Convert.ToInt64(row.MetaData["OrionBlockNumber"], CultureInfo.InvariantCulture));
                Assert.Equal(receipt.GetProperty("logIndex").GetInt64(), Convert.ToInt64(row.MetaData["OrionLogIndex"], CultureInfo.InvariantCulture));
            });
        }
    }

    private static Guid SettlementId(string transactionHash, int logIndex)
    {
        var input = FormattableString.Invariant($"orion-ethereum-trades:{transactionHash}:{logIndex}");
        return Guid.ParseExact(Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(input)).AsSpan(0, 16)), "N");
    }
}
