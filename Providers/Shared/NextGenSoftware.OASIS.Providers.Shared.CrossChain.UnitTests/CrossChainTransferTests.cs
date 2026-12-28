using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.Providers.Shared.CrossChain;

namespace NextGenSoftware.OASIS.Providers.Shared.CrossChain.UnitTests
{
    [TestClass]
    public class CrossChainTransferTests
    {
        [TestMethod]
        public void AnUnreportedStatus_IsUnknownRatherThanSuccessful()
            => Assert.AreEqual(CrossChainTransferStatus.Unknown, new CrossChainTransfer().Status);

        [TestMethod]
        public void Transfers_CompareByValueAndCopyWithoutChangingTheOriginal()
        {
            var pending = new CrossChainTransfer { Id = "1", Protocol = "axelar", Status = CrossChainTransferStatus.Pending };
            Assert.AreEqual(pending, pending with { });
            var completed = pending with { Status = CrossChainTransferStatus.Completed };
            Assert.AreNotEqual(pending, completed);
            Assert.AreEqual(CrossChainTransferStatus.Pending, pending.Status);
        }
    }
}
