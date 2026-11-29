var nodeId = Environment.GetEnvironmentVariable("Supervisor__NodeId");
if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true" ||
    nodeId is null || !nodeId.StartsWith("onode_bridge_", StringComparison.Ordinal) ||
    !int.TryParse(Environment.GetEnvironmentVariable("PORT"), out var port) || port is < 1025 or > 65535)
{
    throw new InvalidOperationException("An owned supervisor and isolated port are required.");
}

var builder = WebApplication.CreateBuilder();
builder.WebHost.UseUrls($"http://127.0.0.1:{port}");
var app = builder.Build();
app.MapGet("/api/v1/onode/status", () => Results.Ok());
app.MapGet("/identity", () => new { nodeId, pid = Environment.ProcessId });
app.Run();
