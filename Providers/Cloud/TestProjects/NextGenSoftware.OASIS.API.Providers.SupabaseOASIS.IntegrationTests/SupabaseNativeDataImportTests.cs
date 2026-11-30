using System.Security.Cryptography;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.SupabaseOASIS.IntegrationTests;

/// <summary>
/// Native data import against a disposable PostgREST (OASIS_SUPABASE_NATIVE_IMPORT_JWT_SECRET, 127.0.0.1:19300) whose
/// database the workflow seeds with tables "orders" and "oasis_holons".
/// </summary>
[TestClass]
[DoNotParallelize]
public class SupabaseNativeDataImportTests
{
    private static readonly string? Secret = Environment.GetEnvironmentVariable("OASIS_SUPABASE_NATIVE_IMPORT_JWT_SECRET");

    private static string Token()
    {
        static string Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var body = Url(Encoding.UTF8.GetBytes("{\"alg\":\"HS256\",\"typ\":\"JWT\"}")) + "." + Url(Encoding.UTF8.GetBytes("{\"role\":\"reader\"}"));
        return body + "." + Url(HMACSHA256.HashData(Encoding.UTF8.GetBytes(Secret!), Encoding.UTF8.GetBytes(body)));
    }

    private static NativeConnection Connection(string? key = null) => new()
        { ["url"] = "http://127.0.0.1:19300/", ["basePath"] = "", ["apiKey"] = key ?? Token() };

    [TestMethod]
    public async Task ImportsAnotherApplicationsTables()
    {
        if (string.IsNullOrEmpty(Secret)) Assert.Inconclusive("No disposable PostgREST configured.");
        var previous = NativeConnectionGuard.AllowPrivateOverride;
        NativeConnectionGuard.AllowPrivateOverride = true;
        try
        {
            var reader = new SupabaseOASIS("https://reader.invalid", "unused");
            var sources = await reader.ListNativeDataSourcesAsync(Connection());
            Assert.IsFalse(sources.IsError, sources.Message);
            CollectionAssert.AreEqual(new[] { "orders" }, sources.Result.Select(source => source.Name).ToArray());

            var records = new List<NativeRecord>();
            string token = null!;
            do
            {
                var page = await reader.ReadNativeRecordsAsync("orders", token, 1, Connection());
                Assert.IsFalse(page.IsError, page.Message);
                records.AddRange(page.Result.Records);
                token = page.Result.ContinuationToken;
            } while (token != null);
            CollectionAssert.AreEqual(new[] { "[\"a,(b)\",\"1\"]", "[\"a,(b)\",\"2\"]", "[\"c\",\"1\"]" }, records.Select(record => record.NativeKey).ToArray());
            Assert.AreEqual(1L, records[0].Fields["line"]);
            Assert.AreEqual(1.5m, records[0].Fields["total"]);
            Assert.IsNull(records[0].Fields["note"]);

            Assert.AreEqual("NATIVE_IMPORT_READ_FAILED", (await reader.ReadNativeRecordsAsync("oasis_holons", null!, 5, Connection())).ErrorCode);
            var wrong = await reader.ListNativeDataSourcesAsync(Connection("not-a-real-key-123"));
            Assert.IsTrue(wrong.IsError);
            Assert.IsFalse(wrong.Message.Contains("not-a-real-key-123"));
            Assert.AreEqual("NATIVE_IMPORT_CONNECTION_REFUSED", (await reader.ListNativeDataSourcesAsync()).ErrorCode);

            NativeConnectionGuard.AllowPrivateOverride = false;
            var internalHost = await reader.ListNativeDataSourcesAsync(new NativeConnection { ["url"] = "https://127.0.0.1:19300/", ["apiKey"] = "k-123" });
            Assert.AreEqual("NATIVE_IMPORT_CONNECTION_REFUSED", internalHost.ErrorCode);
            StringAssert.Contains(internalHost.Message, "not a public address");
        }
        finally { NativeConnectionGuard.AllowPrivateOverride = previous; }
    }
}
