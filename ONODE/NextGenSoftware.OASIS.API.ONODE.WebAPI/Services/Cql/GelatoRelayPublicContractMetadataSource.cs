using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Providers.Web3CoreOASIS;
using PType = NextGenSoftware.OASIS.API.Core.Enums.ProviderType;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Cql;

/// <summary>Finalized public contract facts for the official Gelato Relay Base mainnet deployment.</summary>
public sealed class GelatoRelayPublicContractMetadataSource : EvmPublicAccountMetadataSource
{
    public const string AddressMetadata = "GelatoRelayContractAddress";
    private const string RpcHost = "mainnet.base.org";
    private sealed record Module(string Role, string Sha256);

    // Gelato’s published relay-context 4.1.1 constants for the three V1 relay contracts.
    private static readonly Dictionary<string, Module> Modules = new(StringComparer.Ordinal)
    {
        ["0xabcc9b596420a9e9172fd5938620e265a0f9df92"] = new("Relay",
            "0a9104648bbfbb8ad299b897b9a7598b352c041279669b5a4e329a7c88dfc6b2"),
        ["0xb539068872230f20456cf38ec52ef2f91af4ae49"] = new("ERC-2771 Relay",
            "58e9fe155e21967617d2f254e9ec3192268e2ffcb09138194d77bd5ff798bc7f"),
        ["0x8598806401a63ddf52473f1b3c55bc9e33e2d73b"] = new("Concurrent ERC-2771 Relay",
            "1093aaf11858de3630be56485d7d62597b4b60a0a0752560d3da5478bf0e74b8")
    };
    private static readonly Network BaseMainnet = new(PType.GelatoNetworkOASIS, "GelatoRelay", "0x2105",
        "0xf712aa9241cc24369b143cf6dce85f0902a9731e70d66818a3a5845b296c73dd", AddressMetadata)
    {
        ReadContractMetadata = ReadModule
    };

    private GelatoRelayPublicContractMetadataSource(HttpClient client, Uri rpc, string chain, IEnumerable<string> addresses,
        Guid owner, bool ownsClient) : base(client, RequireOrigin(rpc), chain, RequireModules(addresses), owner, ownsClient, BaseMainnet) { }

    public static GelatoRelayPublicContractMetadataSource FromJson(string json) => CreateFromJson(json,
        (client, rpc, chain, addresses, owner, ownsClient) => new GelatoRelayPublicContractMetadataSource(
            client, rpc, chain, addresses, owner, ownsClient));

    private static Uri RequireOrigin(Uri rpc) => rpc.Host == RpcHost && rpc.IsDefaultPort ? rpc :
        throw new ArgumentException("The official Base mainnet RPC endpoint is required.", nameof(rpc));

    private static string[] RequireModules(IEnumerable<string> addresses)
    {
        var configured = addresses.Take(4).ToArray();
        if (configured.Length != Modules.Count || !Modules.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(configured))
            throw new ArgumentException("The three reviewed Gelato Relay V1 contracts are required.", nameof(addresses));
        return configured;
    }

    private static async Task ReadModule(string address, object block, NativeRpc rpc,
        IDictionary<string, object> fields, CancellationToken cancellationToken)
    {
        var module = Modules[address];
        await VerifyDeployedContractAsync(address, module.Sha256, null, null, block, rpc, cancellationToken);
        fields["name"] = "Gelato Relay " + module.Role;
        fields["description"] = "Public finalized Base mainnet contract metadata for the official Gelato Relay release.";
        fields["GelatoRelayContractRole"] = module.Role;
        fields["GelatoRelayBytecodeSha256"] = module.Sha256;
    }
}
