using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Linq;
using PType = NextGenSoftware.OASIS.API.Core.Enums.ProviderType;
using NextGenSoftware.OASIS.API.Providers.Web3CoreOASIS;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Cql;

/// <summary>Finalized native Ethereum metadata read through QuickNode’s documented public demo.</summary>
public sealed class QuickNodePublicAccountMetadataSource : EvmPublicAccountMetadataSource
{
    public const string AddressMetadata = "QuickNodeAccountAddress";
    private static readonly Network Mainnet = new(PType.QuickNodeOASIS, "QuickNode", "0x1",
        "0xd4e56740f876aef8c010b86a40d5f56745a118d0906a34e69aec8c0db1cb8fa3", AddressMetadata)
    {
        // Keep one finalized teaching view across the browser journey within the public demo rate limit.
        FinalizedTeachingSnapshotLifetime = TimeSpan.FromSeconds(90)
    };

    private QuickNodePublicAccountMetadataSource(HttpClient client, Uri rpc, string chainId,
        IEnumerable<string> addresses, Guid sourceOwner, bool ownsClient = false)
        : base(client, RequireOfficialDemo(rpc), chainId, RequireTeachingAccounts(addresses), sourceOwner, ownsClient, Mainnet) { }

    public static QuickNodePublicAccountMetadataSource FromJson(string json)
        => CreateFromJson(json, (client, rpc, chain, addresses, owner, ownsClient) =>
            new QuickNodePublicAccountMetadataSource(client, rpc, chain, addresses, owner, ownsClient));

    private static Uri RequireOfficialDemo(Uri endpoint) =>
        endpoint.Host == "docs-demo.quiknode.pro" && endpoint.IsDefaultPort ? endpoint :
            throw new ArgumentException("The documented QuickNode Ethereum demo is required.", nameof(endpoint));

    private static string[] RequireTeachingAccounts(IEnumerable<string> addresses)
    {
        var items = addresses.Take(4).ToArray();
        string[] reviewed = ["0x0000000000000000000000000000000000000001", "0x0000000000000000000000000000000000000002", "0x0000000000000000000000000000000000000003"];
        if (items.Length != reviewed.Length || !new HashSet<string>(reviewed, StringComparer.Ordinal).SetEquals(items))
            throw new ArgumentException("The three reviewed QuickNode teaching identities are required.", nameof(addresses));
        return items;
    }
}
