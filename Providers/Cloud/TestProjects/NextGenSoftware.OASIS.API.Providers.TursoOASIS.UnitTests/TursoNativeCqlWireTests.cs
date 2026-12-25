using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.Providers.TursoOASIS.UnitTests;

/// <summary>Runs TursoOASIS over real HTTP against an in-process libSQL pipeline endpoint (/v2/pipeline), so the
/// activation, request building, projection checks and every row-validation branch of the native CQL path execute for real.
/// The endpoint answers each statement from a per-test responder; it does not interpret SQL.</summary>
[TestClass, TestCategory("WireServer")]
public class TursoNativeCqlWireTests
{
    private sealed record Seen(string Sql, string?[] Args);

    private sealed class PipelineServer : IDisposable
    {
        private readonly HttpListener _listener = new();
        public string Url { get; }
        public List<Seen> Statements { get; } = new();
        /// <summary>Returns the libSQL "result" object for a statement.</summary>
        public Func<Seen, JsonNode?> Responder { get; set; } = _ => new JsonObject { ["cols"] = new JsonArray(), ["rows"] = new JsonArray(), ["affected_row_count"] = 0 };
        public int FailStatus { get; set; }

        public PipelineServer()
        {
            var probe = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
            probe.Start();
            var port = ((IPEndPoint)probe.LocalEndpoint).Port;
            probe.Stop();
            Url = $"http://localhost:{port}/";
            _listener.Prefixes.Add(Url);
            _listener.Start();
            _ = Task.Run(Loop);
        }

        public string? LastError { get; private set; }

        private async Task Loop()
        {
            while (_listener.IsListening)
            {
                HttpListenerContext context;
                try { context = await _listener.GetContextAsync(); } catch { return; }
                string body;
                try
                {
                    using var reader = new StreamReader(context.Request.InputStream, Encoding.UTF8);
                    var request = JsonNode.Parse(await reader.ReadToEndAsync())!;
                    var first0 = request["requests"]![0]!;
                    var kind = first0["type"]!.GetValue<string>();
                    var stmt = kind == "sequence" ? first0 : first0["stmt"]!;
                    var args = (stmt["args"] as JsonArray)?.Select(a => a?["value"]?.GetValue<string>()).ToArray() ?? Array.Empty<string?>();
                    var seen = new Seen(stmt["sql"]!.GetValue<string>(), args);
                    lock (Statements) Statements.Add(seen);
                    if (FailStatus != 0) { context.Response.StatusCode = FailStatus; body = "{}"; }
                    else
                    {
                        var result = Responder(seen);
                        JsonNode first = result == null
                            ? new JsonObject { ["type"] = "error", ["error"] = new JsonObject { ["message"] = "boom" } }
                            : kind == "sequence"
                                ? new JsonObject { ["type"] = "ok", ["response"] = new JsonObject { ["type"] = "sequence" } }
                                : new JsonObject { ["type"] = "ok", ["response"] = new JsonObject { ["type"] = "execute", ["result"] = result } };
                        JsonNode second = new JsonObject { ["type"] = "ok", ["response"] = new JsonObject { ["type"] = "close" } };
                        body = new JsonObject { ["results"] = new JsonArray(first, second) }.ToJsonString();
                    }
                }
                catch (Exception error)
                {
                    LastError = error.ToString();
                    context.Response.StatusCode = 500;
                    body = "{}";
                }
                var bytes = Encoding.UTF8.GetBytes(body);
                context.Response.ContentType = "application/json";
                await context.Response.OutputStream.WriteAsync(bytes);
                context.Response.Close();
            }
        }

