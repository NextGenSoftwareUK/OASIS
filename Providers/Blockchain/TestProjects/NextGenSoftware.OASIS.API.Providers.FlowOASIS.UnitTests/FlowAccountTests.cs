using System;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace NextGenSoftware.OASIS.API.Providers.FlowOASIS.UnitTests;

[TestClass]
public class FlowAccountTests
{
    // SLIP-0010 test vector 1 for nist256p1.
    [TestMethod]
    public void DerivationMatchesSlip10Vector()
    {
        var seed = Convert.FromHexString("000102030405060708090a0b0c0d0e0f");
        Assert.AreEqual("612091AAA12E22DD2ABEF664F8A01A82CAE99AD7441B7EF8110424915C268BC2", Convert.ToHexString(FlowHdKey.Derive(seed)));
        Assert.AreEqual("6939694369114C67917A182C59DDB8CAFC3004E63CA5D3B84403BA8613DEBC0C", Convert.ToHexString(FlowHdKey.Derive(seed, 0x80000000)));
    }

    [TestMethod]
    public async Task CreatedAccountRestoresFromItsSeedPhrase()
    {
        var provider = new FlowOASIS();
        var created = await provider.CreateAccountAsync();
        Assert.IsFalse(created.IsError, created.Message);
        Assert.AreEqual(12, created.Result.SeedPhrase.Split(' ').Length);
        Assert.AreEqual(128, created.Result.PublicKey.Length);
        Assert.AreEqual(64, created.Result.PrivateKey.Length);
        var restored = await provider.RestoreAccountAsync(created.Result.SeedPhrase);
        Assert.AreEqual(created.Result.PrivateKey, restored.Result.PrivateKey);
        Assert.AreEqual(created.Result.PublicKey, restored.Result.PublicKey);
        Assert.IsTrue((await provider.RestoreAccountAsync("not a seed phrase")).IsError);
    }
}
