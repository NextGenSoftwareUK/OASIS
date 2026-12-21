using System;
using System.Net.Http;
using System.Numerics;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Providers.StargateOASIS;
using Provider = NextGenSoftware.OASIS.API.Providers.StargateOASIS.StargateOASIS;
using PT = NextGenSoftware.OASIS.API.Core.Enums.ProviderType;

namespace NextGenSoftware.OASIS.API.Providers.StargateOASIS.UnitTests
{
    [TestClass]
    public class StargateOASISTests
    {
        private const string Loopback = "http://127.0.0.1:1";

        private static StargateQuoteRequest Request(BigInteger amount) => new StargateQuoteRequest
        {
            SrcChainKey = "ethereum", SrcTokenAddress = "0x0000000000000000000000000000000000000000",
            SrcWalletAddress = "0x0000000000000000000000000000000000000001",
            DstChainKey = "arbitrum", DstTokenAddress = "0x0000000000000000000000000000000000000000",
            DstWalletAddress = "0x0000000000000000000000000000000000000001", Amount = amount
        };

        [TestMethod]
        public void Constructor_SetsProviderIdentity()
        {
            var p = new Provider(null, Loopback, Loopback);
            Assert.AreEqual("StargateOASIS", p.ProviderName);
            Assert.AreEqual(PT.StargateOASIS, p.ProviderType.Value);
        }

        [TestMethod]
        public async Task GetQuotes_WithoutApiKey_IsRefusedBeforeAnyRequest()
        {
            var r = await new Provider(null, Loopback, Loopback).GetQuotesAsync(Request(1000));
            Assert.IsTrue(r.IsError);
            StringAssert.Contains(r.Message, "API key is required");
        }

        [TestMethod]
        public async Task GetQuotes_NonPositiveAmount_IsRefused()
        {
            var p = new Provider("test-key", Loopback, Loopback);
            Assert.IsTrue((await p.GetQuotesAsync(Request(0))).IsError);
            Assert.IsTrue((await p.GetQuotesAsync(null)).IsError);
        }

        [TestMethod]
        public async Task GetQuotes_UnreachableApi_IsError()
        {
            var r = await new Provider("test-key", Loopback, Loopback).GetQuotesAsync(Request(BigInteger.Parse("100000000000000000000000")));
            Assert.IsTrue(r.IsError);
            StringAssert.Contains(r.Message, "quotes failed");
        }

        [TestMethod]
        public async Task BuildUserSteps_WithoutApiKey_IsRefused()
        {
            var r = await new Provider(null, Loopback, Loopback).BuildUserStepsAsync("quote-1");
            Assert.IsTrue(r.IsError);
        }

        [TestMethod]
        public async Task Activate_AgainstUnreachableApi_IsErrorAndNotActivated()
        {
            var p = new Provider(null, Loopback, Loopback);
            var r = await p.ActivateProviderAsync();
            Assert.IsTrue(r.IsError);
            Assert.IsFalse(p.IsProviderActivated);
        }

        [TestMethod]
        public async Task TransferLookups_AgainstUnreachableScan_AreErrors()
        {
            var p = new Provider(null, Loopback, Loopback);
            Assert.IsTrue((await p.GetTransfersBySourceTxAsync("0x" + new string('a', 64))).IsError);
            Assert.IsTrue((await p.GetTransferStatusAsync("quote-1")).IsError);
        }

        [TestMethod]
        public void MetadataSource_FromJson_RejectsUnknownSchema()
        {
            Assert.ThrowsException<ArgumentException>(() => StargatePublicMessageMetadataSource.FromJson("{\"schema\":1,\"apiKey\":\"x\"}"));
            Assert.ThrowsException<ArgumentException>(() => StargatePublicMessageMetadataSource.FromJson(null));
        }

        [TestMethod]
        public void MetadataSource_RejectsNonCanonicalMessageIds()
        {
            using var client = new HttpClient();
            Assert.ThrowsException<ArgumentException>(() =>
                new StargatePublicMessageMetadataSource(client, new[] { "not-a-guid" }, Guid.NewGuid()));
        }
    }
}
