using System;
using System.Collections.Generic;
using System.Net.Http;
using NextGenSoftware.OASIS.API.Providers.Web3CoreOASIS;
using PType = NextGenSoftware.OASIS.API.Core.Enums.ProviderType;

namespace NextGenSoftware.OASIS.API.Providers.TenderlyOASIS;

/// <summary>Finalized Polygon balances at Tenderly's reviewed public gateway.</summary>
public sealed class TenderlyPolygonAccountMetadataSource : EvmPublicAccountMetadataSource
{
    public const string AddressMetadata = "TenderlyPolygonAccountAddress";
    private static readonly Network Polygon = new(PType.TenderlyOASIS, "TenderlyPolygon", "0x89",
        "0xa9c28ce2141b56c474f1dc504bee9b01eb1bd7d1a507580d5519d4437a97de1b", AddressMetadata);

    private TenderlyPolygonAccountMetadataSource(HttpClient client, Uri rpc, string chainId,
        IEnumerable<string> addresses, Guid owner, bool ownsClient)
        : base(client, RequireReviewedGateway(rpc), chainId, addresses, owner, ownsClient, Polygon) { }

    public static TenderlyPolygonAccountMetadataSource FromJson(string json)
        => CreateFromJson(json, (client, rpc, chainId, addresses, owner, ownsClient) =>
            new TenderlyPolygonAccountMetadataSource(client, rpc, chainId, addresses, owner, ownsClient));

    private static Uri RequireReviewedGateway(Uri rpc)
    {
        if (rpc is not { IsAbsoluteUri: true, IsDefaultPort: true } ||
            !string.Equals(rpc.IdnHost, "tenderly.rpc.polygon.community", StringComparison.Ordinal))
            throw new ArgumentException("Use the reviewed Tenderly Polygon public gateway.", nameof(rpc));
        return rpc;
    }
}
