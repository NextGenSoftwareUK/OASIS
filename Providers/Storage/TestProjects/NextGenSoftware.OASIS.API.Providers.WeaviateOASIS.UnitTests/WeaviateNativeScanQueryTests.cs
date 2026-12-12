using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;

namespace NextGenSoftware.OASIS.API.Providers.WeaviateOASIS.UnitTests;

/// <summary>The bounded exact scan that gives Weaviate, Meilisearch, Typesense, Milvus, Zilliz, Pinecone and BigQuery virtual mappings.</summary>
[TestClass]
public class WeaviateNativeScanQueryTests
{
    private sealed class Server : HttpMessageHandler
    {
        private readonly Func<string, string> _answer;
        public int Requests;
        public Server(Func<string, string> answer) { _answer = answer; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests++;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            { Content = new StringContent(_answer(request.RequestUri!.PathAndQuery), Encoding.UTF8, "application/json") });
        }
    }

    private static string Id(int n) => $"00000000-0000-0000-0000-{n:D12}";

    private static NativeConnection Connection() =>
        new NativeConnection(new Dictionary<string, string> { ["url"] = "https://weaviate.example/", ["apiKey"] = "k" });

    private static WeaviateOASIS Reader(Server server) =>
        new WeaviateOASIS("http://localhost:8080") { NativeConnectionHandler = () => server };

    private static async Task<string[]> Keys(WeaviateOASIS reader, NativeRecordFilter filter, int limit = 10)
    {
        var found = await reader.QueryNativePredicateRecordsAsync("Shop", new[] { filter }, new[] { "name" }, limit, Connection());
        Assert.IsFalse(found.IsError, found.Message);
        return found.Result.Select(record => record.NativeKey).ToArray();
    }

    private static string Objects(params string[] properties) =>
        "{\"objects\":[" + string.Join(",", properties.Select((p, i) => "{\"id\":\"" + Id(i + 1) + "\",\"properties\":" + p + "}")) + "]}";

    [TestMethod]
    public async Task PredicatesAreExactAndAMissingOrDifferentlyTypedFieldDoesNotSatisfyThem()
    {
        var body = Objects(
            "{\"name\":\"Alpha\",\"n\":5,\"on\":true,\"at\":\"2026-01-02T00:00:00Z\"}",
            "{\"name\":\"alpha\",\"n\":10}",
            "{\"n\":15}",
            "{\"name\":\"Beta\",\"n\":\"x\"}",
            "{\"name\":\"Alphabet\",\"n\":2.5}");
        var reader = Reader(new Server(path => path.Contains("after=") ? "{\"objects\":[]}" : body));
        Func<string, CosmicQueryComparisonOperator, object, NativeRecordFunction, NativeRecordFilter> f =
            (field, op, value, function) => new NativeRecordFilter(field, op, value, function);
        string[] Ids(params int[] numbers) => numbers.Select(Id).ToArray();

        CollectionAssert.AreEqual(Ids(1), await Keys(reader, f("name", CosmicQueryComparisonOperator.Equal, "Alpha", NativeRecordFunction.None)));
        CollectionAssert.AreEqual(Ids(2, 3, 4, 5), await Keys(reader, f("name", CosmicQueryComparisonOperator.NotEqual, "Alpha", NativeRecordFunction.None)));
        CollectionAssert.AreEqual(Ids(2, 3), await Keys(reader, f("n", CosmicQueryComparisonOperator.GreaterThan, 5, NativeRecordFunction.None)));
        CollectionAssert.AreEqual(Ids(1, 2, 3), await Keys(reader, f("n", CosmicQueryComparisonOperator.GreaterThanOrEqual, 5, NativeRecordFunction.None)));
        CollectionAssert.AreEqual(Ids(5), await Keys(reader, f("n", CosmicQueryComparisonOperator.LessThan, 5, NativeRecordFunction.None)));
        CollectionAssert.AreEqual(Ids(5), await Keys(reader, f("n", CosmicQueryComparisonOperator.Equal, 2.5, NativeRecordFunction.None)));
        CollectionAssert.AreEqual(Ids(1), await Keys(reader, f("on", CosmicQueryComparisonOperator.Equal, true, NativeRecordFunction.None)));
        CollectionAssert.AreEqual(Ids(1, 5), await Keys(reader, f("name", CosmicQueryComparisonOperator.Equal, "Alpha", NativeRecordFunction.StartsWith)));
        CollectionAssert.AreEqual(Ids(5), await Keys(reader, f("name", CosmicQueryComparisonOperator.Equal, "bet", NativeRecordFunction.EndsWith)));
        CollectionAssert.AreEqual(Ids(1, 2, 5), await Keys(reader, f("name", CosmicQueryComparisonOperator.Equal, "lph", NativeRecordFunction.Contains)));
        CollectionAssert.AreEqual(Ids(1, 2, 5), await Keys(reader, f("name", CosmicQueryComparisonOperator.GreaterThanOrEqual, 5L, NativeRecordFunction.Utf16Length)));
        CollectionAssert.AreEqual(Ids(1), await Keys(reader, f("at", CosmicQueryComparisonOperator.Equal, new DateTime(2026, 1, 2, 0, 0, 0, DateTimeKind.Utc), NativeRecordFunction.None)));
        CollectionAssert.AreEqual(Ids(1, 2), await Keys(reader, f("n", CosmicQueryComparisonOperator.GreaterThanOrEqual, 5, NativeRecordFunction.None), 2));
    }

    [TestMethod]
    public async Task TheScanStopsAtItsBoundWithAnErrorInsteadOfAnAnswerFromPartOfTheData()
    {
        var server = new Server(path =>
        {
            var after = path.Contains("after=") ? int.Parse(path[(path.LastIndexOf('-') + 1)..], CultureInfo.InvariantCulture) : 0;
            return "{\"objects\":[" + string.Join(",", Enumerable.Range(after + 1, 200)
                .Select(n => "{\"id\":\"" + Id(n) + "\",\"properties\":{\"name\":\"other\"}}")) + "]}";
        });
        var found = await Reader(server).QueryNativePredicateRecordsAsync("Shop",
            new[] { new NativeRecordFilter("name", CosmicQueryComparisonOperator.Equal, "wanted") }, new[] { "name" }, 5, Connection());
        Assert.IsTrue(found.IsError);
        Assert.AreEqual("NATIVE_QUERY_SCAN_LIMIT", found.ErrorCode);
        Assert.AreEqual(25, server.Requests, "5000 records at 200 per page");
    }

    [TestMethod]
    public async Task InvalidRequestsNeverReachTheServer()
    {
        var server = new Server(_ => "{\"objects\":[]}");
        var reader = Reader(server);
        var tooMany = Enumerable.Range(0, 9).Select(i => new NativeRecordFilter("f" + i, CosmicQueryComparisonOperator.Equal, "v")).ToArray();
        var one = new[] { new NativeRecordFilter("name", CosmicQueryComparisonOperator.Equal, "v") };
        foreach (var result in new[]
        {
            await reader.QueryNativePredicateRecordsAsync("Shop", tooMany, new[] { "name" }, 5, Connection()),
            await reader.QueryNativePredicateRecordsAsync("Shop", one, new[] { "name" }, 101, Connection()),
            await reader.QueryNativePredicateRecordsAsync("Shop", one, new[] { "name", "name" }, 5, Connection()),
            await reader.QueryNativePredicateRecordsAsync("Shop", one, new string[0], 5, Connection()),
            await reader.QueryNativePredicateRecordsAsync("Shop", new[] { new NativeRecordFilter("name", CosmicQueryComparisonOperator.Equal, "v", NativeRecordFunction.None) },
                new[] { "name" }, 5, null)
        })
            Assert.IsTrue(result.IsError);
        Assert.AreEqual(0, server.Requests);
    }
}
