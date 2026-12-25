using System;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.Web8.Core.Enums;
using NextGenSoftware.OASIS.Web8.Core.Managers;
using NextGenSoftware.OASIS.Web8.Core.Models;

namespace NextGenSoftware.OASIS.Web8.Core.UnitTests
{
    /// <summary>ProtocolBridgeManager format adapters, inbound and outbound. Signed: Tess (Claude).</summary>
    [TestClass]
    public class ProtocolBridgeManagerTests
    {
        private readonly ProtocolBridgeManager _bridge = new ProtocolBridgeManager();
        private readonly Guid _source = Guid.NewGuid();
        private readonly Guid _destination = Guid.NewGuid();

        [TestMethod]
        public void Json_PassesThroughBothWaysAndKeepsTheNodeIds()
        {
            MeshMessage message = _bridge.TranslateInbound("{\"a\":1}", BridgeFormat.Json, _source, _destination);

            Assert.AreEqual("{\"a\":1}", message.Payload);
            Assert.AreEqual(_source, message.SourceNodeId);
            Assert.AreEqual(_destination, message.DestinationNodeId);
            Assert.AreEqual("{\"a\":1}", _bridge.TranslateOutbound(message, BridgeFormat.Json));
        }

        [TestMethod]
        public void FormUrlEncoded_DecodesPairsAndRoundTrips()
        {
            MeshMessage message = _bridge.TranslateInbound("name=Tess+C&note=a%26b&flag&&name2=", BridgeFormat.FormUrlEncoded, _source, _destination);

            using JsonDocument doc = JsonDocument.Parse(message.Payload);
            Assert.AreEqual("Tess C", doc.RootElement.GetProperty("name").GetString());
            Assert.AreEqual("a&b", doc.RootElement.GetProperty("note").GetString());
            Assert.AreEqual("", doc.RootElement.GetProperty("flag").GetString());
            Assert.AreEqual("", doc.RootElement.GetProperty("name2").GetString());
            Assert.AreEqual("name=Tess+C&note=a%26b&flag=&name2=", _bridge.TranslateOutbound(message, BridgeFormat.FormUrlEncoded));
        }

        [TestMethod]
        public void FormUrlEncoded_LaterDuplicateKeyWins()
        {
            MeshMessage message = _bridge.TranslateInbound("k=1&k=2", BridgeFormat.FormUrlEncoded, _source, _destination);
            Assert.AreEqual("{\"k\":\"2\"}", message.Payload);
        }

        [TestMethod]
        public void PlainText_WrapsAndUnwraps()
        {
            MeshMessage message = _bridge.TranslateInbound("hello \"mesh\"", BridgeFormat.PlainText, _source, _destination);

            using JsonDocument doc = JsonDocument.Parse(message.Payload);
            Assert.AreEqual("hello \"mesh\"", doc.RootElement.GetProperty("text").GetString());
            Assert.AreEqual("hello \"mesh\"", _bridge.TranslateOutbound(message, BridgeFormat.PlainText));
        }

        [TestMethod]
        public void PlainTextOutbound_WithoutATextField_ReturnsTheJson()
        {
            Assert.AreEqual("{\"x\":2}", _bridge.TranslateOutbound(new MeshMessage { Payload = "{\"x\":2}" }, BridgeFormat.PlainText));
        }

        [TestMethod]
        public void JsonToFormUrlEncoded_WritesNumbersAndNestedValuesAsText()
        {
            Assert.AreEqual("n=5&o=%7B%22a%22%3A1%7D", _bridge.TranslateOutbound(new MeshMessage { Payload = "{\"n\":5,\"o\":{\"a\":1}}" }, BridgeFormat.FormUrlEncoded));
        }

        [TestMethod]
        public void UnknownFormat_IsNotSupportedBothWays()
        {
            Assert.ThrowsException<ArgumentOutOfRangeException>(() => _bridge.TranslateInbound("x", (BridgeFormat)99, _source, _destination));
            Assert.ThrowsException<ArgumentOutOfRangeException>(() => _bridge.TranslateOutbound(new MeshMessage { Payload = "{}" }, (BridgeFormat)99));
        }

        [DataTestMethod]
        [DataRow(null)]
        [DataRow("not json")]
        [DataRow("[1,2]")]
        [DataRow("5")]
        public void Outbound_APayloadThatIsNotAJsonObjectIsABadArgument(string payload)
        {
            foreach (BridgeFormat format in new[] { BridgeFormat.FormUrlEncoded, BridgeFormat.PlainText })
                Assert.ThrowsException<ArgumentException>(() => _bridge.TranslateOutbound(new MeshMessage { Payload = payload }, format));
        }
    }
}
