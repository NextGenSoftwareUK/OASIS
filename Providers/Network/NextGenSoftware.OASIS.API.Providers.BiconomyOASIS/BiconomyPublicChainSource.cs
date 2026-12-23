using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;
using PType = NextGenSoftware.OASIS.API.Core.Enums.ProviderType;

namespace NextGenSoftware.OASIS.API.Providers.BiconomyOASIS;

/// <summary>Chains supported by the keyless Biconomy MEE node, one record per chain id.</summary>
public sealed class BiconomyPublicChainSource : PublicRecordQuerySource
{
    internal const string Source = "biconomy-chains";
    internal const string Endpoint = "https://network.biconomy.io/v1/info";

    public BiconomyPublicChainSource(Guid sourceOwner, IEnumerable<string> chainIds, HttpMessageHandler handler = null)
        : base(PType.BiconomyOASIS, sourceOwner, Source, chainIds, handler) { }

    protected override async Task<IReadOnlyDictionary<string, object>> ReadRecordAsync(string chainId, CancellationToken cancellationToken)
    {
        using var document = await SendJsonAsync(new HttpRequestMessage(HttpMethod.Get, Endpoint), cancellationToken);
        return FindChain(document.RootElement, chainId);
    }

    internal static IReadOnlyDictionary<string, object> FindChain(JsonElement document, string chainId)
    {
        var chains = document.GetProperty("supportedChains").EnumerateArray()
            .Where(chain => chain.GetProperty("chainId").GetString() == chainId).ToArray();
        if (chains.Length != 1) throw new InvalidDataException("Biconomy does not list chain " + chainId + " exactly once.");
        var name = chains[0].GetProperty("name").GetString();
        if (string.IsNullOrWhiteSpace(name) || name.Length > 128)
            throw new InvalidDataException("Biconomy returned an invalid chain name.");
        return new Dictionary<string, object> { ["BiconomyChainId"] = chainId, ["name"] = name };
    }
}
