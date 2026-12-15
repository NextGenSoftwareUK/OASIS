using System.Net;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace NextGenSoftware.OASIS.API.Providers.TheGraphOASIS.UnitTests
{
    [TestClass]
    public class TheGraphAvatarDetailTests
    {
        private sealed class Wire : HttpMessageHandler
        {
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) =>
                Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("{\"data\":{\"indexers\":[{\"id\":\"0xa\"},{\"id\":\"0xb\"}]}}", Encoding.UTF8, "application/json")
                });
        }

        [TestMethod]
        public async Task EveryIndexerHasAnAvatarDetail()
        {
            var provider = new TheGraphOASIS("https://example.test/subgraph", "", new Wire());
            var avatars = (await provider.LoadAllAvatarsAsync()).Result!.ToList();
            var details = await provider.LoadAllAvatarDetailsAsync();
            Assert.IsFalse(details.IsError, details.Message);
            CollectionAssert.AreEqual(avatars.Select(a => a.Username).ToList(), details.Result!.Select(d => d.Username).ToList());
            Assert.AreEqual(2, avatars.Count);
        }
    }
}
