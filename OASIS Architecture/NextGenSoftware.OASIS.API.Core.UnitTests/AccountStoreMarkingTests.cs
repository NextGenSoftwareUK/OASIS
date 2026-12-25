using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.UnitTests;

// Every storage provider says where it stands: it declares IPrivateAccountStore, or it is listed here with why it is
// public. Only a private store is given passwords and wallet keys, so a new provider has to be placed in one group.
public sealed class AccountStoreMarkingTests
{
    private const string Chain = "A public chain, or a service that writes to or reads from one: entries are public and cannot be deleted.";
    private const string ThirdParty = "A third-party service: the node operator does not control who reads or deletes what it holds.";
    private const string Holochain = "Holochain entries go to the shared DHT and cannot be deleted; the hApp that would keep them private is not part of this repository.";
    private const string Content = "Content-addressed or permanent storage: anyone with the address can read it.";
    private const string Network = "Records are published to a peer-to-peer or federated network that other people run.";
    private const string Media = "Files are served from public delivery addresses.";
    private const string Pod = "A personal pod whose owner and access rules are not the node operator's.";

    private static readonly Dictionary<string, string> Public = Listed(
        (Chain, "AbstractOASIS AbstractPublicAccountMetadataSource AlgorandOASIS "
            + "AlgorandPublicAccountMetadataSource AnkrOASIS AptosOASIS AptosPublicAccountMetadataSource "
            + "ArbitrumOASIS ArbitrumOASIS_Web3Core ArbitrumPublicAccountMetadataSource AvalancheOASIS "
            + "AvalancheOASIS_Legacy AvalanchePublicAccountMetadataSource AxelarPublicBlockSource "
            + "AztecOASIS BNBChainOASIS BNBChainOASIS_Legacy BaseOASIS BaseOASIS_Legacy "
            + "BasePublicAccountMetadataSource BasechainOASIS BerachainOASIS "
            + "BerachainPublicAccountMetadataSource BiconomyOASIS BitcoinOASIS "
            + "BitcoinPublicHeaderMetadataSource BittensorOASIS BittensorPublicHeaderMetadataSource "
            + "BlockStackOASIS BnbPublicAccountMetadataSource CardanoOASIS "
            + "CardanoPublicHeaderMetadataSource CeramicOASIS ChainLinkOASIS "
            + "ChainLinkPublicFeedMetadataSource ChainflipPublicSwapMetadataSource ChainlinkFunctionsOASIS "
            + "ConnextOASIS ConnextPublicOriginMetadataSource CosmosBlockChainOASIS "
            + "CosmosPublicValidatorMetadataSource DeBridgePublicOrderMetadataSource EASOASIS EOSIOOASIS "
            + "EigenLayerOASIS EigenLayerPublicOperatorSource ElrondOASIS "
            + "ElrondPublicAccountMetadataSource EosioPublicAccountMetadataSource "
            + "EspressoPublicBlockHeaderSource EspressoSystemsOASIS EthereumOASIS EthereumOASIS_Web3Core "
            + "EthereumPublicAccountMetadataSource FantomOASIS FantomOASIS_Legacy "
            + "FantomPublicAccountMetadataSource FhenixOASIS FhenixPublicTaskManagerSource FilecoinOASIS "
            + "FilecoinPublicAccountMetadataSource FlowOASIS FlowSealedHeaderQuerySource "
            + "GelatoNetworkOASIS HashgraphOASIS HederaPublicAccountMetadataSource "
            + "HolonymAttestationQuerySource HyperlanePublicMessageMetadataSource ImmutableZkEVMOASIS "
            + "ImmutableZkEVMPublicAccountMetadataSource InfuraOASIS LayerZeroPublicMessageMetadataSource "
            + "LineaOASIS LineaPublicAccountMetadataSource LitProtocolOASIS MidenOASIS "
            + "MidenPublicBlockHeaderSource MonadOASIS MonadPublicAccountMetadataSource MoralisOASIS "
            + "NEAROASIS NearPublicAccountMetadataSource OpenZeppelinDefenderOASIS OptimismOASIS "
            + "OptimismOASIS_Legacy OptimismPublicAccountMetadataSource OrionProtocolOASIS PimlicoOASIS "
            + "PolkadotOASIS PolkadotPublicHeaderMetadataSource PolygonIDOASIS PolygonOASIS "
            + "PolygonPublicAccountMetadataSource QuickNodeOASIS RadixOASIS "
            + "RadixPublicResourceMetadataSource RitualOASIS RitualPublicBlockSource RoninOASIS "
            + "RoninPublicAccountMetadataSource RootstockOASIS RootstockPublicAccountMetadataSource "
            + "ScrollOASIS ScrollPublicAccountMetadataSource SeiOASIS SeiPublicAccountMetadataSource "
            + "SignAttestationQuerySource SolanaOASIS SolanaPublicAccountMetadataSource "
            + "StacksPublicPrincipalMetadataSource StargatePublicMessageMetadataSource StarknetOASIS "
            + "StarknetPublicHeaderMetadataSource StellarOASIS StellarPublicHeaderMetadataSource "
            + "StoryProtocolOASIS SuiOASIS SuiPublicObjectMetadataSource "
            + "SynapsePublicTransactionMetadataSource TONOASIS TRONOASIS TelosOASIS "
            + "TelosPublicAccountMetadataSource TonLocalTvmStorageSource TonPublicHeaderMetadataSource "
            + "TronPublicHeaderMetadataSource Web3CoreOASISBaseProvider "
            + "WormholePublicOperationMetadataSource XRPLOASIS XrplPublicHeaderMetadataSource ZcashOASIS "
            + "ZcashPublicBlockMetadataSource ZeroDevOASIS ZkSyncPublicAccountMetadataSource "
            + "ZkSyncSSOOASIS zkSyncOASIS"),
        (ThirdParty, "AkashOASIS AkashPublicProviderMetadataSource AlchemyOASIS ArweavePublicHeaderMetadataSource "
            + "AwsS3PublicMetadataSource AzureBlobPublicMetadataSource BiconomyPublicChainSource "
            + "BlockscoutOASIS BlueSkyPublicProfileMetadataSource CelestiaOASIS "
            + "CelestiaPublicHeaderMetadataSource CivicNetworkQuerySource "
            + "ClickHousePublicCountryMetadataSource CloudinaryPublicImageQuerySource ConvexQuerySource "
            + "CovalentOASIS D1WorkerSymbolQuerySource DecentralandOASIS DecentralandSceneQuerySource "
            + "DiscordOASIS DiscordPublicGuildQuerySource DuneAnalyticsOASIS ENSOASIS ENSOffchainOASIS "
            + "EasAttestationQuerySource EclipseOASIS EclipsePublicAccountMetadataSource "
            + "EnsOffchainPublicNameSource EnsPublicNameMetadataSource FarcasterPublicProfileSource "
            + "GOMapRouteQuerySource GitcoinPassportOASIS GitcoinPassportPublicContractMetadataSource "
            + "GoldskyOASIS GoldskyPublicSubgraphSource GoogleCloudPublicMetadataSource LayerZeroOASIS "
            + "LayerZeroV1EndpointQuerySource LensOASIS LensPublicAccountMetadataSource LensV2OASIS "
            + "LensV2PublicContractMetadataSource LitChipotlePublicContractMetadataSource LivepeerOASIS "
            + "LivepeerOrchestratorQuerySource LoomOASIS MapLibreStyleQuerySource "
            + "MatrixPublicRoomMetadataSource MoralisStreamsOASIS NansenOASIS OpenVinoVersionQuerySource "
            + "OracleObjectStoragePublicMetadataQuerySource PimlicoPublicEntryPointSource "
            + "PinataPublicBlockQuerySource PolybaseOASIS PolygonIdSchemaQuerySource PrivyOASIS "
            + "PrivyServerWalletsOASIS ProofOfHumanityRegistryQuerySource "
            + "PushProtocolPublicChannelQuerySource QuestDbSymbolQuerySource ReadyPlayerMeOASIS "
            + "ReclaimVerifierQuerySource ReservoirOASIS ReviewedEvmHeaderQuerySource SEEDSOASIS "
            + "SafeIndexingQuerySource SafeOASIS SandboxContractQuerySource SeedsSettingsQuerySource "
            + "SelfProtocolRegistryQuerySource SignProtocolOASIS StoryPublicAccountMetadataSource "
            + "SubqueryDictionaryBlockQuerySource SubqueryOASIS SuiZkLoginOASIS TablelandOASIS "
            + "TelegramOASISProvider TemporalHistoryQuerySource TenderlyOASIS "
            + "TenderlyPolygonAccountMetadataSource TheGraphOASIS TheGraphStudioStatusQuerySource "
            + "TheSandboxOASIS ThreeFoldPublicNodeMetadataSource UrbitContactBookQuerySource "
            + "WakuStoreQuerySource WorldIDOASIS WorldIdProtocolQuerySource ZkSyncSsoPublicContractSource"),
        (Holochain, "HoloOASIS"),
        (Content, "ArweaveOASIS IPFSOASIS OrbitDBOASIS PinataOASIS"),
        (Network, "ActivityPubOASIS BlueSkyOASIS FarcasterOASIS GUNOASIS MatrixOASIS NostrOASIS OnionOASIS "
            + "PLANOASIS PushProtocolOASIS ScuttlebuttOASIS UrbitOASIS WakuOASIS XMTPOASIS"),
        (Media, "CloudinaryOASIS"),
        (Pod, "SOLIDOASIS"));

