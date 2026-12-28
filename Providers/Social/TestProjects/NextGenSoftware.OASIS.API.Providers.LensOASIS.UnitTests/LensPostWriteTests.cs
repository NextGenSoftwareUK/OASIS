using System.Net;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;

namespace NextGenSoftware.OASIS.API.Providers.LensOASIS.UnitTests
{
    [TestClass]
    public class LensPostWriteTests
    {
        /// <summary>Answers each request from the reply function and records what was sent.</summary>
        private sealed class Wire : HttpMessageHandler
        {
            public readonly List<string> Sent = new();
            private readonly Func<string, string> _reply;
            public Wire(Func<string, string> reply) => _reply = reply;
            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            {
                var sent = request.RequestUri + " " + (request.Content == null ? "" : await request.Content.ReadAsStringAsync(token));
                Sent.Add(sent);
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(_reply(sent), Encoding.UTF8, "application/json") };
            }
        }

        private static Wire Lens(string outcome) => new(sent =>
            sent.Contains("api.grove.storage") ? "[{\"uri\":\"lens://abc\"}]"
            : sent.Contains("query Post(") ? "{\"data\":{\"post\":{\"id\":\"42\"}}}"
            : outcome);

        private const string Done = "{\"data\":{\"post\":{\"__typename\":\"PostResponse\",\"hash\":\"0x1\"},\"editPost\":{\"__typename\":\"PostResponse\",\"hash\":\"0x2\"},\"deletePost\":{\"__typename\":\"DeletePostResponse\",\"hash\":\"0x3\"}}}";

        [TestMethod]
        public async Task SavesANewPostAndKeepsItsId()
        {
            var wire = Lens(Done);
            var saved = await new LensOASIS("token", wire).SaveHolonAsync(new Holon { Description = "hello" });
            Assert.IsFalse(saved.IsError, saved.Message);
            Assert.AreEqual("42", saved.Result!.ProviderUniqueStorageKey[ProviderType.LensOASIS]);
            Assert.IsTrue(wire.Sent[1].Contains("lens://abc"));
        }

        [TestMethod]
        public async Task EditsTheExistingPost()
        {
            var wire = Lens(Done);
            var holon = new Holon { Description = "changed" };
            holon.ProviderUniqueStorageKey[ProviderType.LensOASIS] = "7";
            var saved = await new LensOASIS("token", wire).SaveHolonAsync(holon);
            Assert.IsFalse(saved.IsError, saved.Message);
            Assert.IsTrue(wire.Sent.Any(s => s.Contains("editPost")));
        }

        [TestMethod]
        public async Task ANeededSignatureIsAnError()
        {
            var wire = Lens("{\"data\":{\"post\":{\"__typename\":\"SelfFundedTransactionRequest\",\"reason\":\"sign it\"}}}");
            var saved = await new LensOASIS("token", wire).SaveHolonsAsync(new[] { new Holon { Description = "x" } });
            Assert.IsTrue(saved.IsError);
            StringAssert.Contains(saved.Message, "sign it");
        }

        [TestMethod]
        public async Task SoftDeletesAndRefusesHardDelete()
        {
            var wire = Lens(Done);
            var provider = new LensOASIS("token", wire);
            Assert.IsTrue((await provider.DeleteHolonSoftAsync("42", softDelete: false)).IsError);
            Assert.AreEqual(0, wire.Sent.Count);
            var deleted = await provider.DeleteHolonSoftAsync("42");
            Assert.IsFalse(deleted.IsError, deleted.Message);
            Assert.IsTrue(wire.Sent.Single().Contains("deletePost"));
        }

        [TestMethod]
        public async Task WritesNeedAnAccessToken()
        {
            var wire = Lens(Done);
            Assert.IsTrue((await new LensOASIS(null, wire).SaveHolonAsync(new Holon { Description = "x" })).IsError);
            Assert.AreEqual(0, wire.Sent.Count);
        }
    }
}
