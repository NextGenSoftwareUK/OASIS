using Microsoft.VisualStudio.TestTools.UnitTesting;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.Providers.Shared.CrossChain;
using NextGenSoftware.OASIS.API.Providers.AxelarOASIS;

namespace NextGenSoftware.OASIS.Providers.Shared.CrossChain.IntegrationTests
{
    [TestClass]
    public class PublicTrackerTests
    {
        // Reads the public Axelarscan index through the shared tracker contract.
        [TestMethod]
        public async Task ATransactionThatWasNeverBridged_HasNoTransfers()
        {
            ICrossChainTracker tracker = new AxelarOASIS();
            var found = await tracker.GetTransfersBySourceTxAsync("0x" + new string('0', 63) + "1");
            Assert.IsFalse(found.IsError, found.Message);
            Assert.AreEqual(0, found.Result.Count);
        }

        [TestMethod]
        public async Task AnEmptyAddress_IsRefused()
        {
            ICrossChainTracker tracker = new AxelarOASIS();
            Assert.IsTrue((await tracker.GetTransfersByAddressAsync(" ")).IsError);
        }
    }
}
