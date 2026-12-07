#nullable enable
using System.Net;
using System.Net.Sockets;
using System.Text;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.Contracts.IntegrationTests;

/// <summary>An <see cref="OASISResult{T}"/> crosses a real HTTP connection between the two supported JSON serializers.</summary>
public static class ResultOverHttp
{
    public sealed record Outcome(OASISResult<string> FromSystemText, OASISResult<string> FromNewtonsoft, string Wire);

    public static async Task<Outcome> RunAsync()
    {
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        var port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
        using var server = new HttpListener();
        server.Prefixes.Add($"http://127.0.0.1:{port}/");
        server.Start();
        var sent = new OASISResult<string>("value")
        {
            IsError = true, ErrorCode = "E42", Message = "failed", SavedCount = 3,
            Exception = new InvalidOperationException("server-only detail")
        };
        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };

        async Task<string> Exchange(string body)
        {
            var serving = Task.Run(async () =>
            {
                var context = await server.GetContextAsync();
                var bytes = Encoding.UTF8.GetBytes(body);
                context.Response.ContentType = "application/json";
                await context.Response.OutputStream.WriteAsync(bytes);
                context.Response.Close();
            });
            var received = await client.GetStringAsync($"http://127.0.0.1:{port}/");
            await serving;
            return received;
        }

        var newtonsoftWire = await Exchange(Newtonsoft.Json.JsonConvert.SerializeObject(sent));
        var systemTextWire = await Exchange(System.Text.Json.JsonSerializer.Serialize(sent));
        server.Stop();
        return new Outcome(
            System.Text.Json.JsonSerializer.Deserialize<OASISResult<string>>(newtonsoftWire)!,
            Newtonsoft.Json.JsonConvert.DeserializeObject<OASISResult<string>>(systemTextWire)!,
            newtonsoftWire + systemTextWire);
    }
}
