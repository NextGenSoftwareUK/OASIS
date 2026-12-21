// zkPassOASIS test harness: runs the real verifier on a proof from an untrusted allocator, which must be refused.
// Exit codes: 0 passed, 1 failed. No network, no keys.
using NextGenSoftware.OASIS.API.Providers.zkPassOASIS;

var provider = new zkPassOASIS();
provider.ActivateProvider();
var proof = new ZkPassEvmProof("0x00", "0x00", "0x00", "0x1111111111111111111111111111111111111111",
    "0x2222222222222222222222222222222222222222", "0x00", "0x3333333333333333333333333333333333333333", "0x00");
var r = provider.Verify(proof, "0x00", "0x1111111111111111111111111111111111111111");
var ok = r.IsError && !r.Result;
Console.WriteLine($"[{(ok ? "PASS" : "FAIL")}] Verify refuses an untrusted allocator: {r.Message}");
return ok ? 0 : 1;
