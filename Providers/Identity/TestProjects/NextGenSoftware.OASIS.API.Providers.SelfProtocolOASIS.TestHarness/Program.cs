// SelfProtocolOASIS test harness: activates against the real Celo mainnet RPC and checks the hub contract exists.
// Exit codes: 0 passed, 1 failed. No keys, no funds.
using NextGenSoftware.OASIS.API.Providers.SelfProtocolOASIS;

var provider = new SelfProtocolOASIS("oasis-harness-scope", "https://example.com/api/verify");
var activated = await provider.ActivateProviderAsync();
var ok = !activated.IsError && activated.Result && provider.IsProviderActivated;
Console.WriteLine($"[{(ok ? "PASS" : "FAIL")}] ActivateProviderAsync: {activated.Message}");
var deactivated = await provider.DeActivateProviderAsync();
ok &= !deactivated.IsError;
Console.WriteLine($"[{(!deactivated.IsError ? "PASS" : "FAIL")}] DeActivateProviderAsync: {deactivated.Message}");
return ok ? 0 : 1;
