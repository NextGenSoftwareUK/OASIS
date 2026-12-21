using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.ONET.UnitTests
{
    /// <summary>
    /// Two real ONETRequestResponseEndpoints talking over an in-memory bus that implements the channel contract,
    /// covering correlation, handler dispatch, remote errors, spoofed responses, cancellation and disposal. Signed: Tess (Claude).
    /// </summary>
    [TestClass]
    public class ONETRequestResponseTests
    {
        /// <summary>Delivers each sent message to the channel whose node id matches the target.</summary>
        private sealed class Bus
        {
            public readonly Dictionary<string, Channel> Nodes = new Dictionary<string, Channel>();
            public readonly List<ONETApplicationMessage> Sent = new List<ONETApplicationMessage>();
            public Channel Add(string id) => Nodes[id] = new Channel(this, id);
        }

        private sealed class Channel : IONETApplicationMessageChannel
        {
            private readonly Bus _bus;
            public Channel(Bus bus, string id) { _bus = bus; LocalNodeId = id; }
            public string LocalNodeId { get; }
            public bool RefuseSend { get; set; }
            public bool Drop { get; set; }
            public event EventHandler<ONETApplicationMessage> MessageReceived;
            public void Deliver(ONETApplicationMessage m) => MessageReceived?.Invoke(this, m);

            public Task<OASISResult<bool>> SendAsync(ONETApplicationMessage message, CancellationToken cancellationToken)
            {
                if (RefuseSend) return Task.FromResult(new OASISResult<bool> { IsError = true, Message = "link down" });
                lock (_bus.Sent) _bus.Sent.Add(message);
                if (!Drop && _bus.Nodes.TryGetValue(message.TargetNodeId, out Channel target))
                    _ = Task.Run(() => target.Deliver(message));
                return Task.FromResult(new OASISResult<bool>(true));
            }
        }

        private static (Bus, ONETRequestResponseEndpoint, ONETRequestResponseEndpoint) Pair()
        {
            Bus bus = new Bus();
            return (bus, new ONETRequestResponseEndpoint(bus.Add("a")), new ONETRequestResponseEndpoint(bus.Add("b")));
        }

        private static CancellationToken Timeout() => new CancellationTokenSource(TimeSpan.FromSeconds(10)).Token;

        [TestMethod]
        public async Task Request_IsHandledRemotelyAndTheResponseIsCorrelated()
        {
            var (_, a, b) = Pair();
            b.RegisterHandler("echo", (ctx, ct) => Task.FromResult(new OASISResult<string>($"{ctx.SourceNodeId}:{ctx.Operation}:{ctx.PayloadJson}")));

            var results = await Task.WhenAll(a.RequestAsync("b", "echo", "1", Timeout()), a.RequestAsync("b", "echo", "2", Timeout()));

            Assert.AreEqual("a:echo:1", results[0].Result);
            Assert.AreEqual("a:echo:2", results[1].Result);
        }

        [TestMethod]
        public async Task RemoteFailures_ComeBackWithTheirCodes()
        {
            var (_, a, b) = Pair();
            b.RegisterHandler("fail", (c, t) => Task.FromResult(new OASISResult<string> { IsError = true, ErrorCode = "NOPE", Message = "denied" }));
            b.RegisterHandler("throw", (c, t) => throw new InvalidOperationException("kaput"));
            b.RegisterHandler("null", (c, t) => Task.FromResult<OASISResult<string>>(null));
            b.RegisterHandler("bare", (c, t) => Task.FromResult(new OASISResult<string> { IsError = true, Message = "" }));

            Assert.AreEqual("NOPE", (await a.RequestAsync("b", "fail", null, Timeout())).ErrorCode);
            var thrown = await a.RequestAsync("b", "throw", null, Timeout());
            Assert.AreEqual("ONET_HANDLER_FAILED", thrown.ErrorCode);
            Assert.AreEqual("kaput", thrown.Message);
            Assert.AreEqual("ONET_HANDLER_NO_RESULT", (await a.RequestAsync("b", "null", null, Timeout())).ErrorCode);
            Assert.AreEqual("ONET_OPERATION_NOT_FOUND", (await a.RequestAsync("b", "missing", null, Timeout())).ErrorCode);
            var bare = await a.RequestAsync("b", "bare", null, Timeout());
            Assert.AreEqual("ONET_REMOTE_ERROR", bare.ErrorCode);
            Assert.AreEqual("The remote ONET node rejected the request.", bare.Message);
        }

        [TestMethod]
        public async Task InvalidArgumentsAndRefusedSends_FailWithoutWaiting()
        {
            var (bus, a, _) = Pair();
            Assert.AreEqual("ONET_TARGET_REQUIRED", (await a.RequestAsync(" ", "x", null, Timeout())).ErrorCode);
            Assert.AreEqual("ONET_OPERATION_REQUIRED", (await a.RequestAsync("b", "", null, Timeout())).ErrorCode);
            bus.Nodes["a"].RefuseSend = true;
            var refused = await a.RequestAsync("b", "x", null, Timeout());
            Assert.AreEqual("ONET_REQUEST_SEND_FAILED", refused.ErrorCode);
            Assert.AreEqual("link down", refused.Message);
        }

        [TestMethod]
        public async Task SpoofedOrStaleResponses_AreIgnoredUntilCancellation()
        {
            var (bus, a, _) = Pair();
            bus.Nodes["a"].Drop = true;
            using CancellationTokenSource cts = new CancellationTokenSource();
            Task<OASISResult<string>> request = a.RequestAsync("b", "op", "{}", cts.Token);
            while (bus.Sent.Count == 0) await Task.Delay(5);
            Guid correlation = bus.Sent[0].Envelope.CorrelationId;

            ONETApplicationMessage Response(string from, string op, Action<ONETRequestResponseEnvelope> change = null)
            {
                var m = new ONETApplicationMessage { SourceNodeId = from, TargetNodeId = "a", Envelope = new ONETRequestResponseEnvelope { CorrelationId = correlation, Kind = ONETRequestResponseMessageKind.Response, Operation = op, PayloadJson = "spoof" } };
                change?.Invoke(m.Envelope);
                return m;
            }
            bus.Nodes["a"].Deliver(Response("c", "op"));
            bus.Nodes["a"].Deliver(Response("b", "other"));
            bus.Nodes["a"].Deliver(Response("b", "op", e => e.ProtocolVersion = 2));
            bus.Nodes["a"].Deliver(Response("b", "op", e => e.CorrelationId = Guid.Empty));
            bus.Nodes["a"].Deliver(new ONETApplicationMessage { SourceNodeId = "b", TargetNodeId = "z", Envelope = Response("b", "op").Envelope });
            await Task.Delay(50);
            Assert.IsFalse(request.IsCompleted);

            bus.Nodes["a"].Deliver(Response("b", "op", e => e.PayloadJson = "real"));
            Assert.AreEqual("real", (await request).Result);

            Task<OASISResult<string>> cancelled = a.RequestAsync("b", "op", "{}", cts.Token);
            cts.Cancel();
            Assert.AreEqual("ONET_REQUEST_CANCELLED", (await cancelled).ErrorCode);
        }

        [TestMethod]
        public void Registration_AndConstruction_AreValidated()
        {
            var (_, a, _) = Pair();
            Func<ONETRequestContext, CancellationToken, Task<OASISResult<string>>> h = (c, t) => Task.FromResult(new OASISResult<string>("x"));
            a.RegisterHandler("op", h);
            Assert.ThrowsException<InvalidOperationException>(() => a.RegisterHandler("op", h));
            Assert.ThrowsException<ArgumentException>(() => a.RegisterHandler(" ", h));
            Assert.ThrowsException<ArgumentNullException>(() => a.RegisterHandler("op2", null));
            Assert.ThrowsException<ArgumentNullException>(() => new ONETRequestResponseEndpoint(null));
            Assert.ThrowsException<ArgumentException>(() => new ONETRequestResponseEndpoint(new Bus().Add("")));
        }

        [TestMethod]
        public async Task Dispose_CancelsPendingRequestsAndRejectsNewOnes()
        {
            var (bus, a, _) = Pair();
            bus.Nodes["a"].Drop = true;
            Task<OASISResult<string>> pending = a.RequestAsync("b", "op", "{}", Timeout());
            while (bus.Sent.Count == 0) await Task.Delay(5);
            a.Dispose();
            a.Dispose();
            Assert.AreEqual("ONET_REQUEST_CANCELLED", (await pending).ErrorCode);
            await Assert.ThrowsExceptionAsync<ObjectDisposedException>(() => a.RequestAsync("b", "op", "{}", Timeout()));
        }
    }
}
