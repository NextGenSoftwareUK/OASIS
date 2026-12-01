using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;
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
    private static async Task<bool> VerifyConcreteHostedSql(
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
            await using var app = Host(new Dictionary<ProviderType, IOASISStorageProvider>
            {
                [type] = provider
            }, outbox, authority, secret, nativeTextEndpoints: true);
            await app.StartAsync();
            try
            {
                var server = app.Services.GetRequiredService<IServer>();
                var address = server.Features.Get<IServerAddressesFeature>()!.Addresses.Single();
                using var client = new HttpClient { BaseAddress = new Uri(address), Timeout = TimeSpan.FromSeconds(20) };
                var sql = $"SELECT Id, Name FROM {type} WHERE Id IN ('{publicId:D}', '{privateId:D}') LIMIT 2";

                async Task<Dictionary<Guid, string>> Query(string? token)
                {
                    using var request = new HttpRequestMessage(HttpMethod.Post, CqlTextMiddleware.SqlPath)
                    {
                        Content = JsonContent.Create(new { query = sql })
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
                Assert.AreEqual(2, authority.Settlements.Count);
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
