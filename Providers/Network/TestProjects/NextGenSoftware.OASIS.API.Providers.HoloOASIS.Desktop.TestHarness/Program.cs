using System;

// Runs one real activate, save and load round trip through the HoloOASIS.Desktop provider against a local Holochain conductor
// (Scripts/CI/chains/holo.sh). Without OASIS_HOLO_ADMIN_URI there is nothing real to run, so it fails loudly instead of passing.
var adminUri = Environment.GetEnvironmentVariable("OASIS_HOLO_ADMIN_URI");
if (string.IsNullOrWhiteSpace(adminUri))
{
    Console.Error.WriteLine("OASIS_HOLO_ADMIN_URI is required: point it at a local Holochain conductor admin websocket.");
    return 2;
}

await global::NextGenSoftware.OASIS.Providers.TestHarnessSupport.LocalChainRoundTrip.RoundTripAsync(
    new global::NextGenSoftware.OASIS.API.Providers.HoloOASIS.Desktop.HoloOASIS(adminUri, useHoloNetwork: false));
return 0;
