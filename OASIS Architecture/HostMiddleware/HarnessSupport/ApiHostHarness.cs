#nullable disable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace NextGenSoftware.OASIS.API.HostMiddleware.HarnessSupport
{
    /// <summary>
    /// Runs a shipping API host in memory for a console harness: the default DNA with all storage in a temporary
    /// LocalFileOASIS store, and every layer status URL on a closed local port so no probe leaves the machine.
    /// </summary>
    internal sealed class ApiHostHarness<TProgram> where TProgram : class
    {
        private readonly HttpClient _client;
        private readonly string _callerHeader;
        private int _failures;

        private ApiHostHarness(HttpClient client, string callerHeader)
        {
            _client = client;
            _callerHeader = callerHeader;
        }

        internal void Check(bool ok, string what)
        {
            Console.WriteLine($"{(ok ? "PASS" : "FAIL")} {what}");
            if (!ok) _failures++;
        }

        internal async Task<(HttpStatusCode Status, JsonNode Body)> SendAsync(HttpMethod method, string path, Guid? caller = null, object json = null)
        {
            using HttpRequestMessage request = new HttpRequestMessage(method, path);

            if (caller.HasValue)
                request.Headers.Add(_callerHeader, caller.Value.ToString());

            if (json != null)
                request.Content = new StringContent(JsonSerializer.Serialize(json), Encoding.UTF8, "application/json");

            using HttpResponseMessage response = await _client.SendAsync(request);
            string text = await response.Content.ReadAsStringAsync();
            return (response.StatusCode, string.IsNullOrWhiteSpace(text) ? null : JsonNode.Parse(text));
        }

        /// <summary>Boots the host, runs <paramref name="checks"/> and returns the process exit code: 0 only when every check passed.</summary>
        internal static async Task<int> RunAsync(string name, IStartupFilter signedInCaller, string callerHeader,
            Func<ApiHostHarness<TProgram>, Task> checks)
        {
            Console.WriteLine($"{name} API Test Harness");
            DirectoryInfo folder = Directory.CreateTempSubdirectory($"oasis-{name.ToLowerInvariant()}-api-harness-");
            int failures = 1;

            try
            {
                foreach (string layer in new[] { "WEB4", "WEB5", "WEB6", "WEB7", "WEB8" })
                    Environment.SetEnvironmentVariable($"{layer}_API_BASE_URL", $"http://127.0.0.1:{ClosedPort()}");

                NextGenSoftware.OASIS.OASISBootLoader.OASISBootLoader.OASISDNAPath = WriteDna(folder.FullName);

                // A console app has no test content-root manifest, and the host's source folder cannot be guessed: its
                // published files are beside the harness.
                string host = typeof(TProgram).Assembly.GetName().Name.ToUpperInvariant().Replace(".", "_");
                Environment.SetEnvironmentVariable($"ASPNETCORE_TEST_CONTENTROOT_{host}", AppContext.BaseDirectory);

                using WebApplicationFactory<TProgram> factory = new WebApplicationFactory<TProgram>().WithWebHostBuilder(builder =>
                {
                    builder.UseEnvironment("Testing");
                    builder.ConfigureServices(services => services.AddTransient<IStartupFilter>(_ => signedInCaller));
                });
                using HttpClient client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });

                ApiHostHarness<TProgram> harness = new ApiHostHarness<TProgram>(client, callerHeader);
                await checks(harness);
                failures = harness._failures;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"FAIL {ex}");
            }
            finally
            {
                folder.Delete(true);
            }

            Console.WriteLine(failures == 0 ? $"{name} API harness passed" : $"{name} API harness failed");
            return failures == 0 ? 0 : 1;
        }

        private static string WriteDna(string folder)
        {
            JsonNode dna = JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "OASIS_DNA.json")));
            JsonObject storage = dna["OASIS"]["StorageProviders"].AsObject();

            foreach (string key in storage.Select(p => p.Key).ToList())
            {
                if (key.StartsWith("Auto", StringComparison.Ordinal) && (key.EndsWith("Providers", StringComparison.Ordinal) || key.StartsWith("AutoFailOverProvidersFor", StringComparison.Ordinal)))
                    storage[key] = "LocalFileOASIS";
            }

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
            TcpListener listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();
            return port;
        }
    }
}
