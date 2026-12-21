using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;

namespace NextGenSoftware.OASIS.API.Providers.FarcasterOASIS.IntegrationTests;

/// <summary>Reads real mainnet data from a public Snapchain node.</summary>
[TestClass]
public class SnapchainProviderReadTests
{
    private static FarcasterOASIS Provider() => new(snapchainEndpoint: "https://haatz.quilibrium.com/");

    [TestMethod]
    public async Task LoadsTheRepliesToACastByItsProviderKey()
    {
        var replies = await Provider().LoadHolonsForParentAsync("3:0x950781f5e58c3b78b991967923770646a58d6f1b");
        Assert.IsFalse(replies.IsError, replies.Message);
        var reply = replies.Result.Single(x => (string)x.MetaData["CastHash"] == "0xdfed0b53761aef6705807bfcd461dbf3602f5155");
        Assert.AreEqual("4606", reply.MetaData["AuthorFid"]);
        Assert.AreEqual("4606:0xdfed0b53761aef6705807bfcd461dbf3602f5155", reply.ProviderUniqueStorageKey[ProviderType.FarcasterOASIS]);
    }

    [TestMethod]
    public async Task ExportsEveryCastOfAUserAcrossPages()
    {
        var casts = await Provider().ExportAllDataForAvatarByUsernameAsync("dwr");
        Assert.IsFalse(casts.IsError, casts.Message);
        Assert.IsTrue(casts.Result.Count() > 1000, "The author has more casts than one page holds.");
        Assert.IsTrue(casts.Result.All(x => (string)x.MetaData["AuthorFid"] == "3"));
    }

    [TestMethod]
    public async Task RefusesAParentKeyThatIsNotACast()
        => Assert.IsTrue((await Provider().LoadHolonsForParentAsync("not-a-cast")).IsError);
}
