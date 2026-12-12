// MoralisOASIS test harness: activates the real provider against the Moralis Web3 Data API and runs real reads.
//
// Environment variables:
//   OASIS_MORALIS_API_KEY       (required) Moralis Web3 Data API key.
//   OASIS_MORALIS_BASE_URL      (optional) API base URL; default https://deep-index.moralis.io/api/v2.
//   OASIS_MORALIS_CHAIN         (optional) Moralis chain name; default eth.
//   OASIS_MORALIS_NFT_CONTRACT  (optional) NFT contract whose metadata is read; default the BAYC contract on Ethereum.
//
// Exit codes: 0 every step succeeded, 1 a step failed, 2 a required environment variable is missing.
using NextGenSoftware.OASIS.API.Providers.MoralisOASIS;

const string Prefix = "OASIS_MORALIS_";
string? Env(string name) => Environment.GetEnvironmentVariable(Prefix + name) is { Length: > 0 } v ? v : null;

if (Env("API_KEY") == null) { Console.Error.WriteLine($"Missing required environment variable {Prefix}API_KEY."); return 2; }

var provider = new MoralisOASIS(Env("API_KEY")!, Env("BASE_URL") ?? "https://deep-index.moralis.io/api/v2", "", Env("CHAIN") ?? "eth");
var contract = Env("NFT_CONTRACT") ?? "0xBC4CA0EdA7647A8aB7C2061c2E118A18a936f13D";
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
await Step("LoadOnChainNFTDataAsync", async () => { var r = await provider.LoadOnChainNFTDataAsync(contract); return (r.IsError || r.Result == null, r.IsError || r.Result == null ? r.Message : $"{r.Result.Title} ({r.Result.Symbol})"); });
await Step("DeActivateProviderAsync", async () => { var r = await provider.DeActivateProviderAsync(); return (r.IsError || provider.IsProviderActivated, r.Message ?? "deactivated"); });

Console.WriteLine(ok ? "All steps succeeded." : "One or more steps failed.");
return ok ? 0 : 1;
