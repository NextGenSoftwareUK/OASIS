using Xunit;
using NextGenSoftware.OASIS.Providers.TestSupport;

namespace NextGenSoftware.OASIS.API.Providers.ScuttlebuttOASIS.IntegrationTests;

public sealed class ScuttlebuttNativeCqlTests
{
    // The real backend is mandatory: a missing variable fails the test instead of skipping it.
    [Fact, Trait("Category", "CosmicNativeCql")]
    public async Task SavedHolonsAreReturnedByNativeIdentityCql()
    {
        static string Required(string name) => Environment.GetEnvironmentVariable(name) ?? throw new InvalidOperationException(name + " is required.");
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(120));
        // The shipped sandbox source reads http://scuttlebutt:18904 with the key in CQL_SCUTTLEBUTT_LOCAL_STORAGE_KEY.
        var token = Required("COSMIC_SCUTTLEBUTT_NATIVE_TOKEN");
        var writer = new ScuttlebuttOASIS(Required("COSMIC_SCUTTLEBUTT_NATIVE_URL"), token,
            Convert.FromBase64String(Required("CQL_SCUTTLEBUTT_LOCAL_STORAGE_KEY")));
        await NativeStorageCqlConformance.RunAsync(writer,
            ids => (NextGenSoftware.OASIS.API.Core.Interfaces.ICosmicQueryStorageProvider)ScuttlebuttOASIS.ForOwnedSandboxQueries(token, string.Join(",", ids.Select(id => id.ToString("D")))), Console.Out, deadline.Token);
    }
}
