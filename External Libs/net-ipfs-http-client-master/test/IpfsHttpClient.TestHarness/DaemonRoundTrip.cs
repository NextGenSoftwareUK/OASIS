using Ipfs.CoreApi;
using Ipfs.Http;

namespace IpfsHttpClient.TestHarness;

/// <summary>Adds text to a real IPFS daemon and reads it back. Needs OASIS_IPFS_TEST_API, e.g. http://127.0.0.1:15001.</summary>
public static class DaemonRoundTrip
{
    public static async Task<string> RunAsync()
    {
        var api = Environment.GetEnvironmentVariable("OASIS_IPFS_TEST_API");
        Require(!string.IsNullOrWhiteSpace(api), "OASIS_IPFS_TEST_API is not set; this needs a real IPFS daemon.");
        var ipfs = new IpfsClient(api);
        var text = "tess " + Guid.NewGuid();

        var added = await ipfs.FileSystem.AddTextAsync(text);
        Require(await ipfs.FileSystem.ReadAllTextAsync(added.Id) == text, "The daemon returned different content.");

        var wide = await ipfs.FileSystem.AddTextAsync(text, new AddFileOptions { Hash = "sha2-512", RawLeaves = true });
        Require(wide.Id.Hash.Algorithm.Name == "sha2-512", "The daemon did not use the chosen hash: " + wide.Id);
        Require(await ipfs.FileSystem.ReadAllTextAsync(wide.Id) == text, "The sha2-512 content read back differently.");

        return $"added and read back {added.Id} and a sha2-512 copy";
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
