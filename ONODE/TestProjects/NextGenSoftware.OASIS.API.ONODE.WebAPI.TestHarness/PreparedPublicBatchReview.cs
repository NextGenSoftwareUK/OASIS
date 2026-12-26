using System.Text.Json;
using Microsoft.Extensions.Configuration;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Cql;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.TestHarness;

/// <summary>Checks a publisher's public-only export of a prepared batch against the shipping planner before it is published.</summary>
public static class PreparedPublicBatchReview
{
    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    public static async Task RunAsync(string path, int expected)
    {
        var bytes = await System.IO.File.ReadAllBytesAsync(path);
        Require(bytes.Length is > 0 and <= 262144, "The export must be 1 to 262144 bytes.");
        using var json = JsonDocument.Parse(bytes);
        Require(json.RootElement.EnumerateObject().Select(value => value.Name).Order().ToArray().SequenceEqual(new[] { "examples", "profiles" }), "The export must hold exactly examples and profiles.");
        var profiles = json.RootElement.GetProperty("profiles");
        Require(profiles.EnumerateObject().Count() == expected, "The export does not hold the expected number of sources.");
        var exampleJson = json.RootElement.GetProperty("examples");
        // Exercise the shipping per-provider configuration layout used by hosted
        // deployment variables, rather than only the unpartitioned JSON parser.
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(
            exampleJson.EnumerateObject().Select(entry => new KeyValuePair<string, string?>(
                CqlHostedQueryExamples.ProviderConfigurationSection + ":" + entry.Name,
                entry.Value.GetRawText()))).Build();
        var examples = CqlHostedQueryExamples.FromConfiguration(configuration);
        var disposables = new List<IDisposable>();
        var sources = new Dictionary<ProviderType, ICosmicQueryStorageProvider>();
        try
        {
            foreach (var profile in profiles.EnumerateObject())
            {
                var type = Enum.Parse<ProviderType>(profile.Name);
                ICosmicQueryStorageProvider source = type switch
                {
                    ProviderType.ThreeFoldOASIS => Providers.ThreeFoldOASIS.ThreeFoldPublicNodeMetadataSource.FromJson(profile.Value.GetRawText()),
                    ProviderType.ClickHouseOASIS => Providers.ClickHouseOASIS.ClickHousePublicCountryMetadataSource.FromJson(profile.Value.GetRawText()),
                    ProviderType.ZcashOASIS => Providers.ZcashOASIS.ZcashPublicBlockMetadataSource.FromJson(profile.Value.GetRawText()),
                    ProviderType.BittensorOASIS => Providers.BittensorOASIS.BittensorPublicHeaderMetadataSource.FromJson(profile.Value.GetRawText()),
                    ProviderType.AkashOASIS => Providers.AkashOASIS.AkashPublicProviderMetadataSource.FromJson(profile.Value.GetRawText()),
                    ProviderType.EclipseOASIS => Providers.EclipseOASIS.EclipsePublicAccountMetadataSource.FromJson(profile.Value.GetRawText()),
                    ProviderType.ENSOASIS => Providers.ENSOASIS.EnsPublicNameMetadataSource.FromJson(profile.Value.GetRawText()),
                    ProviderType.BlockscoutOASIS => Providers.BlockscoutOASIS.BlockscoutOASIS.FromPublicQueryConfiguration(profile.Value.GetRawText()),
                    ProviderType.CelestiaOASIS => Providers.CelestiaOASIS.CelestiaPublicHeaderMetadataSource.FromJson(profile.Value.GetRawText()),
                    ProviderType.ChainflipOASIS => Providers.ChainflipOASIS.ChainflipPublicSwapMetadataSource.FromJson(profile.Value.GetRawText()),
                    ProviderType.WormholeOASIS => Providers.WormholeOASIS.WormholePublicOperationMetadataSource.FromJson(profile.Value.GetRawText()),
                    ProviderType.BlockStackOASIS => Providers.BlockStackOASIS.StacksPublicPrincipalMetadataSource.FromJson(profile.Value.GetRawText()),
                    ProviderType.MatrixOASIS => Providers.MatrixOASIS.MatrixPublicRoomMetadataSource.FromJson(profile.Value.GetRawText()),
                    ProviderType.NostrOASIS => Providers.NostrOASIS.NostrOASIS.FromPublicQueryConfiguration(profile.Value.GetRawText()),
                    ProviderType.BlueSkyOASIS => Providers.BlueSkyOASIS.BlueSkyPublicProfileMetadataSource.FromJson(profile.Value.GetRawText()),
                    ProviderType.ChainLinkOASIS => Providers.ChainLinkOASIS.ChainLinkPublicFeedMetadataSource.FromJson(profile.Value.GetRawText()),
                    ProviderType.EOSIOOASIS => Providers.EOSIOOASIS.EosioPublicAccountMetadataSource.FromJson(profile.Value.GetRawText()),
                    ProviderType.TelosOASIS => Providers.TelosOASIS.TelosPublicAccountMetadataSource.FromJson(profile.Value.GetRawText()),
                    ProviderType.FilecoinOASIS => Providers.FilecoinOASIS.FilecoinPublicAccountMetadataSource.FromJson(profile.Value.GetRawText()),
                    ProviderType.TONOASIS => Providers.TONOASIS.TonPublicHeaderMetadataSource.FromJson(profile.Value.GetRawText()),
                    ProviderType.ArweaveOASIS => Providers.ArweaveOASIS.ArweavePublicHeaderMetadataSource.FromJson(profile.Value.GetRawText()),
                    ProviderType.CardanoOASIS => Providers.CardanoOASIS.CardanoPublicHeaderMetadataSource.FromJson(profile.Value.GetRawText()),
                    ProviderType.StarknetOASIS => Providers.StarknetOASIS.StarknetPublicHeaderMetadataSource.FromJson(profile.Value.GetRawText()),
                    ProviderType.RadixOASIS => Providers.RadixOASIS.RadixPublicResourceMetadataSource.FromJson(profile.Value.GetRawText()),
                    ProviderType.GoogleCloudOASIS => Providers.GoogleCloudOASIS.GoogleCloudPublicMetadataSource.FromJson(profile.Value.GetRawText()),
                    ProviderType.EthereumOASIS => Providers.EthereumOASIS.EthereumPublicAccountMetadataSource.FromJson(profile.Value.GetRawText()),
                    ProviderType.PolygonOASIS => Providers.PolygonOASIS.PolygonPublicAccountMetadataSource.FromJson(profile.Value.GetRawText()),
                    ProviderType.ArbitrumOASIS => Providers.ArbitrumOASIS.ArbitrumPublicAccountMetadataSource.FromJson(profile.Value.GetRawText()),
                    ProviderType.CosmosBlockChainOASIS => Providers.CosmosBlockChainOASIS.CosmosPublicValidatorMetadataSource.FromJson(profile.Value.GetRawText()),
                    ProviderType.PolkadotOASIS => Providers.PolkadotOASIS.PolkadotPublicHeaderMetadataSource.FromJson(profile.Value.GetRawText()),
                    ProviderType.NEAROASIS => Providers.NEAROASIS.NearPublicAccountMetadataSource.FromJson(profile.Value.GetRawText()),
                    ProviderType.BaseOASIS => Providers.BaseOASIS.BasePublicAccountMetadataSource.FromJson(profile.Value.GetRawText()),
                    ProviderType.AvalancheOASIS => Providers.AvalancheOASIS.AvalanchePublicAccountMetadataSource.FromJson(profile.Value.GetRawText()),
                    ProviderType.BNBChainOASIS => Providers.BNBChainOASIS.BnbPublicAccountMetadataSource.FromJson(profile.Value.GetRawText()),
                    ProviderType.OptimismOASIS => Providers.OptimismOASIS.OptimismPublicAccountMetadataSource.FromJson(profile.Value.GetRawText()),
                    ProviderType.LineaOASIS => Providers.LineaOASIS.LineaPublicAccountMetadataSource.FromJson(profile.Value.GetRawText()),
                    ProviderType.ScrollOASIS => Providers.ScrollOASIS.ScrollPublicAccountMetadataSource.FromJson(profile.Value.GetRawText()),
                    ProviderType.ZkSyncOASIS => Providers.ZkSyncOASIS.ZkSyncPublicAccountMetadataSource.FromJson(profile.Value.GetRawText()),
                    ProviderType.AbstractOASIS => Providers.AbstractOASIS.AbstractPublicAccountMetadataSource.FromJson(profile.Value.GetRawText()),
                    ProviderType.MonadOASIS => Providers.MonadOASIS.MonadPublicAccountMetadataSource.FromJson(profile.Value.GetRawText()),
                    ProviderType.StellarOASIS => Providers.StellarOASIS.StellarPublicHeaderMetadataSource.FromJson(profile.Value.GetRawText()),
                    ProviderType.AlgorandOASIS => NextGenSoftware.OASIS.API.Providers.AlgorandOASIS.AlgorandPublicAccountMetadataSource.FromJson(profile.Value.GetRawText()),
                    ProviderType.AptosOASIS => NextGenSoftware.OASIS.API.Providers.AptosOASIS.AptosPublicAccountMetadataSource.FromJson(profile.Value.GetRawText()),
                    ProviderType.ElrondOASIS => Providers.ElrondOASIS.ElrondPublicAccountMetadataSource.FromJson(profile.Value.GetRawText()),
                    ProviderType.SuiOASIS => Providers.SuiOASIS.SuiPublicObjectMetadataSource.FromJson(profile.Value.GetRawText()),
                    ProviderType.HashgraphOASIS => NextGenSoftware.OASIS.API.Providers.HashgraphOASIS.HederaPublicAccountMetadataSource.FromJson(profile.Value.GetRawText()),
                    ProviderType.XRPLOASIS => Providers.XRPLOASIS.XrplPublicHeaderMetadataSource.FromJson(profile.Value.GetRawText()),
                    ProviderType.BitcoinOASIS => Providers.BitcoinOASIS.BitcoinPublicHeaderMetadataSource.FromJson(profile.Value.GetRawText()),
                    ProviderType.BerachainOASIS => Providers.BerachainOASIS.BerachainPublicAccountMetadataSource.FromJson(profile.Value.GetRawText()),
                    ProviderType.SeiOASIS => Providers.SeiOASIS.SeiPublicAccountMetadataSource.FromJson(profile.Value.GetRawText()),
                    _ => throw new InvalidOperationException("Unexpected source in the explicit reviewed batch.")
                };
                disposables.Add((IDisposable)source);
                Require(source.QueryProviderType == type, type + " built a source of another provider type.");
                Require(!((IOASISStorageProvider)source).IsProviderActivated, type + " activated while being reviewed.");
                sources.Add(type, source);
            }
            CosmicQueryCapabilities Resolve(ProviderType type) => type == ProviderType.MongoDBOASIS
                ? Providers.MongoDBOASIS.MongoDBOASIS.CqlCapabilities : sources[type].QueryCapabilities;
            int total = 0;
            foreach (var (type, source) in sources)
            {
                // The actual publisher output, not a second hand-built request set.
                var planned = examples.For(type, source.QueryCapabilities, Resolve);
                Require(planned.Count == 4, type + " must plan four presets.");
                Require(planned.Count(row => row.Operation == "Rows") == 2, type + " must plan two row presets.");
                Require(planned.Count(row => row.Operation == "Federation") == 2, type + " must plan two federation presets.");
                foreach (var row in planned) Require(row.Available, type + ":" + row.Id + ":" + row.ErrorCode);
                Require(!((IOASISStorageProvider)source).IsProviderActivated, type + " activated while being reviewed.");
                total += planned.Count;
            }
            Require(total == expected * 4, "Not every source planned its presets.");
            Console.WriteLine($"Reviewed {sources.Count} sources and {total} presets: all available.");
        }
        finally { foreach (var disposable in disposables) disposable.Dispose(); }
    }
}
