// NATSJetStreamOASIS test harness: activates the real provider against its real endpoint, runs representative
// operations, prints each result and deactivates. Exit codes: 0 all steps passed, 1 a step failed,
// 2 a required environment variable is missing. No funds are spent.
//
// Environment variables:
//   OASIS_NATSJETSTREAM_URL (required) - NATS server URL, e.g. nats://127.0.0.1:4222 (JetStream enabled)
//   OASIS_NATSJETSTREAM_BUCKET - key-value bucket (default oasis_harness)
using System;
using System.Linq;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Providers.NATSJetStreamOASIS;

var missing = new[] { "OASIS_NATSJETSTREAM_URL" }.Where(v => string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(v))).ToArray();
if (missing.Length > 0)
{
    Console.Error.WriteLine("Missing required environment variable(s): " + string.Join(", ", missing));
    return 2;
}

var failures = 0;
void Report(string step, bool ok, string? detail)
{
    Console.WriteLine($"[{(ok ? "PASS" : "FAIL")}] {step}: {detail}");
    if (!ok) failures++;
}
static string Env(string name) => Environment.GetEnvironmentVariable(name)!;

var holonId = Guid.NewGuid();
var provider = new NATSJetStreamOASIS(Env("OASIS_NATSJETSTREAM_URL"), Environment.GetEnvironmentVariable("OASIS_NATSJETSTREAM_BUCKET") ?? "oasis_harness");
var activated = await provider.ActivateProviderAsync();
Report("ActivateProviderAsync", !activated.IsError && activated.Result, activated.Message);
if (!activated.IsError && activated.Result)
{
    {
        var r = await provider.SaveHolonAsync(new Holon { Id = holonId, Name = "OASIS NATS harness" }, saveChildren: false);
        Report("SaveHolonAsync writes a holon", !r.IsError && r.Result != null && r.Result.Id == holonId, r.Message);
    }
    {
        var r = await provider.LoadHolonAsync(holonId, loadChildren: false);
        Report("LoadHolonAsync reads it back", !r.IsError && r.Result != null && r.Result.Name == "OASIS NATS harness", r.Message);
    }
    {
        var r = await provider.DeleteHolonAsync(holonId);
        Report("DeleteHolonAsync removes it", !r.IsError, r.Message);
    }
}
var deactivated = await provider.DeActivateProviderAsync();
Report("DeActivateProviderAsync", !deactivated.IsError && deactivated.Result, deactivated.Message);

Console.WriteLine(failures == 0 ? "NATSJetStreamOASIS harness: all steps passed." : $"NATSJetStreamOASIS harness: {failures} step(s) failed.");
return failures == 0 ? 0 : 1;
