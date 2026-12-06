using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Providers.Web3CoreOASIS;
using PType = NextGenSoftware.OASIS.API.Core.Enums.ProviderType;

namespace NextGenSoftware.OASIS.API.Providers.ZkSyncSSOOASIS;

/// <summary>Finalized public contract facts for the official Era Sepolia SSO release.</summary>
public sealed class ZkSyncSsoPublicContractSource : EvmPublicAccountMetadataSource
{
    public const string AddressMetadata = "ZkSyncSsoContractAddress";
    private const string RpcHost = "sepolia.era.zksync.dev";
    private const string ImplementationSlot = "0x360894a13ba1a3210667c828492db98dca3e2076cc3735a920a3ca505d382bbc";
    private sealed record Module(string Role, string Sha256, string Implementation = null, string ImplementationSha256 = null);

    // Matter Labs zksync-sso v0.4.3, packages/auth-server/stores/era-sepolia.json.
    private static readonly Dictionary<string, Module> Modules = new(StringComparer.Ordinal)
    {
        ["0x7230ae6d4a2c367ff8493a76c15f8832c62f9fe9"] = new("account factory",
            "f335930187781fea26007a1e565e59df106bb160f4f68b51d49bbfb7bb6e8205"),
        ["0x006ecc2d79242f1986b7cb5f636d6e3f499f1026"] = new("passkey validator",
            "892135b29d95ffc1d6ea4e12ed31afa737f1af34e1d7b688d55ff2d5c6f2f33e",
            "0x98083a10aa0dc1539267a2e00a7a367d15a21aa3", "863fdc0a4a00b2ced081cbccce1f8c31948706ec14eaf468b62febbd70244670"),
        ["0x64fa4b6fcf655024e6d540e0dfca4142107d4fbc"] = new("session validator",
            "892135b29d95ffc1d6ea4e12ed31afa737f1af34e1d7b688d55ff2d5c6f2f33e",
            "0x5efc9e90db7e6c38d0f0f464721a17f753dd0a5d", "f57bd9bb569489278a9955b7ca0ee14c0468def3635415c30f3039bc27450a62")
    };
    private static readonly Network Sepolia = new(PType.ZkSyncSSOOASIS, "ZkSyncSso", "0x12c",
        "0xe8e77626586f73b955364c7b4bbf0bb7f7685ebd40e852b164633a4acbd3244c", AddressMetadata)
    {
        ReadContractMetadata = ReadModule
    };

    private ZkSyncSsoPublicContractSource(HttpClient client, Uri rpc, string chain, IEnumerable<string> addresses,
        Guid owner, bool ownsClient) : base(client, RequireOrigin(rpc), chain, RequireModules(addresses), owner, ownsClient, Sepolia) { }

    public static ZkSyncSsoPublicContractSource FromJson(string json) => CreateFromJson(json,
        (client, rpc, chain, addresses, owner, ownsClient) => new ZkSyncSsoPublicContractSource(
            client, rpc, chain, addresses, owner, ownsClient));

    private static Uri RequireOrigin(Uri rpc) => rpc.Host == RpcHost && rpc.IsDefaultPort ? rpc :
        throw new ArgumentException("An exact official ZKsync Era Sepolia endpoint is required.", nameof(rpc));

    private static string[] RequireModules(IEnumerable<string> addresses)
    {
        var configured = addresses.Take(4).ToArray();
        if (configured.Length != Modules.Count || !Modules.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(configured))
            throw new ArgumentException("The official SSO factory and two validators are required.", nameof(addresses));
        return configured;
    }

    private static async Task ReadModule(string address, object block, NativeRpc rpc,
        IDictionary<string, object> fields, CancellationToken cancellationToken)
    {
        var module = Modules[address];
        await VerifyCode(address, module.Sha256);
        fields["name"] = "ZKsync SSO " + module.Role;
        fields["description"] = "Public finalized Era Sepolia contract metadata for the official ZKsync SSO release.";
        fields["ZkSyncSsoContractRole"] = module.Role;
        fields["ZkSyncSsoBytecodeSha256"] = module.Sha256;
        if (module.Implementation is { } implementation)
        {
            var slot = (await rpc("eth_getStorageAt", new[] { address, ImplementationSlot, block }, cancellationToken)).GetString();
            if (slot != "0x" + new string('0', 24) + implementation[2..])
                throw new InvalidDataException("The deployed SSO proxy implementation does not match the reviewed release.");
            await VerifyCode(implementation, module.ImplementationSha256);
            fields["ZkSyncSsoImplementationAddress"] = implementation;
            fields["ZkSyncSsoImplementationSha256"] = module.ImplementationSha256;
        }

        async Task VerifyCode(string target, string expectedHash)
        {
            var hex = (await rpc("eth_getCode", new[] { target, block }, cancellationToken)).GetString();
            if (hex is not { Length: > 2 and <= 160002 } || !hex.StartsWith("0x", StringComparison.Ordinal) ||
                !Convert.ToHexStringLower(SHA256.HashData(Convert.FromHexString(hex.AsSpan(2)))).Equals(expectedHash, StringComparison.Ordinal))
                throw new InvalidDataException("The finalized SSO bytecode does not match the reviewed release.");
        }
    }
}
