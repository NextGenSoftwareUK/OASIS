using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Providers.Web3CoreOASIS;
using PType = NextGenSoftware.OASIS.API.Core.Enums.ProviderType;

namespace NextGenSoftware.OASIS.API.Providers.LensV2OASIS;

/// <summary>Finalized public contract facts for the official Lens V2 Polygon deployment.</summary>
public sealed class LensV2PublicContractMetadataSource : EvmPublicAccountMetadataSource
{
    public const string AddressMetadata = "LensV2ContractAddress";
    private const string RpcHost = "tenderly.rpc.polygon.community";
    private sealed record Module(string Role, string Sha256, string Implementation = null, string ImplementationSha256 = null);

    // Lens Protocol core d4c662aac780e669cd23769730cdc4f0189ee5be, addresses.json.
    private static readonly Dictionary<string, Module> Modules = new(StringComparer.Ordinal)
    {
        ["0xdb46d1dc155634fbc732f92e853b10b288ad5a1d"] = new("Hub",
            "39d859eb41129d43d8b93c2f9c0b9c3febaa61e5a776c283f5d32d196c61fe25",
            "0x176c2a1c54e8b028eeec14bf0a059e354408ff47", "22a7705df4a4e00692856023ac3ffd51fa5051e4ea4a45f4ed0ad0ee53b48501"),
        ["0xe7e7ead361f3aacd73a61a9bd6c10ca17f38e945"] = new("Handles",
            "be008860d1220081a5dd661d3599f85b6b8a9c85f0748422a162aa96335fc583",
            "0xce557f3ddfbd1b87074e4386cd98d6b8e80997ed", "730f99c1e6e50740efdaedff399048bdf53881dea747324123e6cb49d97b5b70"),
        ["0xd4f2f33680fccb36748fa9831851643781608844"] = new("Token Handle Registry",
            "be008860d1220081a5dd661d3599f85b6b8a9c85f0748422a162aa96335fc583",
            "0x52fa68d73c83df39b9a637f82361d9b70aab74f4", "3be60c9ea2cc57aa16ef48d077b9eb68e32fe98f9ce92ef59113ecdc24ec623d")
    };
    private static readonly Network Polygon = new(PType.LensV2OASIS, "LensV2", "0x89",
        "0xa9c28ce2141b56c474f1dc504bee9b01eb1bd7d1a507580d5519d4437a97de1b", AddressMetadata)
    {
        ReadContractMetadata = ReadModule
    };

    private LensV2PublicContractMetadataSource(HttpClient client, Uri rpc, string chain, IEnumerable<string> addresses,
        Guid owner, bool ownsClient) : base(client, RequireOrigin(rpc), chain, RequireModules(addresses), owner, ownsClient, Polygon) { }

    public static LensV2PublicContractMetadataSource FromJson(string json) => CreateFromJson(json,
        (client, rpc, chain, addresses, owner, ownsClient) => new LensV2PublicContractMetadataSource(
            client, rpc, chain, addresses, owner, ownsClient));

    private static Uri RequireOrigin(Uri rpc) => rpc.Host == RpcHost && rpc.IsDefaultPort ? rpc :
        throw new ArgumentException("The reviewed Polygon RPC endpoint is required.", nameof(rpc));

    private static string[] RequireModules(IEnumerable<string> addresses)
    {
        var configured = addresses.Take(4).ToArray();
        if (configured.Length != Modules.Count || !Modules.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(configured))
            throw new ArgumentException("The deployed Lens Hub, Handles, and Token Handle Registry are required.", nameof(addresses));
        return configured;
    }

    private static async Task ReadModule(string address, object block, NativeRpc rpc,
        IDictionary<string, object> fields, CancellationToken cancellationToken)
    {
        var module = Modules[address];
        await VerifyDeployedContractAsync(address, module.Sha256, module.Implementation,
            module.ImplementationSha256, block, rpc, cancellationToken);
        fields["name"] = "Lens V2 " + module.Role;
        fields["description"] = "Public finalized Polygon contract metadata for the official Lens V2 release.";
        fields["LensV2ContractRole"] = module.Role;
        fields["LensV2BytecodeSha256"] = module.Sha256;
        if (module.Implementation is { } implementation)
        {
            fields["LensV2ImplementationAddress"] = implementation;
            fields["LensV2ImplementationSha256"] = module.ImplementationSha256;
        }
    }
}
