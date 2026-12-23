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

namespace NextGenSoftware.OASIS.API.Providers.PimlicoOASIS;

/// <summary>ERC-4337 entry points served by the keyless Pimlico public bundler, one record per chain id.</summary>
public sealed class PimlicoPublicEntryPointSource : PublicRecordQuerySource
{
    internal const string Source = "pimlico-entry-points";
    internal const string Origin = "https://public.pimlico.io/v2/";

    public PimlicoPublicEntryPointSource(Guid sourceOwner, IEnumerable<string> chainIds, HttpMessageHandler handler = null)
        : base(PType.PimlicoOASIS, sourceOwner, Source, chainIds, handler) { }

    protected override async Task<IReadOnlyDictionary<string, object>> ReadRecordAsync(string chainId, CancellationToken cancellationToken)
    {
        if (chainId.Any(c => !char.IsAsciiDigit(c))) throw new ArgumentException("A numeric chain id is required.");
        using var document = await SendJsonAsync(CreateRequest(chainId), cancellationToken);
        return ReadEntryPoints(document.RootElement, chainId);
    }

    internal static HttpRequestMessage CreateRequest(string chainId) =>
        new(HttpMethod.Post, Origin + chainId + "/rpc")
        {
            Content = new StringContent("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"eth_supportedEntryPoints\",\"params\":[]}", Encoding.UTF8, "application/json")
        };

    internal static IReadOnlyDictionary<string, object> ReadEntryPoints(JsonElement document, string chainId)
    {
        var entryPoints = document.GetProperty("result").EnumerateArray().Select(item => item.GetString()).ToArray();
        if (entryPoints.Length is < 1 or > 32 || entryPoints.Any(address => address is not { Length: 42 } ||
            !address.StartsWith("0x", StringComparison.Ordinal) || address.AsSpan(2).ContainsAnyExcept("0123456789abcdefABCDEF")) ||
            entryPoints.Distinct(StringComparer.OrdinalIgnoreCase).Count() != entryPoints.Length)
            throw new InvalidDataException("Pimlico returned no valid entry point.");
        return new Dictionary<string, object> { ["PimlicoChainId"] = chainId, ["PimlicoEntryPoints"] = string.Join(",", entryPoints) };
    }
}
