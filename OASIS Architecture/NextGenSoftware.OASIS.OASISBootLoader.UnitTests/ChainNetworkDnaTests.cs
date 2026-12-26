using Newtonsoft.Json;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.Providers.AptosOASIS;
using Xunit;

namespace NextGenSoftware.OASIS.OASISBootLoader.UnitTests;

/// <summary>
/// A chain provider connects only to the network its DNA names. When its block is empty, registration of that provider
/// fails with an error naming the missing keys, and other providers still register. Registration only constructs the
/// providers, so nothing here contacts a node.
/// </summary>
[Collection("BootLoader registration state")]
public sealed class ChainNetworkDnaTests
{
    private const string ConfiguredAptos =
        "\"AptosOASIS\":{\"RpcEndpoint\":\"http://127.0.0.1:9/aptos-fixture\",\"Network\":\"localnet\",\"ContractAddress\":\"0x1\"}";

    [Fact]
    public void BootingWithAnEmptyNearBlockFailsNearRegistrationAndNamesTheMissingKeys()
    {
        var dna = JsonConvert.DeserializeObject<OASISDNA>("{\"OASIS\":{\"StorageProviders\":{\"NEAROASIS\":{}}}}")!;

        var result = Register(ProviderType.NEAROASIS, dna);

        Assert.True(result.IsError, "An empty NEAR block must not register a provider on any network.");
        Assert.Null(result.Result);
        foreach (var key in new[] { "RpcEndpoint", "Network", "ChainId", "ContractAddress" })
            Assert.Contains($"OASIS.StorageProviders.NEAROASIS.{key}", result.Message);
    }

    [Theory]
    [InlineData(ProviderType.AptosOASIS, "AptosOASIS", "RpcEndpoint")]
    [InlineData(ProviderType.TRONOASIS, "TRONOASIS", "ChainId")]
    [InlineData(ProviderType.HashgraphOASIS, "HashgraphOASIS", "Network")]
    [InlineData(ProviderType.NEAROASIS, "NEAROASIS", "ContractAddress")]
    [InlineData(ProviderType.BaseOASIS, "BaseOASIS", "RpcEndpoint")]
    public void AnEmptyBlockNeverFallsBackToMainnet(ProviderType providerType, string block, string key)
    {
        var dna = JsonConvert.DeserializeObject<OASISDNA>($"{{\"OASIS\":{{\"StorageProviders\":{{\"{block}\":{{}}}}}}}}")!;

        var result = Register(providerType, dna);

        Assert.True(result.IsError, $"{block} with an empty block must not register.");
        Assert.Contains($"OASIS.StorageProviders.{block}.{key}", result.Message);
        Assert.Null(result.Result);
    }

    [Fact]
    public void AnAbsentBlockFailsWithTheSameClearError()
    {
        var dna = JsonConvert.DeserializeObject<OASISDNA>("{\"OASIS\":{\"StorageProviders\":{}}}")!;

        var result = Register(ProviderType.NEAROASIS, dna);

        Assert.True(result.IsError);
        Assert.Contains("OASIS.StorageProviders.NEAROASIS.RpcEndpoint", result.Message);
    }

    [Fact]
    public void AnotherProviderStillRegistersWhenNearIsNotConfigured()
    {
        var dna = JsonConvert.DeserializeObject<OASISDNA>($"{{\"OASIS\":{{\"StorageProviders\":{{\"NEAROASIS\":{{}},{ConfiguredAptos}}}}}}}")!;

        var near = Register(ProviderType.NEAROASIS, dna);
        var aptos = Register(ProviderType.AptosOASIS, dna);

        Assert.True(near.IsError);
        Assert.False(aptos.IsError, aptos.Message);
        Assert.IsType<AptosOASIS>(aptos.Result);
    }

    private static NextGenSoftware.OASIS.Common.OASISResult<NextGenSoftware.OASIS.API.Core.Interfaces.IOASISStorageProvider> Register(
        ProviderType providerType, OASISDNA dna)
    {
        var previous = OASISBootLoader.OASISDNA;
        try
        {
            OASISBootLoader.OASISDNA = dna;
            return OASISBootLoader.RegisterProviderInternal(providerType, forceRegister: true);
        }
        finally
        {
            if (ProviderManager.Instance.IsProviderRegistered(providerType))
                ProviderManager.Instance.UnRegisterProvider(providerType);
            OASISBootLoader.OASISDNA = previous;
        }
    }
}
