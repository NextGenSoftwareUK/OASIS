using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.Providers.VercelKVOASIS.UnitTests;

/// <summary>Runs the provider over real HTTP against a small in-process Upstash REST endpoint (SET/GET/DEL/SCAN/PING
/// with Redis semantics), so the request building, the media type, the native CQL entry point and the error paths run for real.</summary>
[TestClass]
public class VercelKVNativeCqlTests
{
    private sealed class RestServer : IDisposable
    {
        private readonly HttpListener _listener = new();
        private readonly Dictionary<string, string> _store = new();
        public string Url { get; }
        public List<string?> ContentTypes { get; } = new();
        public bool FailEveryCommand { get; set; }

        public RestServer()
        {
            var port = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
            port.Start();
            var number = ((IPEndPoint)port.LocalEndpoint).Port;
            port.Stop();
            Url = $"http://localhost:{number}/";
            _listener.Prefixes.Add(Url);
            _listener.Start();
            _ = Task.Run(Loop);
        }

        private async Task Loop()
        {
            while (_listener.IsListening)
            {
                HttpListenerContext context;
                try { context = await _listener.GetContextAsync(); } catch { return; }
                using var reader = new StreamReader(context.Request.InputStream, Encoding.UTF8);
                var command = JsonSerializer.Deserialize<string[]>(await reader.ReadToEndAsync())!;
                lock (ContentTypes) ContentTypes.Add(context.Request.ContentType);
                string body;
                if (FailEveryCommand) { context.Response.StatusCode = 400; body = "{\"error\":\"ERR denied\"}"; }
                else body = Execute(command);
                var bytes = Encoding.UTF8.GetBytes(body);
                context.Response.ContentType = "application/json";
                await context.Response.OutputStream.WriteAsync(bytes);
                context.Response.Close();
            }
        }

        private string Execute(string[] command)
        {
            switch (command[0])
            {
                case "PING": return "{\"result\":\"PONG\"}";
                case "SET": lock (_store) _store[command[1]] = command[2]; return "{\"result\":\"OK\"}";
                case "DEL": lock (_store) _store.Remove(command[1]); return "{\"result\":1}";
                case "GET":
                    lock (_store) return _store.TryGetValue(command[1], out var value)
                        ? JsonSerializer.Serialize(new { result = value }) : "{\"result\":null}";
                case "SCAN":
                    var prefix = command[3].Replace("\\", "").TrimEnd('*');
                    lock (_store) return JsonSerializer.Serialize(new { result = new object[] { "0", _store.Keys.Where(k => k.StartsWith(prefix, StringComparison.Ordinal)).ToArray() } });
                default: return "{\"error\":\"ERR unknown command\"}";
            }
        }

        public void Dispose() { _listener.Stop(); _listener.Close(); }
    }

    private static CosmicQueryPlan<Holon> Plan(VercelKVOASIS provider, Guid actor, params Guid[] ids)
    {
        var query = CosmicQuery<Holon>.Create(CosmicQueryScope.Named(ProviderType.VercelKVOASIS).Result)
            .WithReadAccess(CosmicQueryReadAccess.AuthoritativeRecords(actor, ProviderType.VercelKVOASIS, ids).Result).Result
            .Where(row => ids.Contains(row.Id));
        var planned = CosmicQueryPlanner.Plan(query.Result, ProviderType.VercelKVOASIS,
            new[] { new CosmicQueryTarget(ProviderType.VercelKVOASIS, provider.QueryCapabilities) });
        Assert.IsFalse(planned.IsError, planned.Message);
        return planned.Result;
    }

    [TestMethod]
    public void ProviderReportsVercelKVAndTheBoundedIdentityCapabilities()
    {
        using var provider = new VercelKVOASIS("https://kv.invalid", "token");
        Assert.AreEqual(ProviderType.VercelKVOASIS, provider.QueryProviderType);
        Assert.AreSame(BoundedIdentityCqlCompiler.Capabilities, provider.QueryCapabilities);
    }

    [TestMethod]
    public void MissingUrlOrTokenIsRejected()
    {
        Assert.ThrowsException<ArgumentException>(() => new VercelKVOASIS(" ", "token"));
        Assert.ThrowsException<ArgumentException>(() => new VercelKVOASIS("https://kv.invalid", ""));
    }

    [TestMethod]
    public async Task PublicHolonIsFoundNativelyAndEveryCommandSendsAnExactJsonMediaType()
    {
        using var server = new RestServer();
        using var provider = new VercelKVOASIS(server.Url, "token");
        var activated = await provider.ActivateProviderAsync();
        Assert.IsFalse(activated.IsError, activated.Message);

        var owner = Guid.NewGuid();
        var holon = new Holon { Id = Guid.NewGuid(), Name = "identity", IsPublic = true, CreatedByAvatarId = owner };
        var saved = await provider.SaveHolonAsync(holon, saveChildren: false);
        Assert.IsFalse(saved.IsError, saved.Message);

        var result = await provider.ExecuteCosmicQueryAsync(Plan(provider, owner, holon.Id, Guid.NewGuid()));
        Assert.IsFalse(result.IsError, result.Message);
        Assert.AreEqual(holon.Id, result.Result.Single().Id);

        var keys = await provider.LoadAllHolonsAsync();
        Assert.IsFalse(keys.IsError, keys.Message);
        Assert.IsTrue(keys.Result.Any(h => h.Id == holon.Id));

        var deleted = await provider.DeleteHolonAsync(holon.Id);
        Assert.IsFalse(deleted.IsError, deleted.Message);

        lock (server.ContentTypes)
        {
            Assert.IsTrue(server.ContentTypes.Count >= 4);
            CollectionAssert.AreEqual(Enumerable.Repeat("application/json", server.ContentTypes.Count).ToArray(), server.ContentTypes.ToArray());
        }
    }

    [TestMethod]
    public async Task AnInactiveProviderIsRejectedByTheNativeQuery()
    {
        using var provider = new VercelKVOASIS("https://kv.invalid", "token");
        var result = await provider.ExecuteCosmicQueryAsync(Plan(provider, Guid.NewGuid(), Guid.NewGuid()));
        Assert.AreEqual("CQL_PROVIDER_INACTIVE", result.ErrorCode);
    }

    [TestMethod]
    public async Task ARejectedCommandFailsActivationWithTheServerMessage()
    {
        using var server = new RestServer { FailEveryCommand = true };
        using var provider = new VercelKVOASIS(server.Url, "token");
        var activated = await provider.ActivateProviderAsync();
        Assert.IsTrue(activated.IsError);
        StringAssert.Contains(activated.Message + activated.Exception, "ERR denied");
    }
}
