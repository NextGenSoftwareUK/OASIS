using System.Net;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;

namespace NextGenSoftware.OASIS.API.Providers.LensV2OASIS.UnitTests
{
    [TestClass]
    public class LensV2ListTests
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

        private const string Page = "{\"data\":{\"publications\":{\"items\":[{\"id\":\"0x01-0x01\",\"by\":{\"id\":\"0x01\"},\"metadata\":{\"content\":\"one\"}},{\"id\":\"0x02-0x01\",\"by\":{\"id\":\"0x02\"},\"metadata\":{\"content\":\"two\"}}]}}}";

        [TestMethod]
        public async Task LoadsAPageAndFiltersByMetaData()
        {
            var provider = new LensV2OASIS("", new Wire(_ => Page));
            var all = await provider.LoadAllHolonsAsync();
            Assert.IsFalse(all.IsError, all.Message);
            Assert.AreEqual(2, all.Result!.Count());
            var one = await provider.LoadHolonsByMetaDataAsync("LensProfileId", "0x02");
            Assert.IsFalse(one.IsError, one.Message);
            Assert.AreEqual("two", one.Result!.Single().Description);
        }

        [TestMethod]
        public async Task AGraphQlErrorIsNotAnEmptyResult()
        {
            var provider = new LensV2OASIS("", new Wire(_ => "{\"errors\":[{\"message\":\"gone\"}]}"));
            Assert.IsTrue((await provider.LoadAllHolonsAsync()).IsError);
        }
    }
}
