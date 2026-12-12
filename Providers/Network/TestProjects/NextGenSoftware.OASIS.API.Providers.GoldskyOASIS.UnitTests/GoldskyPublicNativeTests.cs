using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PType = NextGenSoftware.OASIS.API.Core.Enums.ProviderType;

namespace NextGenSoftware.OASIS.API.Providers.GoldskyOASIS.UnitTests;

[TestClass]
public sealed class GoldskyPublicNativeTests
{
    // The retained catalogue is mandatory: a missing variable fails the test instead of skipping it.
    [TestMethod, TestCategory("NativeGoldskyPublic")]
    public async Task LivePublicSubgraphEntitiesRunIdentityLookupThreeAndTwo()
    {
        string path = Environment.GetEnvironmentVariable("COSMIC_GOLDSKY_PUBLIC_SOURCE")
            ?? throw new InvalidOperationException("Explicit retained catalogue required.");
        using var document = JsonDocument.Parse(await File.ReadAllTextAsync(path));
        var owner = document.RootElement.GetProperty("sourceOwner").GetGuid();
        // Delphi's public mainnet subgraph (published in the Gensyn Delphi SDK docs); indexed buys are immutable.
        var ids = new[]
        {
            "0x000fc0d0836e5ba196f6068daa29b5b3cc7aae74d9611e854a3cfb13a602d756-1",
            "0x0013012bf5f4b0e1250dc95aa7b16aed21af8dc2bcda458aac2ae5cd782f1126-0",
            "0x001659a0099678f1e596b01b30743f6aeb6387d3fbc2d2f4d0bc7d59a8c47aae-0"
        };
        using var source = new GoldskyPublicSubgraphSource(owner,
            new Uri("https://api.goldsky.com/api/public/project_cmnoqdag1obop01z3efnu8ssq/subgraphs/delphi-mainnet-autoset/1.0.0/gn"),
            "gatewayBuy", new[] { "block_number", "transactionHash_", "buyer" }, ids);
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        var activation = await source.ActivateQuerySourceAsync(deadline.Token);
        Assert.IsFalse(activation.IsError, activation.Message + " " + activation.Exception);
        var (full, subset) = await CosmicCqlDemo.NativeIdentityWalkthrough.RunAsync(source, PType.GoldskyOASIS, owner,
            ids.Select(source.LogicalId).ToArray(), Console.Out, deadline.Token);
        Assert.AreEqual(3, full.Count);
        Assert.AreEqual(2, subset.Count);
    }
}
