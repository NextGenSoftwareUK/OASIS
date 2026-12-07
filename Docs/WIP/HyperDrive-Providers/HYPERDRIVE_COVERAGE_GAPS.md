# HyperDrive: providers with no matrix row

Warp (Claude), 7 December 2026. The provider list has 240 projects; `HYPERDRIVE_FEATURE_MATRIX.md` has rows for 137. This accounts for the other 103. It was read from source, not run, so nothing here counts as proof.

The track total of 489 (163 providers) is not supported by this: more projects than the 26 remaining in it declare a storage provider. Treat the denominator as open until the last group below has been examined.

## Needs a test account (15)

Hosted only. See ACTIONS-FOR-DAVID.

AlgoliaOASIS, CloudflareOASIS, CloudinaryOASIS, DatabricksOASIS, DiscordOASIS, LensV2OASIS, MotherDuckOASIS, OracleObjectStorageOASIS, PinataOASIS, PLANOASIS, RedshiftOASIS, SnowflakeOASIS, UpstashOASIS, VercelKVOASIS, XataOASIS

## Refuses holon writes, recorded in the roadmap (8)

Written reasons already exist.

EASOASIS, EdgeSQLiteOASIS, FarcasterOASIS, HoloOASIS.Edge, LensOASIS, LoomOASIS, PolybaseOASIS, StoryProtocolOASIS

## Read-only: its own save says so (12)

`SaveHolonAsync` returns an error saying the service is read-only.

AnkrOASIS, BlockscoutOASIS, CovalentOASIS, ENSOffchainOASIS, EspressoSystemsOASIS, GaladrielOASIS, GoldskyOASIS, NansenOASIS, QuickNodeOASIS, SubqueryOASIS, TheGraphOASIS, ZapperOASIS

## Writes need an external signer or tool: its own save says so (12)

`SaveHolonAsync` returns an error naming the signature, key or tool it needs. Not proven; some may be provable on a local chain.

AkashOASIS, AlchemyOASIS, DecentralandOASIS, ENSOASIS, GelatoNetworkOASIS, LayerZeroOASIS, PushProtocolOASIS, SafeOASIS, SuiZkLoginOASIS, TheSandboxOASIS, WorldIDOASIS, ZkSyncSSOOASIS

## Declares a storage provider, not yet examined (30)

Open work: each needs a real-engine proof or a written reason.

ActivityPubOASIS, BiconomyOASIS, BittensorOASIS, ChainlinkFunctionsOASIS, ChainLinkOASIS, ConnextOASIS, DuneAnalyticsOASIS, EigenLayerOASIS, GitcoinPassportOASIS, InfuraOASIS, LitestreamOASIS, LitProtocolOASIS, LivepeerOASIS, MoralisOASIS, MoralisStreamsOASIS, OpenZeppelinDefenderOASIS, OrionProtocolOASIS, PimlicoOASIS, PolkadotOASIS, PolygonIDOASIS, PrivyOASIS, PrivyServerWalletsOASIS, ProviderNameOASIS, ReadyPlayerMeOASIS, ReservoirOASIS, RitualOASIS, TenderlyOASIS, WakuOASIS, XMTPOASIS, ZeroDevOASIS

## Does not declare a storage provider directly (26)

No storage base or interface in its class declaration (bridges, identity, maps, platform variants). Variants that inherit another provider through a helper class would be listed here and still need checking.

AxelarOASIS, CargoOASIS, ChainflipOASIS, CivicOASIS, deBridgeOASIS, GOMapOASIS, GoogleMapsOASIS, HEREMapsOASIS, HolonymOASIS, HoloOASIS.Unity, HyperlaneOASIS, IntelOpenVINOOASIS, LayerZeroV2OASIS, MapboxOASIS, MapLibreOASIS, Neo4jOASIS.Aura, NianticLightshipOASIS, ProofOfHumanityOASIS, ReclaimProtocolOASIS, SelfProtocolOASIS, StargateOASIS, SynapseOASIS, TemporalOASIS, WormholeOASIS, WRLD3DOASIS, zkPassOASIS

