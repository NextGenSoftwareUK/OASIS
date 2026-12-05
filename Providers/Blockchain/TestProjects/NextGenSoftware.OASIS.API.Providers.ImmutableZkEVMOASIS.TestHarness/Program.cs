// ImmutableZkEVMOASIS test harness: activates the real provider against an Immutable zkEVM RPC and runs real reads.
//
// Environment variables:
//   OASIS_IMMUTABLEZKEVM_PRIVATE_KEY       (required) EVM private key used to activate the provider.
//   OASIS_IMMUTABLEZKEVM_CONTRACT_ADDRESS  (required) Deployed OASIS storage contract address on Immutable zkEVM.
//   OASIS_IMMUTABLEZKEVM_RPC_URL           (optional) RPC endpoint; default https://rpc.immutable.com (mainnet, chain 13371).
//   OASIS_IMMUTABLEZKEVM_WALLET_ADDRESS    (optional) Address whose native IMX balance is read; default the zero address.
//
// Exit codes: 0 every step succeeded, 1 a step failed, 2 a required environment variable is missing.
using NextGenSoftware.OASIS.API.Core.Objects.Wallet.Requests;
using NextGenSoftware.OASIS.API.Providers.ImmutableZkEVMOASIS;

const string Prefix = "OASIS_IMMUTABLEZKEVM_";
string? Env(string name) => Environment.GetEnvironmentVariable(Prefix + name) is { Length: > 0 } v ? v : null;

foreach (var required in new[] { "PRIVATE_KEY", "CONTRACT_ADDRESS" })
    if (Env(required) == null) { Console.Error.WriteLine($"Missing required environment variable {Prefix}{required}."); return 2; }

var provider = new ImmutableZkEVMOASIS(Env("RPC_URL") ?? "https://rpc.immutable.com", Env("PRIVATE_KEY")!, Env("CONTRACT_ADDRESS")!);
var wallet = Env("WALLET_ADDRESS") ?? "0x0000000000000000000000000000000000000000";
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
await Step("GetBalanceAsync", async () => { var r = await provider.GetBalanceAsync(new GetWeb3WalletBalanceRequest { WalletAddress = wallet }); return (r.IsError, r.IsError ? r.Message : $"{wallet} holds {r.Result} IMX"); });
await Step("LoadAllHolonsAsync", async () => { var r = await provider.LoadAllHolonsAsync(loadChildren: false); return (r.IsError, r.IsError ? r.Message : $"{r.Result?.Count() ?? 0} holons in the storage contract"); });
await Step("DeActivateProviderAsync", async () => { var r = await provider.DeActivateProviderAsync(); return (r.IsError || provider.IsProviderActivated, r.Message ?? "deactivated"); });

Console.WriteLine(ok ? "All steps succeeded." : "One or more steps failed.");
return ok ? 0 : 1;
