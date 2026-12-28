using System.Net;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;

namespace NextGenSoftware.OASIS.API.Providers.FarcasterOASIS.UnitTests
{
    [TestClass]
    public class FarcasterMetaDataTests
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

        private const string Feed = "{\"casts\":[{\"hash\":\"0xa\",\"text\":\"one\",\"author\":{\"fid\":1}},{\"hash\":\"0xb\",\"text\":\"two\",\"author\":{\"fid\":2}}]}";

        [TestMethod]
        public async Task FiltersTrendingCastsByMetaData()
        {
            var provider = new FarcasterOASIS("key", null, new Wire(_ => Feed));
            var found = await provider.LoadHolonsByMetaDataAsync("AuthorFid", "2");
            Assert.IsFalse(found.IsError, found.Message);
            Assert.AreEqual("two", found.Result!.Single().Description);
        }
    }
}
