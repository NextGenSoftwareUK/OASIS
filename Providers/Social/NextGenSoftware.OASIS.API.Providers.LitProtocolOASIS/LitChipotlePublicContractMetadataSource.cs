using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Providers.Web3CoreOASIS;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using PType = NextGenSoftware.OASIS.API.Core.Enums.ProviderType;

namespace NextGenSoftware.OASIS.API.Providers.LitProtocolOASIS;

/// <summary>Finalized public contract facts for the official Lit Chipotle Base mainnet deployment.</summary>
public sealed class LitChipotlePublicContractMetadataSource : EvmPublicAccountMetadataSource
{
    public const string AddressMetadata = "LitChipotleContractAddress";
    private const string RpcHost = "mainnet.base.org";
    internal const string NativeSource = "litchipotle-public-accounts:0x2105";
    internal static readonly Uri Endpoint = new("https://" + RpcHost + "/");
    private sealed record Module(string Role, string Sha256, string Implementation = null, string ImplementationSha256 = null);

    // Lit Protocol V3 whitepaper, Table 2.
    private static readonly Dictionary<string, Module> Modules = new(StringComparer.Ordinal)
    {
        ["0x3f91deaf16ff7c823ee65081d6bafa1ceea05ffc"] = new("release registry", "9e718734f9a4c65af468ed039c530c3cd94b7f107fa6a9d38e47184825a3b2eb",
            "0x257ff5b049c27cf99037217927daf7bb0802b0d9", "697e87e03925c3ac0b2e7aa78f6b17bae7b9e20ca0df989e1d610308212ee237"),
        ["0xaaaaa9120fe271f653cfdb6bf400db93d2dea7aa"] = new("account configuration", "f7f4ba20f4c394c6ea54dff7821977bf66f2ae0106196d9d6e276210ee790549"),
        ["0xa2d54cd1d1df1735718a857ac49caf9ecab0093b"] = new("payment gateway", "9212043151793eb6fa85ad6d51b158922a3e0e40bc2d5fd013dab5cf08e2b4c5")
    };
    private static readonly Network BaseMainnet = new(PType.LitProtocolOASIS, "LitChipotle", "0x2105",
        "0xf712aa9241cc24369b143cf6dce85f0902a9731e70d66818a3a5845b296c73dd", AddressMetadata)
    {
        ReadContractMetadata = ReadModule
    };

    private LitChipotlePublicContractMetadataSource(HttpClient client, Uri rpc, string chain, IEnumerable<string> addresses,
        Guid owner, bool ownsClient) : base(client, RequireOrigin(rpc), chain, RequireModules(addresses), owner, ownsClient, BaseMainnet) { }

    public static LitChipotlePublicContractMetadataSource FromJson(string json) => CreateFromJson(json,
        (client, rpc, chain, addresses, owner, ownsClient) => new LitChipotlePublicContractMetadataSource(
            client, rpc, chain, addresses, owner, ownsClient));

    internal static bool IsReviewedAddress(string address) => Modules.ContainsKey(address);

    internal static async Task<IReadOnlyList<NativeRecord>> ReadContractsAsync(HttpClient client,
        IReadOnlyList<string> addresses, CancellationToken token)
    {
        // The backend’s owner participates in holon identity. Raw metadata does not include it.
        using var backend = new AccountsBackend(client, Endpoint, BaseMainnet.ChainId, addresses,
            Guid.NewGuid(), ownsClient: false, BaseMainnet);
        return await backend.ReadNativeRecordsAsync(addresses, token);
    }

    private static Uri RequireOrigin(Uri rpc) => rpc.Host == RpcHost && rpc.IsDefaultPort ? rpc :
        throw new ArgumentException("The official Base mainnet RPC endpoint is required.", nameof(rpc));

    private static string[] RequireModules(IEnumerable<string> addresses)
    {
        var configured = addresses.Take(4).ToArray();
        if (configured.Length != Modules.Count || !Modules.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(configured))
            throw new ArgumentException("The three reviewed Lit Chipotle contracts are required.", nameof(addresses));
        return configured;
    }

    private static async Task ReadModule(string address, object block, NativeRpc rpc,
        IDictionary<string, object> fields, CancellationToken cancellationToken)
    {
        var module = Modules[address];
        await VerifyDeployedContractAsync(address, module.Sha256, module.Implementation,
            module.ImplementationSha256, block, rpc, cancellationToken);
        fields["name"] = "Lit Chipotle " + module.Role;
        fields["description"] = "Public finalized Base mainnet contract metadata for the official Lit Chipotle release.";
        fields["LitChipotleContractRole"] = module.Role;
        fields["LitChipotleBytecodeSha256"] = module.Sha256;
        if (address == "0xaaaaa9120fe271f653cfdb6bf400db93d2dea7aa")
        {
            var facets = (await rpc("eth_call", new object[] { new { to = address, data = "0x7a0ed627" }, block },
                cancellationToken)).GetString();
            if (facets is not { Length: >= 130 } || (facets.Length - 2) % 64 != 0 ||
                facets[..66] != "0x" + new string('0', 62) + "20" ||
                facets.AsSpan(66, 56).ContainsAnyExcept('0') ||
                !int.TryParse(facets.AsSpan(122, 8), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture,
                    out var count) || count is < 1 or > 32)
                throw new InvalidDataException("The finalized Lit AccountConfig diamond returned an invalid facet catalogue.");
            fields["LitChipotleFacetCount"] = count;
        }
        if (module.Implementation is { } implementation)
        {
            fields["LitChipotleImplementationAddress"] = implementation;
            fields["LitChipotleImplementationSha256"] = module.ImplementationSha256;
        }
    }
}
