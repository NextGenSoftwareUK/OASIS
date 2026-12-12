using System.Net;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Interfaces.Search;
using NextGenSoftware.OASIS.API.Core.Objects.Search;

namespace NextGenSoftware.OASIS.API.Providers.DiscordOASIS.UnitTests
{
    [TestClass]
    public class DiscordGuildMessageTests
    {
        private sealed class Wire : HttpMessageHandler
        {
            public readonly List<string> Calls = new();
            public HttpStatusCode Status = HttpStatusCode.OK;
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            {
                var url = request.RequestUri!.PathAndQuery;
                Calls.Add(url);
                var body = url.Contains("/messages/search")
                    ? "{\"total_results\":1,\"messages\":[[{\"id\":\"9\",\"channel_id\":\"1\",\"content\":\"hello\"}]]}"
                    : url.EndsWith("/channels") ? "[{\"id\":\"1\",\"type\":0},{\"id\":\"2\",\"type\":2}]"
                    : "[{\"id\":\"9\",\"content\":\"hello\"}]";
                return Task.FromResult(new HttpResponseMessage(Status) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
            }
        }

        [TestMethod]
        public async Task LoadsEveryTextChannelAndSkipsVoice()
        {
            var wire = new Wire();
            var all = await new DiscordOASIS("t", "g", wire).LoadAllHolonsAsync();
            Assert.IsFalse(all.IsError, all.Message);
            Assert.AreEqual(1, all.Result!.Count());
            Assert.IsFalse(wire.Calls.Any(c => c.Contains("/channels/2/")));
        }

        [TestMethod]
        public async Task SearchesTheGuildByContent()
        {
            var wire = new Wire();
            var found = await new DiscordOASIS("t", "g", wire).SearchAsync(new SearchParams
            {
                SearchGroups = new List<ISearchGroupBase> { new SearchTextGroup { SearchQuery = "hello world" } }
            });
            Assert.IsFalse(found.IsError, found.Message);
            Assert.AreEqual(1, found.Result!.SearchResultHolons.Count);
            Assert.AreEqual("/api/v10/guilds/g/messages/search?content=hello%20world&limit=25&offset=0", wire.Calls.Single());
        }

        [TestMethod]
        public async Task ARefusedRequestIsAnErrorNotAnEmptyResult()
        {
            var provider = new DiscordOASIS("t", "g", new Wire { Status = HttpStatusCode.Forbidden });
            Assert.IsTrue((await provider.LoadAllHolonsAsync()).IsError);
            Assert.IsTrue((await provider.LoadHolonsForParentAsync("1")).IsError);
            Assert.IsTrue((await provider.LoadAllAvatarsAsync()).IsError);
        }
    }
}
