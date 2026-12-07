using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using Newtonsoft.Json;
using NextGenSoftware.OASIS.API.Core.Configuration;
using NextGenSoftware.OASIS.API.DNA;

namespace NextGenSoftware.OASIS.Layers.HostTests;

/// <summary>
/// Starts a layer WebAPI as its own process, with a DNA that configures only the local file provider and requires an API
/// key, and calls it over HTTP.
/// </summary>
public static class LayerHost
{
    public sealed record Outcome(HttpStatusCode Health, bool SecurityHeaders, string Swagger, HttpStatusCode WithoutKey);

    public static async Task<Outcome> RunAsync(string assemblyName, string protectedRoute,
        string healthRoute = "health", string swaggerDocument = "v1")
    {
        var data = Directory.CreateTempSubdirectory("oasis-layer-it-");
        var dna = new OASISDNA();
        dna.OASIS.Logging = new LoggingSettings { LoggingFramework = "Default", LogPath = data.FullName, LogFileName = "oasis.log" };
        dna.OASIS.ErrorHandling = new ErrorHandlingSettings();
        dna.OASIS.Security = new SecuritySettings
        {
            SecretKey = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(48)),
            RequireApiKey = true, ApiKey = Guid.NewGuid().ToString("N")
        };
        dna.OASIS.Email = new EmailSettings();
        dna.OASIS.OASISHyperDriveConfig = new OASISHyperDriveConfig();
        dna.OASIS.StorageProviders = new StorageProviderSettings
        {
            AutoFailOverProviders = "LocalFileOASIS", AutoLoadBalanceProviders = "LocalFileOASIS",
            AutoReplicationProviders = "LocalFileOASIS", OASISProviderBootType = "Hot",
            LocalFileOASIS = new LocalFileOASISSettings { StorageDirectory = data.FullName, FilePath = Path.Combine(data.FullName, "wallets.json") }
        };
        // The host reads OASIS_DNA.json beside its assembly: this test's own output folder.
        await File.WriteAllTextAsync(Path.Combine(AppContext.BaseDirectory, "OASIS_DNA.json"), JsonConvert.SerializeObject(dna));

        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        var port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
        var start = new ProcessStartInfo("dotnet") { WorkingDirectory = AppContext.BaseDirectory, UseShellExecute = false };
        start.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, assemblyName + ".dll"));
        start.Environment["PORT"] = port.ToString();
        start.Environment["ASPNETCORE_ENVIRONMENT"] = "Testing";
        start.Environment.Remove("OASIS_API_KEY");
        start.Environment.Remove("OASIS_DNA_JSON");
        using var process = Process.Start(start)!;
        try
        {
            using var client = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{port}/"), Timeout = TimeSpan.FromSeconds(30) };
            var deadline = DateTime.UtcNow.AddSeconds(120);
            HttpResponseMessage? health = null;
            while (health is null)
            {
                if (process.HasExited) throw new InvalidOperationException($"The host exited with code {process.ExitCode}.");
                if (DateTime.UtcNow > deadline) throw new TimeoutException("The host did not answer within 120 seconds.");
                try { health = await client.GetAsync(healthRoute); }
                catch (HttpRequestException) { await Task.Delay(500); }
            }
            var swagger = await client.GetStringAsync($"swagger/{swaggerDocument}/swagger.json");
            using var refused = await client.GetAsync(protectedRoute.TrimStart('/'));
            return new Outcome(health.StatusCode, health.Headers.Contains("X-Content-Type-Options"), swagger, refused.StatusCode);
        }
        finally
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync();
            data.Delete(true);
        }
    }
}
