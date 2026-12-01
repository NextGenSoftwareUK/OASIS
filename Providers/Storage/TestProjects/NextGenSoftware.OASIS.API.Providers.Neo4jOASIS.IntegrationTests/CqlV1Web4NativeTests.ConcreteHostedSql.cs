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
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Services.Subscriptions;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Cql;

namespace NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.IntegrationTests;

public sealed partial class CqlV1Web4NativeTests
{
    private sealed class ConcreteHostedCatalogue(IOASISStorageProvider provider) : ICqlHostedSourceRegistry
    {
        public IOASISProvider? Find(ProviderType type) => provider.ProviderType.Value == type ? provider : null;

        public async Task ActivateReadSourceAsync(ProviderType type, CancellationToken cancellationToken)
        {
            Assert.AreEqual(provider.ProviderType.Value, type);
            Assert.IsTrue(provider is ICosmicReadOnlyQueryActivation, "An explicitly enrolled source must verify read readiness.");
            var result = await ((ICosmicReadOnlyQueryActivation)provider).ActivateQuerySourceAsync(cancellationToken);
            Assert.IsFalse(result.IsError, result.Message + result.Exception);
            Assert.IsTrue(result.Result);
        }
    }

    private sealed class ConcreteAskDraft(string sql, ProviderType provider, string ownerToken, string outsiderToken) : HttpMessageHandler
    {
        private int requests;
        public int Requests => Volatile.Read(ref requests);

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.AreEqual(HttpMethod.Post, request.Method);
            Assert.AreEqual("/v1/complete", request.RequestUri!.AbsolutePath);
            Assert.IsTrue(request.Headers.Authorization?.Parameter == ownerToken
                || request.Headers.Authorization?.Parameter == outsiderToken);
            Assert.IsTrue(request.Headers.Contains("Idempotency-Key"));
            using var payload = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(cancellationToken));
            var messages = payload.RootElement.GetProperty("messages");
            Assert.AreEqual(2, messages.GetArrayLength());
            Assert.IsTrue(messages[0].GetProperty("content").GetString()!.Contains(provider.ToString(), StringComparison.Ordinal));
            Assert.AreEqual("Show the two concrete records I can read.", messages[1].GetProperty("content").GetString());
            Interlocked.Increment(ref requests);
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(new { content = sql }) };
        }
    }

    private static async Task<bool> VerifyConcreteHostedText(
        IOASISStorageProvider provider, Guid owner, Guid publicId, Guid privateId)
    {
        var type = provider.ProviderType.Value;
        var outsider = Guid.NewGuid();
        const string uri = "mongodb://127.0.0.1:27029/?replicaSet=oasisRecoveryRs&serverSelectionTimeoutMS=3000";
        var mongo = new MongoClient(uri);
        var database = "cosmic_concrete_http_usage_" + Guid.NewGuid().ToString("N");
        using (var before = await mongo.ListDatabaseNamesAsync())
            Assert.IsFalse((await before.ToListAsync()).Contains(database));

        var outbox = new MongoUsageOutboxStore(uri, database);
        var authority = new Authority();
        try
        {
            await outbox.InitializeAsync(CancellationToken.None);
            var secret = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            var key = new SymmetricSecurityKey(Encoding.ASCII.GetBytes(secret));
            var ownerToken = Token(owner, key);
            var outsiderToken = Token(outsider, key);
            authority.Tokens.Add(ownerToken, owner);
            authority.Tokens.Add(outsiderToken, outsider);
            var sql = $"SELECT Id, Name FROM {type} WHERE Id IN ('{publicId:D}', '{privateId:D}') LIMIT 2";
            using var draft = new ConcreteAskDraft(sql, type, ownerToken, outsiderToken);
            await using var app = Host(new Dictionary<ProviderType, IOASISStorageProvider>
            {
                [type] = provider
            }, outbox, authority, secret, nativeTextEndpoints: true, configureTextServices: services =>
            {
                services.AddSingleton(sp => new CqlHostedSources(
                    (PricedStorageAdmissionFactory)sp.GetRequiredService<IPreparedStorageAdmissionFactory>(),
                    new ConcreteHostedCatalogue(provider), sp.GetRequiredService<ILogger<CqlHostedSources>>()));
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
                Assert.AreEqual(type.ToString(), source.Provider);
                Assert.IsTrue(source.Available, source.ErrorCode);
                var server = app.Services.GetRequiredService<IServer>();
                var address = server.Features.Get<IServerAddressesFeature>()!.Addresses.Single();
                using var client = new HttpClient { BaseAddress = new Uri(address), Timeout = TimeSpan.FromSeconds(20) };
                async Task<Dictionary<Guid, string>> Query(string? token, bool ask = false)
                {
                    using var request = new HttpRequestMessage(HttpMethod.Post,
                        ask ? CqlTextMiddleware.AskPath : CqlTextMiddleware.SqlPath)
                    {
                        Content = ask ? JsonContent.Create(new { question = "Show the two concrete records I can read." })
                            : JsonContent.Create(new { query = sql })
                    };
                    request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
                    if (token != null)
                        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                    using var response = await client.SendAsync(request);
                    var body = await response.Content.ReadAsStringAsync();
                    if (token == null)
                    {
                        Assert.AreEqual(HttpStatusCode.Unauthorized, response.StatusCode, body);
                        return new Dictionary<Guid, string>();
                    }
                    Assert.AreEqual(HttpStatusCode.OK, response.StatusCode, body);
                    Assert.AreEqual("data/query-cql/projection", response.Headers.GetValues("X-OASIS-CQL-Path").Single());
                    var operationId = response.Headers.GetValues("X-OASIS-Operation-Id").Single();
                    var operation = await outbox.GetAsync(operationId, CancellationToken.None);
                    Assert.AreEqual("settled", operation.State);
                    Assert.AreEqual(1, operation.ProviderAttempts.Count);
                    Assert.AreEqual(1, operation.Receipts.Count);
                    using var json = JsonDocument.Parse(body);
                    return json.RootElement.GetProperty("result").GetProperty("rows").EnumerateArray()
                        .ToDictionary(row => row[0].GetGuid(), row => row[1].GetString()!);
                }

                Assert.AreEqual(0, (await Query(null)).Count);
                Assert.AreEqual(0, authority.Started.Count);
                var ownerRows = await Query(ownerToken);
                CollectionAssert.AreEquivalent(new[] { publicId, privateId }, ownerRows.Keys.ToArray());
                Assert.AreEqual("physical-text", ownerRows[publicId]);
                Assert.AreEqual("physical-flag", ownerRows[privateId]);
                var outsiderRows = await Query(outsiderToken);
                CollectionAssert.AreEqual(new[] { publicId }, outsiderRows.Keys.ToArray());
                Assert.AreEqual("physical-text", outsiderRows[publicId]);
                Assert.AreEqual(0, (await Query(null, ask: true)).Count);
                Assert.AreEqual(0, draft.Requests);
                Assert.AreEqual(2, authority.Started.Count);
                CollectionAssert.AreEquivalent(ownerRows.ToArray(), (await Query(ownerToken, ask: true)).ToArray());
                CollectionAssert.AreEquivalent(outsiderRows.ToArray(), (await Query(outsiderToken, ask: true)).ToArray());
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
                Assert.AreEqual("settled", (await outbox.GetAsync(operationId, CancellationToken.None)).State,
                    "Preserve uncertain owned usage evidence.");
            await mongo.DropDatabaseAsync(database);
            using var after = await mongo.ListDatabaseNamesAsync();
            Assert.IsFalse((await after.ToListAsync()).Contains(database));
        }
        return true;
    }
}
