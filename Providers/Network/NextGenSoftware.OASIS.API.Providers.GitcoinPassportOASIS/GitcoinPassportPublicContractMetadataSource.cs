using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Providers.Web3CoreOASIS;
using PType = NextGenSoftware.OASIS.API.Core.Enums.ProviderType;

namespace NextGenSoftware.OASIS.API.Providers.GitcoinPassportOASIS;

/// <summary>Finalized public contract facts for the official Human Passport Base mainnet deployment.</summary>
public sealed class GitcoinPassportPublicContractMetadataSource : EvmPublicAccountMetadataSource
{
    public const string AddressMetadata = "GitcoinPassportContractAddress";
    // Reviewed Base mainnet RPC hosts. Chain identity and contract bytecode are verified on every read; the second
    // host exists because the official endpoint rate-limits shared clients.
    private static readonly string[] RpcHosts = { "mainnet.base.org", "base.gateway.tenderly.co" };
    private sealed record Module(string Role, string Sha256, string Implementation = null, string ImplementationSha256 = null);

    // Human Passport smart-contract reference, Base mainnet deployment.
    private static readonly Dictionary<string, Module> Modules = new(StringComparer.Ordinal)
    {
        ["0xaa24a127d10c68c8f9ac06199aa606953cd82ee7"] = new("decoder",
            "ec9c737dafc40dfe31c9d46ac0f6cb1f40180d31428a9a4e96453b036170fc2a", "0x19a6dcabe629c8e71814bd9b4ea7e2a7b90cfec0", "ed8b65333ba5fbd0fb980e57eca2e6e85f30c1549f5e5858a17f98410df8654a"),
        ["0x90e2c4472df225e8d31f44725b75ffaa244d5d33"] = new("resolver",
            "ec9c737dafc40dfe31c9d46ac0f6cb1f40180d31428a9a4e96453b036170fc2a", "0x39571bbd5a4c5d1a5184004c63f45fe426db85ea", "a62f599c3286f23a50a7b9c9730c90d2f4de2ab49904e6e8b351f540e49d4d12"),
        ["0x45fa2e93d79fc44d44b697a94330031b8ccbf68e"] = new("verifier",
            "ec9c737dafc40dfe31c9d46ac0f6cb1f40180d31428a9a4e96453b036170fc2a", "0x62e6be350d7b7116936eed5deb7951ed3aafc3c4", "2ea0410229eb5b8295edd5ada5daac32151507fd7e90394d888c66bb8a05c76a")
    };
    private static readonly Network BaseMainnet = new(PType.GitcoinPassportOASIS, "GitcoinPassport", "0x2105",
        "0xf712aa9241cc24369b143cf6dce85f0902a9731e70d66818a3a5845b296c73dd", AddressMetadata)
    {
        ReadContractMetadata = ReadModule
    };

    private GitcoinPassportPublicContractMetadataSource(HttpClient client, Uri rpc, string chain, IEnumerable<string> addresses,
        Guid owner, bool ownsClient) : base(client, RequireOrigin(rpc), chain, RequireModules(addresses), owner, ownsClient, BaseMainnet) { }

    public static GitcoinPassportPublicContractMetadataSource FromJson(string json) => CreateFromJson(json,
        (client, rpc, chain, addresses, owner, ownsClient) => new GitcoinPassportPublicContractMetadataSource(
            client, rpc, chain, addresses, owner, ownsClient));

    private static Uri RequireOrigin(Uri rpc) => Array.IndexOf(RpcHosts, rpc.Host) >= 0 && rpc.IsDefaultPort ? rpc :
        throw new ArgumentException("A reviewed Base mainnet RPC endpoint is required.", nameof(rpc));

    private static string[] RequireModules(IEnumerable<string> addresses)
    {
        var configured = addresses.Take(4).ToArray();
        if (configured.Length != Modules.Count || !Modules.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(configured))
            throw new ArgumentException("The reviewed Human Passport Decoder, Resolver and Verifier are required.", nameof(addresses));
        return configured;
    }

    private static async Task ReadModule(string address, object block, NativeRpc rpc,
        IDictionary<string, object> fields, CancellationToken cancellationToken)
    {
        var module = Modules[address];
        await VerifyDeployedContractAsync(address, module.Sha256, module.Implementation,
            module.ImplementationSha256, block, rpc, cancellationToken);
        fields["name"] = "Human Passport " + module.Role;
        fields["description"] = "Public finalized Base mainnet contract metadata for the official Human Passport release.";
        fields["GitcoinPassportContractRole"] = module.Role;
        fields["GitcoinPassportBytecodeSha256"] = module.Sha256;
        if (module.Implementation is { } implementation)
        {
            fields["GitcoinPassportImplementationAddress"] = implementation;
            fields["GitcoinPassportImplementationSha256"] = module.ImplementationSha256;
        }
    }
}
