using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.Providers.Shared.CrossChain.UnitTests
{
    /// <summary>The shared transfer record and tracker contract. Signed: Tess (Claude).</summary>
    [TestClass]
    public class CrossChainTransferTests
    {
        private sealed class FakeTracker : ICrossChainTracker
        {
            public Task<OASISResult<IReadOnlyList<CrossChainTransfer>>> GetTransfersBySourceTxAsync(string hash, CancellationToken token = default) =>
                Task.FromResult(new OASISResult<IReadOnlyList<CrossChainTransfer>>(new[] { new CrossChainTransfer { Id = hash, Status = CrossChainTransferStatus.Completed } }));
            public Task<OASISResult<IReadOnlyList<CrossChainTransfer>>> GetTransfersByAddressAsync(string address, int limit = 50, CancellationToken token = default) =>
                Task.FromResult(new OASISResult<IReadOnlyList<CrossChainTransfer>>(new CrossChainTransfer[limit]));
        }

        [TestMethod]
        public void Transfer_DefaultsAreUnknownAndEmpty()
        {
            var transfer = new CrossChainTransfer();
            Assert.AreEqual(CrossChainTransferStatus.Unknown, transfer.Status);
            Assert.IsNull(transfer.Id);
            Assert.IsNull(transfer.Timestamp);
        }

        [TestMethod]
        public void Transfer_IsAValueRecordWithWithSemantics()
        {
            var when = DateTimeOffset.UtcNow;
            var a = new CrossChainTransfer { Id = "1", Protocol = "wormhole", Status = CrossChainTransferStatus.Pending, RawStatus = "PENDING", Amount = "5", Timestamp = when };
            var b = a with { Status = CrossChainTransferStatus.Completed };
            Assert.AreEqual(a, a with { });
            Assert.AreNotEqual(a, b);
            Assert.AreEqual("wormhole", b.Protocol);
            Assert.AreEqual("PENDING", b.RawStatus);
            Assert.AreEqual(when, b.Timestamp);
        }

        [TestMethod]
        public async Task Tracker_ContractReturnsNormalisedTransfers()
        {
            ICrossChainTracker tracker = new FakeTracker();
            var bySource = await tracker.GetTransfersBySourceTxAsync("0xabc");
            Assert.AreEqual("0xabc", bySource.Result[0].Id);
            Assert.AreEqual(CrossChainTransferStatus.Completed, bySource.Result[0].Status);
            Assert.AreEqual(3, (await tracker.GetTransfersByAddressAsync("0x1", 3)).Result.Count);
        }

        [TestMethod]
        public void Status_ValuesAreStable()
        {
            CollectionAssert.AreEqual(new[] { "Unknown", "Pending", "Completed", "Failed", "Refunded" },
                Enum.GetNames(typeof(CrossChainTransferStatus)));
        }
    }
}