    [Fact]
    public void EveryStorageProviderIsMarkedPrivateOrListedAsPublic()
    {
        var classes = ProviderClasses();
        var providers = classes.Keys.Where(name => !classes[name].Abstract && Inherits(classes, name, IsStorage)).ToList();
        Assert.True(providers.Count > 100, "The provider sources were not found: " + providers.Count);

        var unplaced = providers.Where(name => !IsPrivate(classes, name) && !Public.ContainsKey(name)).OrderBy(name => name);
        var both = providers.Where(name => IsPrivate(classes, name) && Public.ContainsKey(name)).OrderBy(name => name);
        var gone = Public.Keys.Except(providers).OrderBy(name => name);

        Assert.True(!unplaced.Any(), "Declare IPrivateAccountStore, or list as public with a reason: " + string.Join(", ", unplaced));
        Assert.True(!both.Any(), "Both marked private and listed as public: " + string.Join(", ", both));
        Assert.True(!gone.Any(), "Listed as public but no such provider: " + string.Join(", ", gone));
    }

    private static Dictionary<string, string> Listed(params (string Why, string Names)[] groups)
        => groups.SelectMany(group => group.Names.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(name => (name, group.Why)))
            .ToDictionary(pair => pair.name, pair => pair.Why);

    private static bool IsStorage(string type) => type is "OASISStorageProviderBase" or "IOASISStorageProvider"
        or "IOASISDBStorageProvider" or "IOASISNETProvider" or "IOASISBlockchainStorageProvider" or "IOASISLocalStorageProvider";

