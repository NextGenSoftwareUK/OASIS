using NextGenSoftware.OASIS.Providers.TestSupport;
using Provider = global::NextGenSoftware.OASIS.API.Providers.UpstashOASIS.UpstashOASIS;

// End to end on a real Upstash database: save three holons, query them with native CQL, remove them. Any failure throws.
// The provider also needs OASIS_UPSTASH_STORAGE_KEY (its record encryption key).
static string Required(string name) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } value
    ? value : throw new InvalidOperationException(name + " is required.");
using var provider = new Provider(Required("COSMIC_REDIS_REST_URL"), Required("COSMIC_REDIS_REST_TOKEN"));
await NativeStorageCqlConformance.RunAsync(provider, Console.Out);
Console.WriteLine("PASS UpstashOASIS storage and native CQL.");
