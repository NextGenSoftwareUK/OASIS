using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using MongoDB.Driver;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Services.Subscriptions;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Cql;

namespace NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.IntegrationTests;

public sealed partial class CqlV1Web4NativeTests
{
    [DataTestMethod]
    [DataRow("MongoDBOASIS")] [DataRow("SQLLiteDBOASIS")] [DataRow("Neo4jOASIS")]
    public Task GroupedCaseUsesSignedWeb4SqlAndAsk(string providerName)
        => RunGroupedDistinctNativeFixture(providerName, false, nativeJourney: VerifyHostedGroupedCase,
            nativeJourneySuffix: "-hosted-grouped-case-native.json");

    private const string GroupedCaseQuestion = "Group the visible records with the CASE key and count bucket seven.";

    private sealed class GroupedCaseCatalogue(IOASISStorageProvider provider) : ICqlHostedSourceRegistry
    {
        public IOASISProvider? Find(ProviderType type) => provider.ProviderType.Value == type ? provider : null;

        public async Task ActivateReadSourceAsync(ProviderType type, CancellationToken token)
        {
            Assert.AreEqual(provider.ProviderType.Value, type);
            Assert.IsTrue(provider is ICosmicReadOnlyQueryActivation);
            var activated = await ((ICosmicReadOnlyQueryActivation)provider).ActivateQuerySourceAsync(token);
            Assert.IsFalse(activated.IsError, activated.Message + activated.Exception);
            Assert.IsTrue(activated.Result);
        }
    }

