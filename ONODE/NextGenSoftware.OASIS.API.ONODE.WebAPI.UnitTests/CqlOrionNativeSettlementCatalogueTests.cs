using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using NextGenSoftware.OASIS.API.Core.Enums;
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

        var source = ReviewedNativeCatalogueQuerySource.OrionSettlements(configuration,
            Environment.GetEnvironmentVariable("OASIS_BLOCKSCOUT_API_KEY")
                ?? throw new InvalidOperationException("NOT RUN: set OASIS_BLOCKSCOUT_API_KEY."));
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        var activation = await source.ActivateQuerySourceAsync(deadline.Token);
        Assert.True(activation.Result && !activation.IsError, activation.ErrorCode);

        await ReviewedNativeCatalogueCqlProbe.AssertExactRowsAsync(source, provider, owner, expected.Keys.ToArray(), row =>
        {
            var receipt = expected[row.Id];
            Assert.Equal(receipt.GetProperty("transactionHash").GetString(), row.MetaData["OrionTransactionHash"]?.ToString());
            Assert.Equal(receipt.GetProperty("blockHash").GetString(), row.MetaData["OrionBlockHash"]?.ToString());
            Assert.Equal(receipt.GetProperty("blockNumber").GetInt64(), Convert.ToInt64(row.MetaData["OrionBlockNumber"], CultureInfo.InvariantCulture));
            Assert.Equal(receipt.GetProperty("logIndex").GetInt64(), Convert.ToInt64(row.MetaData["OrionLogIndex"], CultureInfo.InvariantCulture));
        }, deadline.Token);
    }

    private static Guid SettlementId(string transactionHash, int logIndex)
    {
        var input = FormattableString.Invariant($"orion-ethereum-trades:{transactionHash}:{logIndex}");
        return Guid.ParseExact(Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(input)).AsSpan(0, 16)), "N");
    }
}