        public void Dispose() { _listener.Stop(); _listener.Close(); }
    }

    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull };
    private static readonly Guid Actor = Guid.NewGuid();

    private static JsonObject Projection(params (string Id, string? Data, string Deleted)[] rows) => new()
    {
        ["cols"] = new JsonArray(Col("id"), Col("data_json"), Col("is_deleted")),
        ["rows"] = new JsonArray(rows.Select(r => (JsonNode)new JsonArray(
            Cell("text", r.Id), r.Data == null ? Cell("null", null) : Cell("text", r.Data), Cell("integer", r.Deleted))).ToArray())
    };
    private static JsonNode Col(string name) => new JsonObject { ["name"] = name };
    private static JsonNode Cell(string type, string? value) => new JsonObject { ["type"] = type, ["value"] = value };
    private static string Data(Holon holon) => JsonSerializer.Serialize(holon, Json);
    private static Holon Fruit(string name, bool deleted = false) => new() { Id = Guid.NewGuid(), Name = name, CreatedByAvatarId = Actor, DeletedDate = deleted ? DateTime.UtcNow : DateTime.MinValue };

    private static async Task<TursoOASIS> ActiveAsync(PipelineServer server)
    {
        var provider = new TursoOASIS(server.Url, "token");
        var activated = await provider.ActivateProviderAsync();
        Assert.IsFalse(activated.IsError, activated.Message + server.LastError);
        Assert.IsTrue(provider.IsProviderActivated);
        return provider;
    }

    private static CosmicQueryPlan<Holon> Plan(TursoOASIS provider, params Guid[] ids)
    {
        var query = CosmicQuery<Holon>.Create(CosmicQueryScope.Named(ProviderType.TursoOASIS).Result)
            .WithReadAccess(CosmicQueryReadAccess.AuthoritativeRecords(Actor, ProviderType.TursoOASIS, ids).Result).Result
            .Where(h => h.Name != "none");
        var planned = CosmicQueryPlanner.Plan(query.Result, ProviderType.TursoOASIS,
            new[] { new CosmicQueryTarget(ProviderType.TursoOASIS, provider.QueryCapabilities) });
        Assert.IsFalse(planned.IsError, planned.Message);
        return planned.Result;
    }

    [TestMethod, Timeout(20000)]
    public async Task ActivationCreatesTheTablesThroughThePipeline()
    {
        using var server = new PipelineServer();
        await ActiveAsync(server);
        Assert.IsTrue(server.Statements.Count >= 1);
        StringAssert.Contains(server.Statements[0].Sql, "CREATE TABLE IF NOT EXISTS oasis_holons");
    }

    [TestMethod, Timeout(20000)]
    public async Task ARejectedStatementFailsActivation()
    {
        using var server = new PipelineServer { Responder = _ => null };
        var activated = await new TursoOASIS(server.Url, "token").ActivateProviderAsync();
        Assert.IsTrue(activated.IsError);
        StringAssert.Contains(activated.Message, "Turso rejected the SQL statement");
    }

    [TestMethod, Timeout(20000)]
    public async Task AnHttpFailureFailsActivation()
    {
        using var server = new PipelineServer { FailStatus = 503 };
        var activated = await new TursoOASIS(server.Url, "token").ActivateProviderAsync();
        Assert.IsTrue(activated.IsError);
        Assert.IsFalse(new TursoOASIS(server.Url, "token").IsProviderActivated);
    }

    [TestMethod, Timeout(20000)]
    public async Task AuthorizedRowsAreReturnedWithTheirProviderKeyAndTheCompiledSqlIsSent()
    {
        using var server = new PipelineServer();
        var provider = await ActiveAsync(server);
        var apple = Fruit("Apple");
        var banana = Fruit("Banana");
        server.Responder = _ => Projection((apple.Id.ToString("D"), Data(apple), "0"), (banana.Id.ToString("D"), Data(banana), "0"));
        server.Statements.Clear();

        var result = await provider.ExecuteCosmicQueryAsync(Plan(provider, apple.Id, banana.Id));

        Assert.IsFalse(result.IsError, result.Message + result.Exception);
        CollectionAssert.AreEqual(new[] { "Apple", "Banana" }, result.Result.Select(h => h.Name).ToArray());
        Assert.IsTrue(result.IsLoaded);
        Assert.AreEqual(2, result.LoadedCount);
        Assert.AreEqual(apple.Id.ToString("D"), result.Result[0].ProviderUniqueStorageKey[ProviderType.TursoOASIS]);
        Assert.AreEqual(1, server.Statements.Count);
        StringAssert.Contains(server.Statements[0].Sql.ToLowerInvariant(), "select");
        StringAssert.Contains(server.Statements[0].Sql, "data_json");
    }

    [TestMethod, Timeout(20000)]
    public async Task AWrongProjectionFailsWithoutPublishingRows()
    {
        using var server = new PipelineServer();
        var provider = await ActiveAsync(server);
        server.Responder = _ => new JsonObject { ["cols"] = new JsonArray(Col("id")), ["rows"] = new JsonArray() };
        var result = await provider.ExecuteCosmicQueryAsync(Plan(provider, Guid.NewGuid()));
        Assert.AreEqual("CQL_QUERY_FAILED", result.ErrorCode);
        StringAssert.Contains(result.Exception!.Message, "exact native query projection");
    }

    [TestMethod, Timeout(20000)]
    public async Task ARowThatDoesNotMatchTheProjectionOrTheCanonicalRecordFails()
    {
        using var server = new PipelineServer();
        var provider = await ActiveAsync(server);
        var apple = Fruit("Apple");
        var other = Fruit("Other");
        var cases = new (string Reason, Func<JsonNode?> Result)[]
        {
            ("bad id text", () => Projection(("not-a-guid", Data(apple), "0"))),
            ("null payload", () => Projection((apple.Id.ToString("D"), null, "0"))),
            ("id differs from payload", () => Projection((other.Id.ToString("D"), Data(apple), "0"))),
            ("deleted payload", () => Projection((apple.Id.ToString("D"), Data(Fruit("Gone", deleted: true)), "1"))),
            ("short row", () => new JsonObject { ["cols"] = new JsonArray(Col("id"), Col("data_json"), Col("is_deleted")),
                ["rows"] = new JsonArray(new JsonArray(Cell("text", apple.Id.ToString("D")))) }),
        };
        foreach (var (reason, build) in cases)
        {
            server.Responder = _ => build();
            var result = await provider.ExecuteCosmicQueryAsync(Plan(provider, apple.Id));
            Assert.IsTrue(result.IsError, reason);
            Assert.AreEqual("CQL_QUERY_FAILED", result.ErrorCode, reason);
        }
    }

    [TestMethod, Timeout(20000)]
    public async Task MoreRowsThanTheBudgetFailsAsALimit()
    {
        using var server = new PipelineServer();
        var provider = await ActiveAsync(server);
        var one = Fruit("One"); var two = Fruit("Two");
        server.Responder = _ => Projection((one.Id.ToString("D"), Data(one), "0"), (two.Id.ToString("D"), Data(two), "0"));
        var result = await provider.ExecuteCosmicQueryAsync(Plan(provider, one.Id, two.Id), 1);
        Assert.AreEqual("CQL_QUERY_LIMIT", result.ErrorCode);
    }

    [TestMethod, Timeout(20000)]
    public async Task APayloadOverFourMebibytesFailsAsALimit()
    {
        using var server = new PipelineServer();
        var provider = await ActiveAsync(server);
        var big = Fruit("Big");
        big.Description = new string('x', 4 * 1024 * 1024 + 1);
        server.Responder = _ => Projection((big.Id.ToString("D"), Data(big), "0"));
        var result = await provider.ExecuteCosmicQueryAsync(Plan(provider, big.Id));
        Assert.AreEqual("CQL_QUERY_LIMIT", result.ErrorCode);
    }

    [TestMethod, Timeout(20000)]
    public async Task AnEmptyAuthorizedPageIsASuccess()
    {
        using var server = new PipelineServer();
        var provider = await ActiveAsync(server);
        server.Responder = _ => Projection();
        var result = await provider.ExecuteCosmicQueryAsync(Plan(provider, Guid.NewGuid()));
        Assert.IsFalse(result.IsError, result.Message);
        Assert.AreEqual(0, result.Result.Count);
    }
}
