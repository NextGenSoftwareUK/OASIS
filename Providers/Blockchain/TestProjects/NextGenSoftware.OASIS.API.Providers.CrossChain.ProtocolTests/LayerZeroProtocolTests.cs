using System.Linq;
using System.Net;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.Providers.Shared.CrossChain;

namespace NextGenSoftware.OASIS.API.Providers.CrossChain.ProtocolTests
{
    /// <summary>Uses real LayerZero Scan responses captured as fixtures.</summary>
    [TestClass]
    public class LayerZeroProtocolTests
    {
        private const string DeliveredSourceTx = "0x4a37d3cc87b4976025e39af37c3124380229d299667c40dc84b39cb224cbffab";
        private const string InflightSourceTx = "0x0f24606eda687daa02376d64888de26a41433f6670f9a941e812b3d49b667168";
        private FakeApi _api;
        private LayerZeroV2OASIS.LayerZeroV2OASIS _provider;

        [TestInitialize]
        public void Init()
        {
            _api = new FakeApi((req, _) =>
            {
                Assert.AreEqual("scan.layerzero-api.com", req.RequestUri.Host);
                return req.RequestUri.AbsolutePath.StartsWith("/v1/messages/tx/0x")
                    ? FakeApi.Json(FakeApi.Fixture("layerzero-messages.json"))
                    : FakeApi.Status(HttpStatusCode.NotFound, "{\"message\":\"Message not found\",\"code\":4040}");
            });
            _provider = new LayerZeroV2OASIS.LayerZeroV2OASIS("https://scan.layerzero-api.com/v1", _api);
        }

        [TestMethod]
        public async Task Delivered_and_inflight_messages_are_normalised()
        {
            // The provider keeps only messages whose source transaction is the requested one, so each fixture message is read by its own tx hash.
            var result = await _provider.GetTransfersBySourceTxAsync(DeliveredSourceTx);
            Assert.IsFalse(result.IsError, result.Message);
            Assert.AreEqual(1, result.Result.Count);

            var delivered = result.Result[0];
            Assert.AreEqual(CrossChainTransferStatus.Completed, delivered.Status);
            Assert.AreEqual("DELIVERED", delivered.RawStatus);
            Assert.IsNotNull(delivered.DestinationTxHash);
            Assert.IsNotNull(delivered.SourceChain);
            Assert.IsTrue(delivered.Id.StartsWith("0x"), "id is the LayerZero GUID");

            var inflight = await _provider.GetTransfersBySourceTxAsync(InflightSourceTx);
            Assert.IsFalse(inflight.IsError, inflight.Message);
            Assert.AreEqual(1, inflight.Result.Count);
            Assert.AreEqual(CrossChainTransferStatus.Pending, inflight.Result[0].Status);
            Assert.IsNull(inflight.Result[0].DestinationTxHash);
        }

        [TestMethod]
        public async Task A_hash_that_matches_no_message_source_returns_an_empty_list()
        {
            // The scan API answers unknown hashes with unrelated messages; the provider must drop them.
            var result = await _provider.GetTransfersBySourceTxAsync("0xunrelated");
            Assert.IsFalse(result.IsError, result.Message);
            Assert.AreEqual(0, result.Result.Count);
        }

        [TestMethod]
        public async Task Unknown_transactions_return_an_empty_list_not_an_error()
        {
            var result = await _provider.GetTransfersBySourceTxAsync("0xunknown");
            Assert.IsFalse(result.IsError, result.Message);
            Assert.AreEqual(0, result.Result.Count);
        }

        [TestMethod]
        public void Every_documented_status_is_mapped()
        {
            foreach (var s in new[] { "INFLIGHT", "CONFIRMING", "DELIVERED", "FAILED", "BLOCKED", "PAYLOAD_STORED", "APPLICATION_BURNED", "APPLICATION_SKIPPED", "UNRESOLVABLE_COMMAND", "MALFORMED_COMMAND" })
                Assert.AreNotEqual(CrossChainTransferStatus.Unknown, LayerZeroV2OASIS.LayerZeroV2OASIS.MapStatus(s), s);
        }
    }
}
