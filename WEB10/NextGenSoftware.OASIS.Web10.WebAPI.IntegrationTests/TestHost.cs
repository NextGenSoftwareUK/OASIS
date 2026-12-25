using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Google.Protobuf;
using Grpc.Core;
using Grpc.Net.Client;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace NextGenSoftware.OASIS.Web10.WebAPI.IntegrationTests
{
    /// <summary>
    /// The shipping WEB10 host (its real Program, middleware, controllers, GraphQL and gRPC services) in memory, booted with a
    /// copy of the default DNA whose storage is a LocalFileOASIS store in a temporary folder, so every request runs through the
    /// real managers and holon storage without any external service.
    /// </summary>
    [TestClass]
    public sealed class TestHost
    {
        private static string _folder;

        internal static WebApplicationFactory<Program> Factory { get; private set; }

        /// <summary>
        /// Points the boot loader at the test DNA. OASIS boots once per process and this assembly holds both MSTest and xUnit
        /// tests, so every host must call this before it starts, whichever framework runs first. Otherwise the default DNA
        /// boots and every request waits on a MongoDB that is not there.
        /// </summary>
        internal static void UseTestDna()
        {
            lock (typeof(TestHost))
            {
                if (_folder != null)
                    return;

                _folder = Directory.CreateTempSubdirectory("oasis-web10-host-").FullName;
                NextGenSoftware.OASIS.OASISBootLoader.OASISBootLoader.OASISDNAPath = WriteTestDna(_folder);
            }
        }

        [AssemblyInitialize]
        public static void Start(TestContext context)
        {
            // The status probes never leave the machine: every layer URL points at a closed local port.
            foreach (string layer in new[] { "WEB4", "WEB5", "WEB6", "WEB7", "WEB8" })
                Environment.SetEnvironmentVariable($"{layer}_API_BASE_URL", $"http://127.0.0.1:{ClosedPort()}");

            UseTestDna();
            Factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Testing");
                builder.ConfigureServices(services => services.AddTransient<IStartupFilter, SignedInTestCaller>());
            });

            // Starts the host, which boots OASIS from the test DNA before it serves.
            Factory.CreateClient().Dispose();
        }

        [AssemblyCleanup]
        public static void Stop()
        {
            Factory?.Dispose();
            if (_folder != null && Directory.Exists(_folder))
                Directory.Delete(_folder, true);
        }

        /// <summary>The default DNA with every storage provider list (not the on/off switches) set to LocalFileOASIS in <paramref name="folder"/>.</summary>
        private static string WriteTestDna(string folder)
        {
            JsonNode dna = JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "OASIS_DNA.json")));
            JsonObject storage = dna["OASIS"]["StorageProviders"].AsObject();

            foreach (string key in storage.Select(p => p.Key).ToList())
            {
                if (key.StartsWith("Auto", StringComparison.Ordinal) && (key.EndsWith("Providers", StringComparison.Ordinal) || key.StartsWith("AutoFailOverProvidersFor", StringComparison.Ordinal)))
                    storage[key] = "LocalFileOASIS";
            }

            // Each test class sends a few hundred requests from one address within a minute; the per-address limiter stays on
            // with room for that.
            dna["OASIS"]["Security"]["RateLimiting"]["RequestsPerWindow"] = 100000;
            storage["AutoReplicationEnabled"] = false;
            storage["AutoLoadBalanceEnabled"] = false;
            storage["LocalFileOASIS"]["StorageDirectory"] = Path.Combine(folder, "store");
            storage["LocalFileOASIS"]["FilePath"] = Path.Combine(folder, "wallets.json");

            string path = Path.Combine(folder, "OASIS_DNA.json");
            File.WriteAllText(path, dna.ToJsonString());
            return path;
        }

        private static int ClosedPort()
        {
            System.Net.Sockets.TcpListener listener = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();
            return port;
        }

        internal static HttpClient Client() =>
            Factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });

        /// <summary>Sends a REST request, signed in as <paramref name="caller"/> when given, and parses the JSON reply.</summary>
        internal static async Task<(HttpStatusCode Status, JsonNode Body)> SendAsync(HttpMethod method, string path, Guid? caller = null,
            object json = null, Guid? avatarIdHeader = null)
        {
            using HttpClient client = Client();
            using HttpRequestMessage request = new HttpRequestMessage(method, path);

            if (caller.HasValue)
                request.Headers.Add(SignedInTestCaller.Header, caller.Value.ToString());

            if (avatarIdHeader.HasValue)
                request.Headers.Add("AvatarId", avatarIdHeader.Value.ToString());

            if (json != null)
                request.Content = new StringContent(JsonSerializer.Serialize(json), Encoding.UTF8, "application/json");

            using HttpResponseMessage response = await client.SendAsync(request);
            string text = await response.Content.ReadAsStringAsync();
            return (response.StatusCode, string.IsNullOrWhiteSpace(text) ? null : JsonNode.Parse(text));
        }

        /// <summary>Posts a GraphQL document, signed in as <paramref name="caller"/> when given.</summary>
        internal static Task<(HttpStatusCode Status, JsonNode Body)> GraphQLAsync(string query, Guid? caller = null) =>
            SendAsync(HttpMethod.Post, "/graphql", caller, new { query });

        /// <summary>
        /// Calls a unary gRPC method with a hand-encoded request, so a test can send fields the current contract no longer
        /// declares (such as the retired avatar_id field 1).
        /// </summary>
        internal static async Task<TResponse> CallGrpcAsync<TResponse>(string service, string method, byte[] request,
            MessageParser<TResponse> parser, Guid? caller = null) where TResponse : class, IMessage<TResponse>
        {
            using GrpcChannel channel = GrpcChannel.ForAddress("https://localhost", new GrpcChannelOptions { HttpHandler = Factory.Server.CreateHandler() });
            Method<byte[], TResponse> rpc = new Method<byte[], TResponse>(MethodType.Unary, service, method,
                Marshallers.Create<byte[]>(bytes => bytes, bytes => bytes),
                Marshallers.Create<TResponse>(message => message.ToByteArray(), parser.ParseFrom));
            Metadata headers = new Metadata();

            if (caller.HasValue)
                headers.Add(SignedInTestCaller.Header, caller.Value.ToString());

            return await channel.CreateCallInvoker().AsyncUnaryCall(rpc, null, new CallOptions(headers), request).ResponseAsync;
        }

        /// <summary>The request's bytes preceded by string field 1 holding <paramref name="avatarId"/>.</summary>
        internal static byte[] WithAvatarIdField(Guid avatarId, IMessage request)
        {
            using MemoryStream stream = new MemoryStream();
            CodedOutputStream output = new CodedOutputStream(stream);
            output.WriteTag(1, WireFormat.WireType.LengthDelimited);
            output.WriteString(avatarId.ToString());
            output.Flush();
            request.WriteTo(stream);
            return stream.ToArray();
        }
    }
}
