using System.Net;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Queries;

namespace NextGenSoftware.OASIS.API.Providers.UrbitOASIS.UnitTests
{
    /// <summary>
    /// The contacts-v1 read client and the private book query source against recorded wire responses: bounds, schema checks,
    /// ownership and error codes. The real ship is covered by the native workflow. Signed: Tess (Claude).
    /// </summary>
    [TestClass]
    public class UrbitContactsReadTests
    {
        private sealed class Wire(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
        {
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                cancellationToken.ThrowIfCancellationRequested();
                return Task.FromResult(answer(request));
            }
        }

        private const string Page = "[{\"nickname\":{\"type\":\"text\",\"value\":\"Zod\"},\"bio\":{\"type\":\"null\"}},{}]";
        private static readonly Uri Origin = new("https://ship.example/");

        private static HttpResponseMessage Json(string body, HttpStatusCode status = HttpStatusCode.OK, string type = "application/json") =>
            new(status) { Content = new StringContent(body, Encoding.UTF8, type) };

        private static UrbitContactsV1Client Client(string body, HttpStatusCode status = HttpStatusCode.OK, string type = "application/json") =>
            new(Origin, new HttpClient(new Wire(_ => Json(body, status, type))), true);

        [DataTestMethod]
        [DataRow("http://ship.example/")]
        [DataRow("https://user@ship.example/")]
        [DataRow("https://ship.example/path")]
        [DataRow("https://ship.example/?q=1")]
        public void Origin_ThatIsNotOneSafeOrigin_IsRefused(string origin) =>
            Assert.ThrowsException<ArgumentException>(() => new UrbitContactsV1Client(new Uri(origin), new HttpClient()));

        [TestMethod]
        public void Session_NeedsACookieJar()
        {
            Assert.ThrowsException<ArgumentNullException>(() => UrbitContactsV1Client.FromSession(Origin, null!));
            using var client = UrbitContactsV1Client.FromSession(Origin, new CookieContainer());
        }

        [TestMethod]
        public async Task Contact_IsReadFromItsTaggedFields()
        {
            using var client = Client("{\"nickname\":{\"type\":\"text\",\"value\":\"Zod\"},\"status\":{\"type\":\"null\"}}");
            var contact = await client.ReadContactAsync("~zod");
            Assert.IsFalse(contact.IsError, contact.Message);
            Assert.AreEqual("Zod", contact.Result.Nickname);
            Assert.IsNull(contact.Result.Status);
            Assert.AreEqual("URBIT_CONTACT_INVALID_INPUT", (await client.ReadContactAsync("zod/../x")).ErrorCode);
            Assert.AreEqual("URBIT_CONTACT_PAGE_INVALID_INPUT", (await client.ReadBookPageAsync("nope")).ErrorCode);
        }

        [DataTestMethod]
        [DataRow("{}", HttpStatusCode.NotFound, "application/json", "URBIT_CONTACT_PAGE_READ_FAILED")]
        [DataRow(Page, HttpStatusCode.OK, "text/plain", "URBIT_CONTACT_PAGE_READ_FAILED")]
        [DataRow("[{}]", HttpStatusCode.OK, "application/json", "URBIT_CONTACT_PAGE_READ_FAILED")]
        [DataRow("[{\"bio\":{\"type\":\"number\",\"value\":1}},{}]", HttpStatusCode.OK, "application/json", "URBIT_CONTACT_PAGE_READ_FAILED")]
        [DataRow("[{\"bio\":{\"type\":\"null\"},\"bio\":{\"type\":\"null\"}},{}]", HttpStatusCode.OK, "application/json", "URBIT_CONTACT_PAGE_READ_FAILED")]
        public async Task BadResponses_AreErrors(string body, HttpStatusCode status, string type, string code)
        {
            using var client = Client(body, status, type);
            Assert.AreEqual(code, (await client.ReadBookPageAsync("0v1")).ErrorCode);
        }

