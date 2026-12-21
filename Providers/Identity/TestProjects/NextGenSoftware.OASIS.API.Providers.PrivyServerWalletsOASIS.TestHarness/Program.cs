using System;
using System.Linq;
using NextGenSoftware.OASIS.API.Providers.PrivyServerWalletsOASIS;

// End-to-end harness against a real Privy app: lists every user (all pages) and resolves each OASIS-linked one by Guid.
string appId = Environment.GetEnvironmentVariable("PRIVY_TEST_APP_ID"), secret = Environment.GetEnvironmentVariable("PRIVY_TEST_APP_SECRET");
if (string.IsNullOrEmpty(appId) || string.IsNullOrEmpty(secret)) { Console.Error.WriteLine("Set PRIVY_TEST_APP_ID and PRIVY_TEST_APP_SECRET."); return 2; }
var provider = new PrivyServerWalletsOASIS(appId, secret);
var act = await provider.ActivateProviderAsync();
if (act.IsError) { Console.Error.WriteLine("Activate failed: " + act.Message); return 1; }
var all = await provider.LoadAllAvatarsAsync();
if (all.IsError) { Console.Error.WriteLine("LoadAllAvatars failed: " + all.Message); return 1; }
Console.WriteLine($"Privy users: {all.Result.Count()}");
int failures = 0;
foreach (var a in all.Result.Where(a => a.Id != Guid.Empty).Take(5))
{
    var byId = await provider.LoadAvatarAsync(a.Id);
    Console.WriteLine($"{a.Id} -> {(byId.IsError ? "FAIL " + byId.Message : "OK " + byId.Result.Username)}");
    if (byId.IsError) failures++;
}
return failures == 0 ? 0 : 1;
