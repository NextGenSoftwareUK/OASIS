using NextGenSoftware.OASIS.Providers.TestSupport;
using Provider = global::NextGenSoftware.OASIS.API.Providers.XataOASIS.XataOASIS;

// End to end on a real Xata branch: save three holons, query them with native CQL, remove them. Any failure throws.
var connection = Environment.GetEnvironmentVariable("XATA_CONNECTION_STRING");
if (string.IsNullOrWhiteSpace(connection))
    throw new InvalidOperationException("XATA_CONNECTION_STRING is required.");
await NativeStorageCqlConformance.RunAsync(new Provider(connection), Console.Out);
Console.WriteLine("PASS XataOASIS storage and native CQL.");