        [TestMethod]
        public async Task OversizedAndCancelledReads_AreReportedAsSuch()
        {
            using var large = Client(new string(' ', 70000));
            Assert.AreEqual("URBIT_CONTACT_PAGE_LIMIT", (await large.ReadBookPageAsync("0v1")).ErrorCode);
            using var cancelled = new CancellationTokenSource();
            cancelled.Cancel();
            Assert.AreEqual("URBIT_CONTACT_PAGE_CANCELLED", (await large.ReadBookPageAsync("0v1", cancelled.Token)).ErrorCode);
        }

        private static CosmicQueryPlan<Holon> Plan(UrbitContactBookQuerySource source, Guid actor, params Guid[] ids)
        {
            var query = CosmicQuery<Holon>.Create(CosmicQueryScope.Named(ProviderType.UrbitOASIS).Result)
                .WithReadAccess(CosmicQueryReadAccess.AuthoritativeRecords(actor, ProviderType.UrbitOASIS, ids).Result).Result;
            var plan = CosmicQueryPlanner.Plan(query, ProviderType.UrbitOASIS,
                new[] { new CosmicQueryTarget(ProviderType.UrbitOASIS, source.QueryCapabilities) });
            Assert.IsFalse(plan.IsError, plan.Message);
            return plan.Result;
        }

        [TestMethod]
        public async Task BookSource_ReturnsOnlyTheOwnersConfiguredPages()
        {
            Guid owner = Guid.NewGuid(), connection = Guid.NewGuid();
            using var source = new UrbitContactBookQuerySource(Client(Page), owner, connection, new[] { "0v1" }, true);
            var id = UrbitContactBookQuerySource.LogicalId(owner, connection, "0v1");
            Assert.AreEqual("CQL_PROVIDER_INACTIVE", (await source.ExecuteCosmicQueryAsync(Plan(source, owner, id))).ErrorCode);
            Assert.IsTrue((await source.ActivateProviderAsync()).Result);

            var rows = await source.ExecuteCosmicQueryAsync(Plan(source, owner, id));
            Assert.IsFalse(rows.IsError, rows.Message);
            Assert.AreEqual(id, rows.Result.Single().Id);
            Assert.IsFalse(rows.Result.Single().IsPublic);

            var stranger = await source.ExecuteCosmicQueryAsync(Plan(source, Guid.NewGuid(), id));
            Assert.IsFalse(stranger.IsError, stranger.Message);
            Assert.AreEqual(0, stranger.Result.Count);
            Assert.AreEqual("CQL_QUERY_FAILED", (await source.ExecuteCosmicQueryAsync(Plan(source, owner, Guid.NewGuid()))).ErrorCode);
            Assert.AreEqual("CQL_QUERY_LIMIT", (await source.ExecuteCosmicQueryAsync(Plan(source, owner, id), 0)).ErrorCode);
        }

        [TestMethod]
        public async Task BookSource_RefusesAmbiguousAndFailingPages()
        {
            Guid owner = Guid.NewGuid(), connection = Guid.NewGuid();
            using var empty = new UrbitContactBookQuerySource(Client("[{},{}]"), owner, connection, new[] { "0v1" }, true);
            Assert.AreEqual("CQL_NATIVE_IDENTITY_AMBIGUOUS", (await empty.ActivateQuerySourceAsync()).ErrorCode);
            using var down = new UrbitContactBookQuerySource(Client("{}", HttpStatusCode.BadGateway), owner, connection, new[] { "0v1" }, true);
            Assert.AreEqual("CQL_SOURCE_UNAVAILABLE", (await down.ActivateQuerySourceAsync()).ErrorCode);
            Assert.ThrowsException<ArgumentException>(() => new UrbitContactBookQuerySource(Client(Page), owner, connection, new[] { "0v1", "0v1" }));
            Assert.ThrowsException<ArgumentException>(() => new UrbitContactBookQuerySource(Client(Page), Guid.Empty, connection, new[] { "0v1" }));
            Assert.ThrowsException<ArgumentException>(() => UrbitContactBookQuerySource.LogicalId(owner, connection, "bad"));
        }
    }
}
