using System.Net;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace NextGenSoftware.OASIS.API.Providers.PrivyOASIS.UnitTests
{
    /// <summary>Request and response shapes from https://docs.privy.io/api-reference/users.</summary>
    [TestClass]
    public class PrivyUsersTests
    {
        private static string User(string did, string email, string github) =>
            "{\"id\":\"" + did + "\",\"created_at\":1731974895,\"linked_accounts\":[{\"type\":\"email\",\"address\":\"" + email +
            "\"},{\"type\":\"github_oauth\",\"username\":\"" + github + "\"}]}";

        private sealed class Wire : HttpMessageHandler
        {
            public readonly List<string> Calls = new();
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            {
                var url = request.RequestUri!.AbsoluteUri;
                Calls.Add(request.Method + " " + url);
                var body = request.Method == HttpMethod.Delete ? ""
                    : url.EndsWith("?limit=100") ? "{\"data\":[" + User("did:privy:a", "a@x.io", "alice") + "],\"next_cursor\":\"c2\"}"
                    : url.Contains("cursor=c2") ? "{\"data\":[" + User("did:privy:b", "b@x.io", "bob") + "]}"
                    : url.EndsWith("/email/address") ? User("did:privy:b", "b@x.io", "bob") : null;
                return Task.FromResult(body == null ? new HttpResponseMessage(HttpStatusCode.NotFound)
                    : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
            }
        }

        [TestMethod]
        public async Task ListsEveryPageAndFindsByIdAndUsername()
        {
            var provider = new PrivyOASIS("app", "secret", new Wire());
            var all = (await provider.LoadAllAvatarsAsync()).Result!.ToList();
            Assert.AreEqual(2, all.Count);
            Assert.AreEqual("bob", (await provider.LoadAvatarAsync(all[1].Id)).Result!.Username);
            Assert.AreEqual("a@x.io", (await provider.LoadAvatarDetailByUsernameAsync("ALICE")).Result!.Email);
        }

        [TestMethod]
        public async Task UnknownUserIsAnError()
            => Assert.IsTrue((await new PrivyOASIS("app", "secret", new Wire()).LoadAvatarByProviderKeyAsync("did:privy:none")).IsError);

        [TestMethod]
        public async Task DeletesOnlyWhenPermanentDeleteIsAskedFor()
        {
            var wire = new Wire();
            var provider = new PrivyOASIS("app", "secret", wire);
            Assert.IsTrue((await provider.DeleteAvatarByEmailAsync("b@x.io")).IsError);
            Assert.AreEqual(0, wire.Calls.Count);
            Assert.IsTrue((await provider.DeleteAvatarByEmailAsync("b@x.io", softDelete: false)).Result);
            Assert.AreEqual("DELETE https://api.privy.io/v1/users/did%3Aprivy%3Ab", wire.Calls[^1]);
        }
    }
}
