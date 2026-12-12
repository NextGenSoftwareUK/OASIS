using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.UpstashOASIS.IntegrationTests;

/// <summary>
/// Native data import against an Upstash-compatible REST proxy over a disposable Redis
/// (OASIS_UPSTASH_NATIVE_IMPORT_TOKEN, 127.0.0.1:18079). Not Upstash itself.
/// </summary>
[TestClass]
[DoNotParallelize]
public class UpstashNativeDataImportTests
{
    private static readonly string? Token = Environment.GetEnvironmentVariable("OASIS_UPSTASH_NATIVE_IMPORT_TOKEN");
    private const string Url = "http://127.0.0.1:18079/";

    private NativeConnection Connection(string? token = null) => new() { ["url"] = Url, ["token"] = token ?? Token!, ["patterns"] = "user:*,queue:*" };

    [TestMethod]
    public async Task ImportsAnotherApplicationsKeys()
    {
        if (string.IsNullOrEmpty(Token)) Assert.Inconclusive("No disposable Upstash REST proxy configured.");
        using var admin = new HttpClient { BaseAddress = new Uri(Url) };
        admin.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Token);
        async Task Run(params string[] command)
        {
            using var content = new StringContent(JsonSerializer.Serialize(command), Encoding.UTF8);
            content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
            using var response = await admin.PostAsync("", content);
            Assert.IsTrue(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        }
        var previous = NativeConnectionGuard.AllowPrivateOverride;
        NativeConnectionGuard.AllowPrivateOverride = true;
        var keys = new[] { "user:1", "user:2", "user:json", "queue:list", "queue:set", "queue:rank" };
        try
        {
            await Run("HSET", "user:1", "name", "n1");
            await Run("HSET", "user:2", "name", "n2");
            await Run("SET", "user:json", "{\"name\":\"Ada\",\"age\":36}");
            await Run("RPUSH", "queue:list", "a", "b");
            await Run("SADD", "queue:set", "z", "a");
            await Run("ZADD", "queue:rank", "1.5", "ada");

            // OASIS_UPSTASH_NATIVE_IMPORT_PRODUCT=VercelKV runs the same reader through that provider identity.
            var product = Environment.GetEnvironmentVariable("OASIS_UPSTASH_NATIVE_IMPORT_PRODUCT") ?? "Upstash";
            NextGenSoftware.OASIS.API.Core.Interfaces.INativeDataImportProvider reader = product == "VercelKV"
                ? new global::NextGenSoftware.OASIS.API.Providers.VercelKVOASIS.VercelKVOASIS("https://reader.invalid", "unused")
                : new UpstashOASIS("https://reader.invalid", "unused");
            Assert.AreEqual(product + "OASIS", reader.NativeDataProviderType.ToString());
            var sources = await reader.ListNativeDataSourcesAsync(Connection());
            Assert.IsFalse(sources.IsError, sources.Message);
            CollectionAssert.AreEqual(new[] { "user:*", "queue:*" }, sources.Result.Select(source => source.Name).ToArray());

            var records = new List<NativeRecord>();
            string token = null!;
            do
            {
                var page = await reader.ReadNativeRecordsAsync("user:*", token, 1, Connection());
                Assert.IsFalse(page.IsError, page.Message);
                records.AddRange(page.Result.Records);
                token = page.Result.ContinuationToken;
                Assert.IsTrue(records.Count <= 3, "paging did not advance");
            } while (token != null);
            CollectionAssert.AreEqual(new[] { "user:1", "user:2", "user:json" }, records.Select(record => record.NativeKey).ToArray());
            Assert.AreEqual("n1", records[0].Fields["name"]);
            Assert.AreEqual(36L, records[2].Fields["age"]);

            var queues = await reader.ReadNativeRecordsAsync("queue:*", null!, 10, Connection());
            Assert.IsFalse(queues.IsError, queues.Message);
            var byKey = queues.Result.Records.ToDictionary(record => record.NativeKey, record => (string)record.Fields["value"]);
            Assert.AreEqual("[\"a\",\"b\"]", byKey["queue:list"]);
            Assert.AreEqual("[\"a\",\"z\"]", byKey["queue:set"]);
            Assert.AreEqual("[{\"member\":\"ada\",\"score\":\"1.5\"}]", byKey["queue:rank"]);

            var wrong = await reader.ListNativeDataSourcesAsync(Connection("not-the-token-123"));
            Assert.IsTrue(wrong.IsError);
            Assert.IsFalse(wrong.Message.Contains("not-the-token-123"));
            var own = Connection();
            own["patterns"] = "holon:*";
            Assert.AreEqual("NATIVE_IMPORT_CONNECTION_REFUSED", (await reader.ListNativeDataSourcesAsync(own)).ErrorCode);
            Assert.AreEqual("NATIVE_IMPORT_CONNECTION_REFUSED", (await reader.ListNativeDataSourcesAsync()).ErrorCode);
            NativeConnectionGuard.AllowPrivateOverride = false;
            Assert.AreEqual("NATIVE_IMPORT_CONNECTION_REFUSED", (await reader.ListNativeDataSourcesAsync(Connection())).ErrorCode);
        }
        finally
        {
            NativeConnectionGuard.AllowPrivateOverride = previous;
            await Run(new[] { "DEL" }.Concat(keys).ToArray());
        }
    }
}
