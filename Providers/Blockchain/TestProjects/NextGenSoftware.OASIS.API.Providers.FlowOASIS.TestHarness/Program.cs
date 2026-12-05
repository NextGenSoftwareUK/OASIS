// FlowOASIS test harness: activates the real provider against a Flow access node and runs real reads.
//
// Environment variables:
//   OASIS_FLOW_CONTRACT_ADDRESS      (required) Account holding the OasisKv Cadence contract.
//   OASIS_FLOW_SIGNER_ADDRESS        (required) Account holding the OasisKv Admin resource.
//   OASIS_FLOW_SIGNER_PRIVATE_KEY    (required) Hex private key of the signer account.
//   OASIS_FLOW_ENCRYPTION_KEY        (required) 64 hex characters: the 32-byte record encryption key.
//   OASIS_FLOW_ACCESS_NODE           (optional) Access node REST URL; default https://rest-mainnet.onflow.org.
//   OASIS_FLOW_WALLET_ADDRESS        (optional) Account whose FLOW balance is read; default the signer address.
//
// Exit codes: 0 every step succeeded, 1 a step failed, 2 a required environment variable is missing.
using NextGenSoftware.OASIS.API.Core.Objects.Wallet.Requests;
using NextGenSoftware.OASIS.API.Providers.FlowOASIS;

const string Prefix = "OASIS_FLOW_";
string? Env(string name) => Environment.GetEnvironmentVariable(Prefix + name) is { Length: > 0 } v ? v : null;

foreach (var required in new[] { "CONTRACT_ADDRESS", "SIGNER_ADDRESS", "SIGNER_PRIVATE_KEY", "ENCRYPTION_KEY" })
    if (Env(required) == null) { Console.Error.WriteLine($"Missing required environment variable {Prefix}{required}."); return 2; }

byte[] encryptionKey;
try { encryptionKey = Convert.FromHexString(Env("ENCRYPTION_KEY")!); }
catch (FormatException) { Console.Error.WriteLine($"{Prefix}ENCRYPTION_KEY must be 64 hex characters."); return 2; }
if (encryptionKey.Length != 32) { Console.Error.WriteLine($"{Prefix}ENCRYPTION_KEY must be 64 hex characters."); return 2; }

var node = Env("ACCESS_NODE") ?? "https://rest-mainnet.onflow.org";
var provider = new FlowOASIS(node, Env("CONTRACT_ADDRESS")!, Env("SIGNER_ADDRESS")!, Env("SIGNER_PRIVATE_KEY")!, encryptionKey);
var wallet = Env("WALLET_ADDRESS") ?? Env("SIGNER_ADDRESS")!;
var ok = true;

async Task Step(string name, Func<Task<(bool IsError, string Detail)>> run)
{
    try
    {
        var (isError, detail) = await run();
        Console.WriteLine($"[{(isError ? "FAIL" : "PASS")}] {name}: {detail}");
        ok &= !isError;
    }
    catch (Exception ex) { Console.WriteLine($"[FAIL] {name}: {ex.GetType().Name}: {ex.Message}"); ok = false; }
}

await Step("ActivateProviderAsync", async () => { var r = await provider.ActivateProviderAsync(); return (r.IsError || !provider.IsProviderActivated, r.Message ?? "activated"); });
await Step("GetBalanceAsync", async () => { var r = await provider.GetBalanceAsync(new GetWeb3WalletBalanceRequest { WalletAddress = wallet }); return (r.IsError, r.IsError ? r.Message : $"{wallet} holds {r.Result} FLOW"); });
await Step("LoadAllHolonsAsync", async () => { var r = await provider.LoadAllHolonsAsync(loadChildren: false); return (r.IsError, r.IsError ? r.Message : $"{r.Result?.Count() ?? 0} holons in OasisKv"); });
await Step("GetTransactionStatusAsync (unknown id is NotFound)", async () => { var r = await provider.GetTransactionStatusAsync(new string('0', 64)); return (r.IsError || r.Result.ToString() != "NotFound", r.IsError ? r.Message : r.Result.ToString()); });
await Step("DeActivateProviderAsync", async () => { var r = await provider.DeActivateProviderAsync(); return (r.IsError || provider.IsProviderActivated, r.Message ?? "deactivated"); });

Console.WriteLine(ok ? "All steps succeeded." : "One or more steps failed.");
return ok ? 0 : 1;
