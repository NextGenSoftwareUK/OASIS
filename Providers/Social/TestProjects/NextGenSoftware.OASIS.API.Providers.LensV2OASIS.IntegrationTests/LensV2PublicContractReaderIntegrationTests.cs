using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.Providers.LensV2OASIS;

namespace NextGenSoftware.OASIS.API.Providers.LensV2OASIS.IntegrationTests;

/// <summary>Reads the deployed Lens V2 contracts on Polygon through the public RPC. Read only, no key.
/// An unreachable endpoint fails the run.</summary>
[TestClass]
public sealed class LensV2PublicContractReaderIntegrationTests
{
    private const string Rpc = "https://tenderly.rpc.polygon.community";
    private static readonly string[] Contracts =
    {
        "0xdb46d1dc155634fbc732f92e853b10b288ad5a1d", // Hub
        "0xe7e7ead361f3aacd73a61a9bd6c10ca17f38e945", // Handles
        "0xd4f2f33680fccb36748fa9831851643781608844"  // Token Handle Registry
    };

    private static string Configuration(string rpcUrl, string[] addresses) => JsonSerializer.Serialize(
        new { schema = 1, rpcUrl, chainId = "0x89", addresses, sourceOwner = Guid.NewGuid() });

    private static HolonManager Manager()
    {
        var dna = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS { HyperDriveMode = HyperDriveModes.V2 } };
        return new HolonManager(null, dna, new ProviderManager(null, dna));
    }

    [TestMethod]
    public async Task QueryReturnsTheSelectedDeployedContracts()
    {
        using var source = LensV2PublicContractMetadataSource.FromJson(Configuration(Rpc, Contracts));
        var activation = await source.ActivateQuerySourceAsync(default);
        Assert.IsFalse(activation.IsError, activation.Message);

        var manager = Manager();
        var actor = Guid.NewGuid();
        var all = await CosmicCqlDemo.NativeKeySetWalkthrough.RunAsync(manager, source, Contracts, actor, TextWriter.Null);
        var one = await CosmicCqlDemo.NativeKeySetWalkthrough.RunAsync(manager, source, Contracts.Take(1), actor, TextWriter.Null);

        CollectionAssert.AreEquivalent(Contracts,
            all.Select(row => (string)row.MetaData[LensV2PublicContractMetadataSource.AddressMetadata]).ToArray());
        CollectionAssert.AreEquivalent(new[] { "Lens V2 Hub", "Lens V2 Handles", "Lens V2 Token Handle Registry" },
            all.Select(row => row.Name).ToArray());
        Assert.AreEqual(1, one.Count);
        Assert.AreEqual("Lens V2 Hub", one[0].Name);
    }

    [TestMethod]
    public void UnreviewedEndpointOrContractSetIsRefused()
    {
        Assert.ThrowsException<ArgumentException>(() =>
            LensV2PublicContractMetadataSource.FromJson(Configuration("https://polygon-rpc.com", Contracts)));
        Assert.ThrowsException<ArgumentException>(() =>
            LensV2PublicContractMetadataSource.FromJson(Configuration(Rpc, Contracts.Take(2).ToArray())));
    }
}
