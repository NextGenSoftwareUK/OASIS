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
    public PimlicoPublicEntryPointSource(Guid sourceOwner, IEnumerable<string> chainIds, HttpMessageHandler handler = null)
        : base(PType.PimlicoOASIS, sourceOwner, "pimlico-entry-points", chainIds, handler) { }

    protected override async Task<IReadOnlyDictionary<string, object>> ReadRecordAsync(string chainId, CancellationToken cancellationToken)
    {
        if (chainId.Any(c => !char.IsAsciiDigit(c))) throw new ArgumentException("A numeric chain id is required.");
        using var document = await SendJsonAsync(new HttpRequestMessage(HttpMethod.Post, "https://public.pimlico.io/v2/" + chainId + "/rpc")
        {
            Content = new StringContent("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"eth_supportedEntryPoints\",\"params\":[]}", Encoding.UTF8, "application/json")
        }, cancellationToken);
        var entryPoints = document.RootElement.GetProperty("result").EnumerateArray().Select(item => item.GetString()).ToArray();
        if (entryPoints.Length == 0 || entryPoints.Any(address => address?.Length != 42 || !address.StartsWith("0x", StringComparison.Ordinal)))
            throw new InvalidDataException("Pimlico returned no valid entry point.");
        return new Dictionary<string, object> { ["PimlicoChainId"] = chainId, ["PimlicoEntryPoints"] = string.Join(",", entryPoints) };
    }
}
