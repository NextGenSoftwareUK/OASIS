using System.Net;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Objects.Search;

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

        private sealed class Store : HttpMessageHandler
        {
            public readonly List<string> Calls = new();
            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            {
                var url = request.RequestUri!.AbsoluteUri;
                var sent = request.Content == null ? "" : await request.Content.ReadAsStringAsync(token);
                Calls.Add(request.Method + " " + url + " " + sent);
                if (url.EndsWith("/email/address") && sent.Contains("new@x.io")) return new HttpResponseMessage(HttpStatusCode.NotFound);
                var body = User("did:privy:n", "new@x.io", "alice").TrimEnd('}') +
                    ",\"custom_metadata\":{\"oasis_id\":\"11111111-1111-1111-1111-111111111111\",\"username\":\"neo\",\"first_name\":\"Thomas\"}}";
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
            }
        }

        private static Avatar Neo(string email) => new()
        {
            Id = Guid.Parse("11111111-1111-1111-1111-111111111111"), Email = email, Username = "neo", FirstName = "Thomas"
        };

        [TestMethod]
        public async Task SaveCreatesAnUnknownUserAndKeepsTheOasisId()
        {
            var store = new Store();
            var saved = await new PrivyOASIS("app", "secret", store).SaveAvatarAsync(Neo("new@x.io"));
            Assert.IsFalse(saved.IsError, saved.Message);
            Assert.AreEqual(Neo("new@x.io").Id, saved.Result!.Id);
            Assert.AreEqual("neo", saved.Result.Username);
            Assert.AreEqual("Thomas", saved.Result.FirstName);
            StringAssert.StartsWith(store.Calls[^1], "POST https://api.privy.io/v1/users {");
            StringAssert.Contains(store.Calls[^1], "\"address\":\"new@x.io\"");
            StringAssert.Contains(store.Calls[^1], "\"oasis_id\":\"11111111-1111-1111-1111-111111111111\"");
        }

        [TestMethod]
        public async Task SaveMergesMetadataIntoAnExistingUser()
        {
            var store = new Store();
            var saved = await new PrivyOASIS("app", "secret", store).SaveAvatarAsync(Neo("old@x.io"));
            Assert.IsFalse(saved.IsError, saved.Message);
            StringAssert.StartsWith(store.Calls[^1], "PATCH https://api.privy.io/v1/users/did%3Aprivy%3An/custom_metadata {");
        }

        [TestMethod]
        public async Task SaveOfANewUserWithoutAnEmailIsAnError()
        {
            var store = new Store();
            Assert.IsTrue((await new PrivyOASIS("app", "secret", store).SaveAvatarAsync(Neo(""))).IsError);
            Assert.AreEqual(0, store.Calls.Count);
        }

        [TestMethod]
        public async Task SearchPostsTheTerm()
        {
            var store = new Store();
            var search = new SearchParams { SearchGroups = new() };
            search.SearchGroups.Add(new SearchTextGroup { SearchQuery = "neo" });
            var found = await new PrivyOASIS("app", "secret", store).SearchAsync(search);
            Assert.AreEqual("neo", found.Result!.SearchResultAvatars.Single().Username);
            Assert.AreEqual("POST https://api.privy.io/v1/users/search {\"searchTerm\":\"neo\"}", store.Calls.Single());
        }

        [TestMethod]
        public async Task HolonAndLocationCallsAreRefusedWithoutANetworkCall()
        {
            var store = new Store();
            var provider = new PrivyOASIS("app", "secret", store);
            Assert.IsTrue((await provider.LoadAllHolonsAsync()).IsError);
            Assert.IsTrue(provider.GetAvatarsNearMe(0, 0, 10).IsError);
            Assert.AreEqual(0, store.Calls.Count);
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
