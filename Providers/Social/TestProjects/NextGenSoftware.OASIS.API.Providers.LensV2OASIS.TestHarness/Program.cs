using System.Text.Json;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.Providers.LensV2OASIS;

// Reads the deployed Lens V2 contracts on Polygon through the public RPC (read only, no key)
// and runs the shared CQL walkthrough over them. Exits non-zero on any failure.
internal static class Program
{
    private static readonly string[] Contracts =
    {
        "0xdb46d1dc155634fbc732f92e853b10b288ad5a1d", // Hub
        "0xe7e7ead361f3aacd73a61a9bd6c10ca17f38e945", // Handles
        "0xd4f2f33680fccb36748fa9831851643781608844"  // Token Handle Registry
    };

    private static string Configuration(string rpcUrl, string[] addresses) => JsonSerializer.Serialize(
        new { schema = 1, rpcUrl, chainId = "0x89", addresses, sourceOwner = Guid.NewGuid() });

    private static HolonManager Manager()
    {
        var dna = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS { HyperDriveMode = HyperDriveModes.V2 } };
        return new HolonManager(null, dna, new ProviderManager(null, dna));
    }

    private static async Task<int> Main()
    {
        using var source = LensV2PublicContractMetadataSource.FromJson(
            Configuration("https://tenderly.rpc.polygon.community", Contracts));
        var activation = await source.ActivateQuerySourceAsync(default);
        if (activation.IsError)
        {
            Console.Error.WriteLine("Activation failed: " + activation.Message);
            return 1;
        }

        var rows = await CosmicCqlDemo.NativeKeySetWalkthrough.RunAsync(Manager(), source, Contracts, Guid.NewGuid(), Console.Out);
        foreach (var row in rows)
            Console.WriteLine($"  {row.Name}: bytecode {row.MetaData["LensV2BytecodeSha256"]}");

        return rows.Count == Contracts.Length ? 0 : 1;
    }
}