    private static bool IsPrivate(Dictionary<string, ProviderClass> classes, string name)
        => Inherits(classes, name, type => type == "IPrivateAccountStore");

    private static bool Inherits(Dictionary<string, ProviderClass> classes, string name, Func<string, bool> test,
        HashSet<string>? seen = null)
    {
        seen ??= new HashSet<string>();
        return seen.Add(name) && classes.TryGetValue(name, out var found)
            && found.Bases.Any(type => test(type) || Inherits(classes, type, test, seen));
    }

    private sealed class ProviderClass
    {
        public bool Abstract;
        public readonly HashSet<string> Bases = new();
    }

    private static Dictionary<string, ProviderClass> ProviderClasses()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder != null && !Directory.Exists(Path.Combine(folder.FullName, "Providers", "Storage"))) folder = folder.Parent;
        Assert.NotNull(folder);
        var declaration = new Regex(
            @"^[ \t]*(?:public|internal)\s+(?<modifiers>(?:(?:sealed|abstract|partial)\s+)*)class\s+(?<name>\w+)\s*:\s*(?<bases>[^{]+?)\s*(?:\{|\bwhere\b)",
            RegexOptions.Multiline);
        var skipped = new Regex(@"(^|[\\/])(bin|obj|node_modules|external-libs|TestProjects|[^\\/]*(Tests|TestHarness))[\\/]");
        var classes = new Dictionary<string, ProviderClass>();
        string providers = Path.Combine(folder.FullName, "Providers");
        foreach (var file in Directory.EnumerateFiles(providers, "*.cs", SearchOption.AllDirectories))
        {
            if (skipped.IsMatch(Path.GetRelativePath(providers, file))) continue;
            foreach (Match match in declaration.Matches(File.ReadAllText(file)))
            {
                string name = match.Groups["name"].Value;
                if (!classes.TryGetValue(name, out var found)) classes[name] = found = new ProviderClass();
                found.Abstract |= match.Groups["modifiers"].Value.Contains("abstract");
                foreach (var type in match.Groups["bases"].Value.Split(','))
                    found.Bases.Add(Regex.Replace(type.Trim(), "<.*", "").Split('.').Last());
            }
        }
        return classes;
    }
}
