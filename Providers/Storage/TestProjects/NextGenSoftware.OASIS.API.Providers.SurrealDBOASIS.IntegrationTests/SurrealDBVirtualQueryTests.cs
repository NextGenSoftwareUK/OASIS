using System.Net.Http.Headers;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;

namespace NextGenSoftware.OASIS.API.Providers.SurrealDBOASIS.IntegrationTests;

[TestClass]
[DoNotParallelize]
public class SurrealDBVirtualQueryTests
{
    private sealed class OwnedContainer : DelegatingHandler
    {
        public OwnedContainer() : base(new SocketsHttpHandler()) { }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            request.RequestUri = new UriBuilder(request.RequestUri!) { Scheme = "http", Host = "127.0.0.1", Port = 18001 }.Uri;
            return base.SendAsync(request, cancellationToken);
        }
    }

    [TestMethod]
    public async Task FiltersAnotherApplicationsTableInPlace()
    {
        var key = Environment.GetEnvironmentVariable("OASIS_SURREALDB_IMPORT_KEY");
        if (key == null) Assert.Inconclusive("Needs the owned container of surrealdb-native-import.yml.");
        var table = "virtual_" + Guid.NewGuid().ToString("N");

        using var http = new HttpClient { BaseAddress = new Uri("http://127.0.0.1:18001") };
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes("root:" + key)));
        http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        http.DefaultRequestHeaders.Add("surreal-ns", "import");
        http.DefaultRequestHeaders.Add("surreal-db", "import");
        var seeded = await http.PostAsync("sql", new StringContent(
            "DEFINE NAMESPACE IF NOT EXISTS import; DEFINE DATABASE IF NOT EXISTS import; " +
            $"CREATE {table}:a SET name = 'Ada Lovelace', age = 36, active = true; CREATE {table}:b SET name = 'Alan Turing', age = 41; " +
            $"CREATE {table}:c SET name = 7, age = 'old'; CREATE {table}:d SET tags = ['Ada Lovelace'];",
            Encoding.UTF8, "text/plain"));
        seeded.EnsureSuccessStatusCode();
        StringAssert.DoesNotMatch(await seeded.Content.ReadAsStringAsync(), new System.Text.RegularExpressions.Regex("\"ERR\""));

        var reader = new SurrealDBOASIS("http://localhost:8000", "u", "p") { NativeConnectionHandler = () => new OwnedContainer() };
        var connection = new NativeConnection(new Dictionary<string, string> { ["url"] = "https://surreal.invalid/", ["namespace"] = "import", ["database"] = "import", ["username"] = "root", ["password"] = key! });
        async Task<string> Ids(string field, object value, CosmicQueryComparisonOperator comparison = CosmicQueryComparisonOperator.Equal,
            NativeRecordFunction function = NativeRecordFunction.None)
        {
            var found = await reader.QueryNativePredicateRecordsAsync(table,
                new[] { new NativeRecordFilter(field, comparison, value, function) }, new[] { "name" }, 100, connection);
            Assert.IsFalse(found.IsError, found.Message);
            return string.Join(",", found.Result.Select(record => record.NativeKey.Substring(record.NativeKey.IndexOf(':') + 1)));
        }

        Assert.AreEqual("a", await Ids("name", "Ada Lovelace"));
        Assert.AreEqual("b,c,d", await Ids("name", "Ada Lovelace", CosmicQueryComparisonOperator.NotEqual));
        Assert.AreEqual("", await Ids("tags", "Ada Lovelace"));
        Assert.AreEqual("b", await Ids("age", 40, CosmicQueryComparisonOperator.GreaterThan));
        Assert.AreEqual("a", await Ids("age", 40, CosmicQueryComparisonOperator.LessThan));
        Assert.AreEqual("a", await Ids("active", true));
        Assert.AreEqual("a", await Ids("name", "Love", function: NativeRecordFunction.Contains));
        Assert.AreEqual("b", await Ids("name", "Al", function: NativeRecordFunction.StartsWith));
        Assert.AreEqual("b", await Ids("name", "ing", function: NativeRecordFunction.EndsWith));
        Assert.AreEqual("", await Ids("name", table + ":a"));

        var identity = await reader.QueryNativePredicateRecordsAsync(table,
            new[] { new NativeRecordFilter("id", CosmicQueryComparisonOperator.Equal, "x") }, new[] { "name" }, 5, connection);
        Assert.AreEqual("NATIVE_QUERY_INVALID", identity.ErrorCode);
    }
}