    private sealed class GroupedCaseDraft(string sql, string ownerToken, string outsiderToken) : HttpMessageHandler
    {
        private int requests;
        public int Requests => Volatile.Read(ref requests);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Assert.AreEqual(HttpMethod.Post, request.Method);
            Assert.AreEqual("/v1/complete", request.RequestUri!.AbsolutePath);
            Assert.IsTrue(request.Headers.Authorization?.Parameter == ownerToken || request.Headers.Authorization?.Parameter == outsiderToken);
            Assert.IsTrue(request.Headers.Contains("Idempotency-Key"));
            using var payload = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(token));
            Assert.AreEqual(GroupedCaseQuestion, payload.RootElement.GetProperty("messages")[1].GetProperty("content").GetString());
            Interlocked.Increment(ref requests);
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(new { content = sql }) };
        }
    }

    private static async Task<NativeFixtureJourneyProof> VerifyHostedGroupedCase(IOASISStorageProvider provider,
        List<Guid> ownedIds, Dictionary<string, long> timings)
    {
        var owner = Guid.NewGuid();
        var outsider = Guid.NewGuid();
        async Task<Guid> Save(string name, bool isPublic, object stock)
        {
            var id = Guid.NewGuid();
            ownedIds.Add(id);
            var saved = await provider.SaveHolonAsync(new Holon
            {
                Id = id, Name = name, IsActive = true, IsPublic = isPublic, CreatedByAvatarId = owner,
                MetaData = new Dictionary<string, object> { ["stock"] = stock }
            }, saveChildren: false);
            Assert.IsFalse(saved.IsError, saved.Message + saved.Exception);
            return id;
        }

        var publicId = await Save("switch", true, "not used by CASE");
        var privateId = await Save("ordinary", false, 7);
        var providerType = provider.ProviderType.Value;
        var sql = $"SELECT CASE WHEN Name = 'switch' THEN 7 ELSE CAST(metadata.stock AS INT32) END AS Bucket, " +
            $"COUNT(*) AS Rows FROM {providerType} WHERE Id IN ('{publicId:D}', '{privateId:D}') " +
            "GROUP BY Bucket HAVING Bucket = 7 ORDER BY Bucket";
        const string uri = "mongodb://127.0.0.1:27029/?replicaSet=oasisRecoveryRs&serverSelectionTimeoutMS=3000";
        var mongo = new MongoClient(uri);
        var database = "cosmic_group_case_http_usage_" + Guid.NewGuid().ToString("N");
        using (var before = await mongo.ListDatabaseNamesAsync())
            Assert.IsFalse((await before.ToListAsync()).Contains(database));
        var authority = new Authority();
        var outbox = new MongoUsageOutboxStore(uri, database);

        try
        {
            await outbox.InitializeAsync(CancellationToken.None);
            var secret = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            var key = new SymmetricSecurityKey(Encoding.ASCII.GetBytes(secret));
            var ownerToken = Token(owner, key);
            var outsiderToken = Token(outsider, key);
            authority.Tokens.Add(ownerToken, owner);
            authority.Tokens.Add(outsiderToken, outsider);
            using var draft = new GroupedCaseDraft(sql, ownerToken, outsiderToken);
            await using var app = Host(new Dictionary<ProviderType, IOASISStorageProvider> { [providerType] = provider },
                outbox, authority, secret, nativeTextEndpoints: true, configureTextServices: services =>
                {
                    services.AddSingleton(sp => new CqlHostedSources(
                        (PricedStorageAdmissionFactory)sp.GetRequiredService<IPreparedStorageAdmissionFactory>(),
                        new GroupedCaseCatalogue(provider), sp.GetRequiredService<ILogger<CqlHostedSources>>()));
                    services.AddHttpClient(CqlTextMiddleware.Web6Client).ConfigurePrimaryHttpMessageHandler(() => draft);
                });
            await app.StartAsync();
            try
            {
                var catalogue = app.Services.GetRequiredService<CqlHostedSources>();
                using var readiness = new CancellationTokenSource(TimeSpan.FromSeconds(40));
                await catalogue.StartAsync(readiness.Token);
                await catalogue.ExecuteTask!.WaitAsync(readiness.Token);
                var source = catalogue.Describe().Single();
                Assert.IsTrue(source.Available, source.ErrorCode);
                var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single();
                using var client = new HttpClient { BaseAddress = new Uri(address), Timeout = TimeSpan.FromSeconds(20) };

                async Task Verify(string step, string? token, bool ask, long expected)
                {
                    using var request = new HttpRequestMessage(HttpMethod.Post, ask ? CqlTextMiddleware.AskPath : CqlTextMiddleware.SqlPath)
                    {
                        Content = ask ? JsonContent.Create(new { question = GroupedCaseQuestion }) : JsonContent.Create(new { query = sql })
                    };
                    request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
                    if (token != null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                    var timer = System.Diagnostics.Stopwatch.StartNew();
                    using var response = await client.SendAsync(request);
                    var body = await response.Content.ReadAsStringAsync();
                    timings.Add(step, timer.ElapsedMilliseconds);
                    if (token == null)
                    {
                        Assert.AreEqual(HttpStatusCode.Unauthorized, response.StatusCode, body);
                        return;
                    }
                    Assert.AreEqual(HttpStatusCode.OK, response.StatusCode, body);
                    Assert.AreEqual("data/query-cql/grouped", response.Headers.GetValues("X-OASIS-CQL-Path").Single());
                    var id = response.Headers.GetValues("X-OASIS-Operation-Id").Single();
                    var operation = await outbox.GetAsync(id, CancellationToken.None);
                    Assert.AreEqual("settled", operation.State);
                    Assert.AreEqual(1, operation.ProviderAttempts.Count);
                    Assert.AreEqual(1, operation.Receipts.Count);
                    using var json = JsonDocument.Parse(body);
                    var row = json.RootElement.GetProperty("result").GetProperty("rows").EnumerateArray().Single();
                    Assert.AreEqual(7, row[0].GetInt32());
                    var count = row[1].ValueKind == JsonValueKind.String
                        ? long.Parse(row[1].GetString()!, System.Globalization.CultureInfo.InvariantCulture) : row[1].GetInt64();
                    Assert.AreEqual(expected, count);
                }

                await Verify("anonymousSql", null, false, 0);
                await Verify("anonymousAsk", null, true, 0);
                Assert.AreEqual(0, authority.Started.Count);
                Assert.AreEqual(0, draft.Requests);
                await Verify("ownerSql", ownerToken, false, 2);
                await Verify("outsiderSql", outsiderToken, false, 1);
                await Verify("ownerAsk", ownerToken, true, 2);
                await Verify("outsiderAsk", outsiderToken, true, 1);
                Assert.AreEqual(2, draft.Requests);
                Assert.AreEqual(4, authority.Settlements.Count);
            }
            finally
            {
                await app.StopAsync();
            }
        }
        finally
        {
            foreach (var operationId in authority.Started.Keys)
                Assert.AreEqual("settled", (await outbox.GetAsync(operationId, CancellationToken.None)).State);
            await mongo.DropDatabaseAsync(database);
            using var after = await mongo.ListDatabaseNamesAsync();
            Assert.IsFalse((await after.ToListAsync()).Contains(database));
        }

        return new NativeFixtureJourneyProof(6, ownedIds.Count, new Dictionary<string, bool>
        {
            ["signedSqlAndControlledAskExecutedGroupedCase"] = true,
            ["callerVisibilityBeforeGroupingVerified"] = true,
            ["anonymousRejectedBeforeMeteringOrDraft"] = true,
            ["oneSettledNativeAttemptPerSignedRequest"] = true,
            ["ownedUsageDatabaseAbsent"] = true
        });
    }
}
