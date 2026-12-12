using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace NextGenSoftware.OASIS.API.Providers.PolygonIDOASIS.UnitTests;

[TestClass]
public class PolygonIdAccountTests
{
    [TestMethod]
    public async Task CreateAndRestoreFollowBip44()
    {
        var provider = new PolygonIDOASIS();
        // Foundry/anvil's published test mnemonic: account 0 is 0xf39F...2266.
        var restored = await provider.RestoreAccountAsync("test test test test test test test test test test test junk");
        Assert.IsFalse(restored.IsError, restored.Message);
        Assert.AreEqual("0xf39Fd6e51aad88F6F4ce6aB8827279cffFb92266", restored.Result.PublicKey);

        var created = await provider.CreateAccountAsync();
        Assert.IsFalse(created.IsError, created.Message);
        Assert.AreEqual(12, created.Result.SeedPhrase.Split(' ').Length);
        Assert.AreEqual(created.Result.PublicKey, (await provider.RestoreAccountAsync(created.Result.SeedPhrase)).Result.PublicKey);
        Assert.IsTrue((await provider.RestoreAccountAsync("not a seed phrase")).IsError);
    }
}
