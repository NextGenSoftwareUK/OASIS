using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Cql;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

public sealed class CqlZkSyncOsNativeValidatorCatalogueTests
{
    [Fact]
    [Trait("Category", "RequiresSetting")]
    public async Task OfficialValidatorsReturnExactRowsThroughTypedCqlAndSql()
    {
        Assert.Equal("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        const ProviderType provider = ProviderType.ZkSyncSSOOASIS;
        var configuration = Environment.GetEnvironmentVariable("CQL_ZKSYNC_OS_VALIDATORS_JSON")
            ?? throw new InvalidOperationException("The owned ZKsync OS validator deployment is required.");
        using var fixture = JsonDocument.Parse(configuration);
        var root = fixture.RootElement;
        Assert.Equal("http://127.0.0.1:3050", root.GetProperty("rpcUrl").GetString());
        Assert.Equal("6565", root.GetProperty("chainId").GetString());
        var owner = root.GetProperty("sourceOwner").GetGuid();
        var genesis = root.GetProperty("genesisHash").GetString();
        var expected = root.GetProperty("modules").EnumerateArray().ToDictionary(
            module => ValidatorId(genesis!, module.GetProperty("address").GetString()!));
        Assert.Equal(3, expected.Count);

        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        var previous = NativeConnectionGuard.AllowPrivateOverride;
        NativeConnectionGuard.AllowPrivateOverride = true;
        try
        {
            var source = ReviewedNativeCatalogueQuerySource.ZkSyncOs(configuration);
            var activation = await source.ActivateQuerySourceAsync(deadline.Token);
            Assert.True(activation.Result && !activation.IsError, activation.ErrorCode);
            await ReviewedNativeCatalogueCqlProbe.AssertExactRowsAsync(source, provider, owner, expected.Keys.ToArray(), row =>
            {
                var module = expected[row.Id];
                Assert.Equal(module.GetProperty("address").GetString(), row.MetaData["ZkSyncSsoContractAddress"]?.ToString());
                Assert.Equal(module.GetProperty("runtimeSha256").GetString(), row.MetaData["ZkSyncSsoBytecodeSha256"]?.ToString());
                Assert.Equal("6565", Convert.ToString(row.MetaData["ZkSyncSsoChainId"], CultureInfo.InvariantCulture));
                Assert.Equal("validator", row.MetaData["ZkSyncSsoModuleType"]?.ToString());
                Assert.Matches("^0x[0-9a-f]{64}$", row.MetaData["ZkSyncSsoFinalizedBlockHash"]?.ToString() ?? "");
            }, deadline.Token);
        }
        finally
        {
            NativeConnectionGuard.AllowPrivateOverride = previous;
        }
    }

    private static Guid ValidatorId(string genesis, string address)
    {
        var input = $"zksync-sso-finalized-validators:6565:{genesis}:{address}";
        return Guid.ParseExact(Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(input)).AsSpan(0, 16)), "N");
    }
}
