using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.Wallet.Requests;

namespace NextGenSoftware.OASIS.API.Providers.AztecOASIS.UnitTests
{
    /// <summary>Token operations the caller cannot sign are refused, so the node's own service never pays for them.</summary>
    [TestClass]
    public class AztecCallerSignedTokenTests
    {
        [TestMethod]
        public async Task TokenOperationsAreRefusedWithoutReachingTheService()
        {
            var provider = AztecOASISTestFactory.Create();

            var burnt = await provider.BurnTokenAsync(new BurnWeb3TokenRequest { TokenAddress = "token", OwnerPublicKey = "public", OwnerPrivateKey = "private", OwnerSeedPhrase = "seed" });
            var locked = await provider.LockTokenAsync(new LockWeb3TokenRequest { TokenAddress = "token" });
            var unlocked = await provider.UnlockTokenAsync(new UnlockWeb3TokenRequest { TokenAddress = "token" });

            var minted = await provider.MintTokenAsync(null!);
            var sent = await provider.SendTokenAsync(null!);

            foreach (var result in new[] { burnt, locked, unlocked, minted, sent })
            {
                Assert.IsTrue(result.IsError);
                StringAssert.Contains(result.Message, "not supported");
            }
        }
    }
}
