using System.Security.Cryptography;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;

namespace NextGenSoftware.OASIS.API.Providers.SupabaseOASIS.IntegrationTests;

/// <summary>Virtual queries against the disposable PostgREST of SupabaseNativeDataImportTests (table "orders").</summary>
[TestClass]
[DoNotParallelize]
public class SupabaseVirtualQueryTests
{
    private static readonly string? Secret = Environment.GetEnvironmentVariable("OASIS_SUPABASE_NATIVE_IMPORT_JWT_SECRET");

    private static string Token()
    {
        static string Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var body = Url(Encoding.UTF8.GetBytes("{\"alg\":\"HS256\",\"typ\":\"JWT\"}")) + "." + Url(Encoding.UTF8.GetBytes("{\"role\":\"reader\"}"));
        return body + "." + Url(HMACSHA256.HashData(Encoding.UTF8.GetBytes(Secret!), Encoding.UTF8.GetBytes(body)));
    }

    [TestMethod]
    public async Task FiltersAnotherApplicationsTableInPlace()
    {
        if (string.IsNullOrEmpty(Secret)) Assert.Inconclusive("No disposable PostgREST configured.");
        var connection = new NativeConnection { ["url"] = "http://127.0.0.1:19300/", ["basePath"] = "", ["apiKey"] = Token() };
        var previous = NativeConnectionGuard.AllowPrivateOverride;
        NativeConnectionGuard.AllowPrivateOverride = true;
        try
        {
            var reader = new SupabaseOASIS("https://reader.invalid", "unused");
            async Task<int> Count(string field, object value, CosmicQueryComparisonOperator comparison = CosmicQueryComparisonOperator.Equal,
                NativeRecordFunction function = NativeRecordFunction.None)
            {
                var found = await reader.QueryNativePredicateRecordsAsync("orders",
                    new[] { new NativeRecordFilter(field, comparison, value, function) }, new[] { "note" }, 100, connection);
                Assert.IsFalse(found.IsError, found.Message);
                return found.Result.Count;
            }

            // Rows: ('a,(b)',1,note null), ('a,(b)',2,note 'x'), ('c',1,note null).
            Assert.AreEqual(2, await Count("customer", "a,(b)"));
            Assert.AreEqual(1, await Count("customer", "a,(b)", CosmicQueryComparisonOperator.NotEqual));
            Assert.AreEqual(1, await Count("line", 1, CosmicQueryComparisonOperator.GreaterThan));
            Assert.AreEqual(1, await Count("note", "x"));
            Assert.AreEqual(2, await Count("note", "x", CosmicQueryComparisonOperator.NotEqual));
            Assert.AreEqual(2, await Count("customer", ",(", function: NativeRecordFunction.Contains));
            Assert.AreEqual(1, await Count("customer", "c", function: NativeRecordFunction.StartsWith));
            Assert.AreEqual(2, await Count("customer", ")", function: NativeRecordFunction.EndsWith));
            Assert.AreEqual(0, await Count("customer", "%", function: NativeRecordFunction.Contains));
            Assert.AreEqual(2, await Count("note", "x", CosmicQueryComparisonOperator.NotEqual, NativeRecordFunction.Contains));
            Assert.AreEqual(0, await Count("customer", 5));

            var star = await reader.QueryNativePredicateRecordsAsync("orders", new[]
                { new NativeRecordFilter("customer", CosmicQueryComparisonOperator.Equal, "*", NativeRecordFunction.Contains) },
                new[] { "note" }, 5, connection);
            Assert.AreEqual("NATIVE_QUERY_INVALID", star.ErrorCode);
        }
        finally { NativeConnectionGuard.AllowPrivateOverride = previous; }
    }
}
