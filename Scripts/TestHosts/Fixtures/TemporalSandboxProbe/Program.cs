using System.Text.Json;
using Temporalio.Client;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using Provider = NextGenSoftware.OASIS.API.Providers.TemporalOASIS.TemporalOASIS;

var stage = "configuration";
try
{
    var runs = JsonSerializer.Deserialize<Dictionary<Guid, Guid>>(args[0])!;
    var workflow = runs.First();
    using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(18));
    stage = "connect";
    var client = await TemporalClient.ConnectAsync(new TemporalClientConnectOptions("temporal:7233")
    {
        Namespace = "default"
    }).WaitAsync(deadline.Token);
    stage = "describe";
    var record = await client.GetWorkflowHandle(workflow.Key.ToString("D"), workflow.Value.ToString("D"))
        .DescribeAsync(new WorkflowDescribeOptions { Rpc = new RpcOptions { CancellationToken = deadline.Token } });
    if (record.Id != workflow.Key.ToString("D") || record.RunId != workflow.Value.ToString("D") ||
        record.WorkflowType != "OasisSandboxFixture" || record.TaskQueue != "oasis-sandbox")
        throw new InvalidDataException("The native description differed from the fixture.");
    stage = "provider";
    var provider = Provider.ForOwnedSandboxQueries(runs, Guid.Parse(args[1]));
    var result = await provider.ActivateProviderAsync();
    if (result.IsError || !result.Result || provider is not ICosmicReadOnlyQueryActivation { IsQuerySourceActivated: true })
        throw result.Exception ?? new InvalidOperationException("The provider did not acknowledge activation.");
    Console.WriteLine(JsonSerializer.Serialize(new { active = true, stage }));
    return 0;
}
catch (Exception error)
{
    var parts = new List<string>();
    for (var current = error; current is not null && parts.Count < 5; current = current.InnerException)
        parts.Add(current.GetType().Name);
    var message = error.ToString();
    var categories = new Dictionary<string, bool>
    {
        ["runtime"] = message.Contains("runtime", StringComparison.OrdinalIgnoreCase),
        ["connect"] = message.Contains("connect", StringComparison.OrdinalIgnoreCase),
        ["dns"] = message.Contains("dns", StringComparison.OrdinalIgnoreCase),
        ["sqlite"] = message.Contains("sqlite", StringComparison.OrdinalIgnoreCase),
        ["guid"] = message.Contains("guid", StringComparison.OrdinalIgnoreCase),
        ["resource"] = message.Contains("resource temporarily unavailable", StringComparison.OrdinalIgnoreCase),
        ["notFound"] = message.Contains("not found", StringComparison.OrdinalIgnoreCase)
    };
    Console.WriteLine(JsonSerializer.Serialize(new { active = false, stage, parts, categories }));
    return 1;
}
