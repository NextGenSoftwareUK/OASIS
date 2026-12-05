// SignProtocolOASIS test harness: activates the real provider against its real endpoint, runs representative
// operations, prints each result and deactivates. Exit codes: 0 all steps passed, 1 a step failed,
// 2 a required environment variable is missing. No funds are spent.
//
// Environment variables:
//   OASIS_SIGNPROTOCOL_RPC_URL (required) - EVM JSON-RPC endpoint hosting the SP contract
//   OASIS_SIGNPROTOCOL_CHAIN_ID (required) - chain id the RPC reports
//   OASIS_SIGNPROTOCOL_SP_ADDRESS (required) - Sign Protocol contract address
//   OASIS_SIGNPROTOCOL_PRIVATE_KEY (required) - wallet key that owns the storage schema (reads only; no transactions are sent)
//   OASIS_SIGNPROTOCOL_SCHEMA_ID (required) - registered storage schema id
//   OASIS_SIGNPROTOCOL_FROM_BLOCK (required) - block the schema was registered in
//   OASIS_SIGNPROTOCOL_ENCRYPTION_KEY (required) - 32-byte record encryption key, hex
using System;
using System.Linq;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Providers.SignProtocolOASIS;

var missing = new[] { "OASIS_SIGNPROTOCOL_RPC_URL", "OASIS_SIGNPROTOCOL_CHAIN_ID", "OASIS_SIGNPROTOCOL_SP_ADDRESS", "OASIS_SIGNPROTOCOL_PRIVATE_KEY", "OASIS_SIGNPROTOCOL_SCHEMA_ID", "OASIS_SIGNPROTOCOL_FROM_BLOCK", "OASIS_SIGNPROTOCOL_ENCRYPTION_KEY" }.Where(v => string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(v))).ToArray();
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


var provider = new SignProtocolOASIS(new SignProtocolConnection(new Uri(Env("OASIS_SIGNPROTOCOL_RPC_URL")), long.Parse(Env("OASIS_SIGNPROTOCOL_CHAIN_ID")), Env("OASIS_SIGNPROTOCOL_SP_ADDRESS"), Env("OASIS_SIGNPROTOCOL_PRIVATE_KEY"), ulong.Parse(Env("OASIS_SIGNPROTOCOL_SCHEMA_ID")), ulong.Parse(Env("OASIS_SIGNPROTOCOL_FROM_BLOCK"))), Convert.FromHexString(Env("OASIS_SIGNPROTOCOL_ENCRYPTION_KEY")));
var activated = await provider.ActivateProviderAsync();
Report("ActivateProviderAsync", !activated.IsError && activated.Result, activated.Message);
if (!activated.IsError && activated.Result)
{
    {
        var r = await provider.LoadAllHolonsAsync(loadChildren: false);
        Report("LoadAllHolonsAsync reads stored holons", !r.IsError && r.Result != null, r.IsError ? r.Message : "holons=" + r.Result.Count());
    }
}
var deactivated = await provider.DeActivateProviderAsync();
Report("DeActivateProviderAsync", !deactivated.IsError && deactivated.Result, deactivated.Message);

Console.WriteLine(failures == 0 ? "SignProtocolOASIS harness: all steps passed." : $"SignProtocolOASIS harness: {failures} step(s) failed.");
return failures == 0 ? 0 : 1;
