using System;
using NextGenSoftware.OASIS.API.Providers.PolygonIDOASIS;

// End-to-end harness: generate a Polygon ID (Baby Jubjub) key pair through the provider and re-derive it.
// Optional argument: issuer node URL, to also activate the provider and list credential schemas.
var provider = new PolygonIDOASIS(args.Length > 0 ? args[0] : "");
var kp = await provider.GenerateKeyPairAsync();
if (kp.IsError) { Console.Error.WriteLine("GenerateKeyPair failed: " + kp.Message); return 1; }

var pub = BabyJubJub.PublicKey(Convert.FromHexString(kp.Result.PrivateKey));
bool ok = BabyJubJub.OnCurve(pub) && Convert.ToHexString(BabyJubJub.Compress(pub)).ToLowerInvariant() == kp.Result.PublicKey;
Console.WriteLine($"Public key (iden3 packed): {kp.Result.PublicKey}");
Console.WriteLine($"Public key (x,y):          {kp.Result.WalletAddressLegacy}");
Console.WriteLine(ok ? "PASS: key pair re-derives and lies on Baby Jubjub" : "FAIL: key pair inconsistent");
if (!ok) return 2;

if (args.Length > 0)
{
    var act = await provider.ActivateProviderAsync();
    Console.WriteLine(act.IsError ? "Activate failed: " + act.Message : "Provider activated against " + args[0]);
    if (act.IsError) return 3;
}
return 0;
