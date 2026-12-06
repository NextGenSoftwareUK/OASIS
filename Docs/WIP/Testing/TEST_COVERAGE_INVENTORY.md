# Test coverage inventory

Policy (David, 2026-12-05): every project, provider and component has a unit test project, an integration test project and a test
harness project; then code coverage goes towards 100%. Owner: Tess (Claude). Regenerated 2026-12-06 from the parent repository and
the submodule commits it pins (`.csproj` files; archived, sample and template projects left out).

## Totals

| Kind | Done/total |
|---|---|
| Unit test project | 284/308 |
| Integration test project | 207/308 |
| Test harness project | 202/308 |
| All three | 189/308 |
| Line coverage | CI gate live (`Scripts/CI/coverage-baseline.json`; first baseline lines 9.53%, branches 11.40% over 17 unit projects) |

Regenerate with `Scripts/Testing/test_inventory_scan.py <worktree> <main repo .git/modules dir> rows.json` then `test_inventory_render.py <out.md> rows.json`. Use the main repository modules directory (`C:/Source/OASIS/.git/modules`), not a worktree one: a worktree store holds only some submodules and silently drops their components. Tests that live in a differently named project are mapped explicitly in `Scripts/Testing/test-project-map.json` (each entry says why).

A test project counts when its name is the component's name plus `.UnitTests`/`.Tests`, `.IntegrationTests` or `.TestHarness`.
The test counts are `[Fact]`, `[Theory]`, `[Test]`, `[TestCase]` and `[TestMethod]` attributes in that project. They show how much
testing exists, not line coverage. Not covered here yet: the npm SDKs (`@oasisomniverse/web4-api` to `web10-api`), the
JavaScript sites and the Python tools, which will be added as their own rows.

## By area

| Area | Components | Unit | Integration | Harness |
|---|---|---|---|---|
| Providers/Storage | 67 | 67/67 | 63/67 | 64/67 |
| Providers/Blockchain | 64 | 63/64 | 50/64 | 49/64 |
| Providers/Network | 49 | 49/49 | 35/49 | 29/49 |
| Providers/Cloud | 18 | 18/18 | 17/18 | 18/18 |
| OASIS Architecture | 14 | 13/14 | 5/14 | 6/14 |
| Providers/Other | 13 | 13/13 | 9/13 | 11/13 |
| Providers/Social | 12 | 12/12 | 12/12 | 12/12 |
| Providers/Maps | 10 | 10/10 | 6/10 | 3/10 |
| STAR ODK | 8 | 4/8 | 2/8 | 2/8 |
| External Libs | 7 | 1/7 | 0/7 | 0/7 |
| Providers/Identity | 7 | 7/7 | 4/7 | 4/7 |
| OASIS Omniverse | 5 | 1/5 | 0/5 | 0/5 |
| ONODE | 5 | 3/5 | 2/5 | 2/5 |
| Providers/Shared | 4 | 4/4 | 1/4 | 1/4 |
| WEB6 | 4 | 2/4 | 1/4 | 0/4 |
| Providers/AI | 3 | 3/3 | 0/3 | 0/3 |
| Scripts | 3 | 2/3 | 0/3 | 0/3 |
| Tools | 3 | 3/3 | 0/3 | 0/3 |
| Native EndPoint | 2 | 1/2 | 0/2 | 1/2 |
| WEB10 | 2 | 2/2 | 0/2 | 0/2 |
| WEB7 | 2 | 2/2 | 0/2 | 0/2 |
| WEB8 | 2 | 2/2 | 0/2 | 0/2 |
| WEB9 | 2 | 2/2 | 0/2 | 0/2 |
| HoloNET-ORM | 1 | 0/1 | 0/1 | 0/1 |
| UnityPackages | 1 | 0/1 | 0/1 | 0/1 |

## Every component

Unit and integration columns give the number of test methods; harness projects are console programs, shown as `yes`. `-` means the project does not exist.

| Component | Path | Unit | Integration | Harness |
|---|---|---|---|---|
| IpfsCore | `External Libs/net-ipfs-core-0.55.0/src` | - | - | - |
| Documentation | `External Libs/net-ipfs-http-client-master/doc` | - | - | - |
| IpfsHttpClient | `External Libs/net-ipfs-http-client-master/src` | - | - | - |
| IpfsHttpClientTests | `External Libs/net-ipfs-http-client-master/test` | - | - | - |
| Spectre.Console.ImageSharp | `External Libs/Spectre.Console/Spectre.Console.ImageSharp` | - | - | - |
| Spectre.Console.Testing | `External Libs/Spectre.Console/Spectre.Console.Testing` | - | - | - |
| Spectre.Console | `External Libs/Spectre.Console/Spectre.Console` | 450 | - | - |
| NextGenSoftware.Holochain.HoloNET.ORM | `HoloNET-ORM` | - | - | - |
| NextGenSoftware.OASIS.API.Native.Integrated.EndPoint.Edge | `Native EndPoint/NextGenSoftware.OASIS.API.Native.Integrated.EndPoint.Edge` | 66 | - | - |
| NextGenSoftware.OASIS.API.Native.Integrated.EndPoint | `Native EndPoint/NextGenSoftware.OASIS.API.Native.Integrated.EndPoint` | - | - | yes |
| NextGenSoftware.OASIS.API.Contracts | `OASIS Architecture/NextGenSoftware.OASIS.API.Contracts` | 11 | 7 | yes |
| NextGenSoftware.OASIS.API.Core | `OASIS Architecture/NextGenSoftware.OASIS.API.Core` | 2742 | - | yes |
| NextGenSoftware.OASIS.API.DNA | `OASIS Architecture/NextGenSoftware.OASIS.API.DNA` | 17 | 23 | yes |
| NextGenSoftware.OASIS.API.Managers | `OASIS Architecture/NextGenSoftware.OASIS.API.Managers` | 14 | 14 | yes |
| NextGenSoftware.OASIS.Common | `OASIS Architecture/NextGenSoftware.OASIS.Common` | 6 | 10 | yes |
| NextGenSoftware.OASIS.Contracts | `OASIS Architecture/NextGenSoftware.OASIS.Contracts` | 5 | - | - |
| NextGenSoftware.OASIS.Edge.Messaging | `OASIS Architecture/NextGenSoftware.OASIS.Edge.Messaging` | 14 | - | - |
| NextGenSoftware.OASIS.Edge.NearbySync.Ble | `OASIS Architecture/NextGenSoftware.OASIS.Edge.NearbySync.Ble` | - | - | - |
| NextGenSoftware.OASIS.Edge.NearbySync | `OASIS Architecture/NextGenSoftware.OASIS.Edge.NearbySync` | 17 | - | - |
| NextGenSoftware.OASIS.Edge.ONET.Runtime | `OASIS Architecture/NextGenSoftware.OASIS.Edge.ONET.Runtime` | 66 | - | - |
| NextGenSoftware.OASIS.Edge.Runtime | `OASIS Architecture/NextGenSoftware.OASIS.Edge.Runtime` | 66 | - | - |
| NextGenSoftware.OASIS.HyperDrive.Synchronization | `OASIS Architecture/NextGenSoftware.OASIS.HyperDrive.Synchronization` | 9 | - | - |
| NextGenSoftware.OASIS.OASISBootLoader | `OASIS Architecture/NextGenSoftware.OASIS.OASISBootLoader` | 14 | 10 | yes |
| NextGenSoftware.OASIS.ONET | `OASIS Architecture/NextGenSoftware.OASIS.ONET` | 6 | - | - |
| OGEditorSDK.Native | `OASIS Omniverse/OGEditorSDK/Native` | - | - | - |
| OGEditorSDK | `OASIS Omniverse/OGEditorSDK` | - | - | - |
| NextGenSoftware.OGEngine.Client.Edge | `OASIS Omniverse/OGEngineClient/Edge` | - | - | - |
| OGEngineClient | `OASIS Omniverse/OGEngineClient` | - | - | - |
| OGEngine.Shared | `OASIS Omniverse/OGEngineClient/Shared` | 6 | - | - |
| NextGenSoftware.OASIS.API.ONODE.Core | `ONODE/NextGenSoftware.OASIS.API.ONODE.Core` | 273 | 50 | yes |
| NextGenSoftware.OASIS.API.ONODE.WebAPI | `ONODE/NextGenSoftware.OASIS.API.ONODE.WebAPI` | 996 | 67 | yes |
| NextGenSoftware.OASIS.ONODE.Client | `ONODE/ONODEManager/NextGenSoftware.OASIS.ONODE.Client` | - | - | - |
| NextGenSoftware.OASIS.ONODE.Manager | `ONODE/ONODEManager/NextGenSoftware.OASIS.ONODE.Manager` | 18 | - | - |
| NextGenSoftware.OASIS.ONODE.Service | `ONODE/ONODEManager/NextGenSoftware.OASIS.ONODE.Service` | - | - | - |
| NextGenSoftware.OASIS.API.Providers.BittensorOASIS | `Providers/AI/NextGenSoftware.OASIS.API.Providers.BittensorOASIS` | 11 | - | - |
| NextGenSoftware.OASIS.API.Providers.GaladrielOASIS | `Providers/AI/NextGenSoftware.OASIS.API.Providers.GaladrielOASIS` | 1 | - | - |
| NextGenSoftware.OASIS.API.Providers.RitualOASIS | `Providers/AI/NextGenSoftware.OASIS.API.Providers.RitualOASIS` | 2 | - | - |
| NextGenSoftware.OASIS.API.Providers.AbstractOASIS | `Providers/Blockchain/NextGenSoftware.OASIS.API.Providers.AbstractOASIS` | 5 | 5 | yes |
| NextGenSoftware.OASIS.API.Providers.AlgorandOASIS | `Providers/Blockchain/NextGenSoftware.OASIS.API.Providers.AlgorandOASIS` | 8 | 28 | yes |
| NextGenSoftware.OASIS.API.Providers.AptosOASIS | `Providers/Blockchain/NextGenSoftware.OASIS.API.Providers.AptosOASIS` | 21 | 14 | yes |
| NextGenSoftware.OASIS.API.Providers.ArbitrumOASIS | `Providers/Blockchain/NextGenSoftware.OASIS.API.Providers.ArbitrumOASIS` | 16 | 3 | yes |
| NextGenSoftware.OASIS.API.Providers.AvalancheOASIS | `Providers/Blockchain/NextGenSoftware.OASIS.API.Providers.AvalancheOASIS` | 2 | 3 | yes |
| NextGenSoftware.OASIS.API.Providers.AxelarOASIS | `Providers/Blockchain/NextGenSoftware.OASIS.API.Providers.AxelarOASIS` | 10 | - | - |
| NextGenSoftware.OASIS.API.Providers.AztecOASIS | `Providers/Blockchain/NextGenSoftware.OASIS.API.Providers.AztecOASIS` | 10 | 6 | yes |
| NextGenSoftware.OASIS.API.Providers.BasechainOASIS | `Providers/Blockchain/NextGenSoftware.OASIS.API.Providers.BasechainOASIS` | 5 | 5 | yes |
| NextGenSoftware.OASIS.API.Providers.BaseOASIS | `Providers/Blockchain/NextGenSoftware.OASIS.API.Providers.BaseOASIS` | 2 | 3 | yes |
| NextGenSoftware.OASIS.API.Providers.BerachainOASIS | `Providers/Blockchain/NextGenSoftware.OASIS.API.Providers.BerachainOASIS` | 5 | 5 | yes |
| NextGenSoftware.OASIS.API.Providers.BitcoinOASIS | `Providers/Blockchain/NextGenSoftware.OASIS.API.Providers.BitcoinOASIS` | 11 | 20 | yes |
| NextGenSoftware.OASIS.API.Providers.BlockStackOASIS | `Providers/Blockchain/NextGenSoftware.OASIS.API.Providers.BlockStackOASIS` | 13 | 2 | yes |
| NextGenSoftware.OASIS.API.Providers.BNBChainOASIS | `Providers/Blockchain/NextGenSoftware.OASIS.API.Providers.BNBChainOASIS` | 7 | 9 | yes |
| NextGenSoftware.OASIS.API.Providers.CardanoOASIS | `Providers/Blockchain/NextGenSoftware.OASIS.API.Providers.CardanoOASIS` | 10 | 8 | yes |
| NextGenSoftware.OASIS.API.Providers.CeramicOASIS | `Providers/Blockchain/NextGenSoftware.OASIS.API.Providers.CeramicOASIS` | 5 | 1 | yes |
| NextGenSoftware.OASIS.API.Providers.ChainflipOASIS | `Providers/Blockchain/NextGenSoftware.OASIS.API.Providers.ChainflipOASIS` | 9 | - | - |
| NextGenSoftware.OASIS.API.Providers.ChainlinkFunctionsOASIS | `Providers/Blockchain/NextGenSoftware.OASIS.API.Providers.ChainlinkFunctionsOASIS` | 9 | - | - |
| NextGenSoftware.OASIS.API.Providers.ChainLinkOASIS | `Providers/Blockchain/NextGenSoftware.OASIS.API.Providers.ChainLinkOASIS` | 11 | 9 | yes |
| NextGenSoftware.OASIS.API.Providers.ConnextOASIS | `Providers/Blockchain/NextGenSoftware.OASIS.API.Providers.ConnextOASIS` | 10 | 6 | - |
| NextGenSoftware.OASIS.API.Providers.CosmosBlockChainOASIS | `Providers/Blockchain/NextGenSoftware.OASIS.API.Providers.CosmosBlockChainOASIS` | 95 | 26 | yes |
| NextGenSoftware.OASIS.API.Providers.deBridgeOASIS | `Providers/Blockchain/NextGenSoftware.OASIS.API.Providers.deBridgeOASIS` | 8 | - | - |
| NextGenSoftware.OASIS.API.Providers.EigenLayerOASIS | `Providers/Blockchain/NextGenSoftware.OASIS.API.Providers.EigenLayerOASIS` | 8 | - | - |
| NextGenSoftware.OASIS.API.Providers.ElrondOASIS | `Providers/Blockchain/NextGenSoftware.OASIS.API.Providers.ElrondOASIS` | 14 | 6 | yes |
| EOSNewYork.EOSCore | `Providers/Blockchain/NextGenSoftware.OASIS.API.Providers.EOSIOOASIS/EOSNewYork.EOSCore` | - | - | - |
| NextGenSoftware.OASIS.API.Providers.EOSIOOASIS | `Providers/Blockchain/NextGenSoftware.OASIS.API.Providers.EOSIOOASIS` | 12 | 7 | yes |
| NextGenSoftware.OASIS.API.Providers.EspressoSystemsOASIS | `Providers/Blockchain/NextGenSoftware.OASIS.API.Providers.EspressoSystemsOASIS` | 9 | 3 | - |
| NextGenSoftware.OASIS.API.Providers.EthereumOASIS | `Providers/Blockchain/NextGenSoftware.OASIS.API.Providers.EthereumOASIS` | 2 | 217 | yes |
| NextGenSoftware.OASIS.API.Providers.FantomOASIS | `Providers/Blockchain/NextGenSoftware.OASIS.API.Providers.FantomOASIS` | 2 | 9 | yes |
| NextGenSoftware.OASIS.API.Providers.FhenixOASIS | `Providers/Blockchain/NextGenSoftware.OASIS.API.Providers.FhenixOASIS` | 8 | - | yes |
| NextGenSoftware.OASIS.API.Providers.FilecoinOASIS | `Providers/Blockchain/NextGenSoftware.OASIS.API.Providers.FilecoinOASIS` | 4 | 7 | yes |
| NextGenSoftware.OASIS.API.Providers.FlowOASIS | `Providers/Blockchain/NextGenSoftware.OASIS.API.Providers.FlowOASIS` | 8 | 6 | yes |
| NextGenSoftware.OASIS.API.Providers.GelatoNetworkOASIS | `Providers/Blockchain/NextGenSoftware.OASIS.API.Providers.GelatoNetworkOASIS` | 9 | - | - |
| NextGenSoftware.OASIS.API.Providers.HashgraphOASIS | `Providers/Blockchain/NextGenSoftware.OASIS.API.Providers.HashgraphOASIS` | 51 | 158 | yes |
| NextGenSoftware.OASIS.API.Providers.HyperlaneOASIS | `Providers/Blockchain/NextGenSoftware.OASIS.API.Providers.HyperlaneOASIS` | 7 | - | - |
| NextGenSoftware.OASIS.API.Providers.ImmutableZkEVMOASIS | `Providers/Blockchain/NextGenSoftware.OASIS.API.Providers.ImmutableZkEVMOASIS` | 7 | - | yes |
| NextGenSoftware.OASIS.API.Providers.LayerZeroV2OASIS | `Providers/Blockchain/NextGenSoftware.OASIS.API.Providers.LayerZeroV2OASIS` | 7 | 1 | - |
| NextGenSoftware.OASIS.API.Providers.LineaOASIS | `Providers/Blockchain/NextGenSoftware.OASIS.API.Providers.LineaOASIS` | 2 | 6 | yes |
| NextGenSoftware.OASIS.API.Providers.MidenOASIS | `Providers/Blockchain/NextGenSoftware.OASIS.API.Providers.MidenOASIS` | 10 | 7 | yes |
| NextGenSoftware.OASIS.API.Providers.MonadOASIS | `Providers/Blockchain/NextGenSoftware.OASIS.API.Providers.MonadOASIS` | 5 | 5 | yes |
| NextGenSoftware.OASIS.API.Providers.MoralisOASIS | `Providers/Blockchain/NextGenSoftware.OASIS.API.Providers.MoralisOASIS` | 8 | 6 | yes |
| NextGenSoftware.OASIS.API.Providers.NEAROASIS | `Providers/Blockchain/NextGenSoftware.OASIS.API.Providers.NEAROASIS` | 121 | 40 | yes |
| NextGenSoftware.OASIS.API.Providers.OpenZeppelinDefenderOASIS | `Providers/Blockchain/NextGenSoftware.OASIS.API.Providers.OpenZeppelinDefenderOASIS` | 7 | - | - |
| NextGenSoftware.OASIS.API.Providers.OptimismOASIS | `Providers/Blockchain/NextGenSoftware.OASIS.API.Providers.OptimismOASIS` | 2 | 2 | yes |
| NextGenSoftware.OASIS.API.Providers.PolkadotOASIS | `Providers/Blockchain/NextGenSoftware.OASIS.API.Providers.PolkadotOASIS` | 103 | 34 | yes |
| NextGenSoftware.OASIS.API.Providers.PolygonOASIS | `Providers/Blockchain/NextGenSoftware.OASIS.API.Providers.PolygonOASIS` | 2 | 3 | yes |
| NextGenSoftware.OASIS.API.Providers.RadixOASIS | `Providers/Blockchain/NextGenSoftware.OASIS.API.Providers.RadixOASIS` | 21 | 8 | yes |
| NextGenSoftware.OASIS.API.Providers.RoninOASIS | `Providers/Blockchain/NextGenSoftware.OASIS.API.Providers.RoninOASIS` | 7 | - | yes |
| NextGenSoftware.OASIS.API.Providers.RootstockOASIS | `Providers/Blockchain/NextGenSoftware.OASIS.API.Providers.RootstockOASIS` | 2 | 2 | yes |
| NextGenSoftware.OASIS.API.Providers.ScrollOASIS | `Providers/Blockchain/NextGenSoftware.OASIS.API.Providers.ScrollOASIS` | 2 | 6 | yes |
| NextGenSoftware.OASIS.API.Providers.SeiOASIS | `Providers/Blockchain/NextGenSoftware.OASIS.API.Providers.SeiOASIS` | 5 | 5 | yes |
| NextGenSoftware.OASIS.API.Providers.SOLANAOASIS | `Providers/Blockchain/NextGenSoftware.OASIS.API.Providers.SOLANAOASIS` | 184 | 12 | yes |
| NextGenSoftware.OASIS.API.Providers.StargateOASIS | `Providers/Blockchain/NextGenSoftware.OASIS.API.Providers.StargateOASIS` | 9 | - | - |
| NextGenSoftware.OASIS.API.Providers.StarknetOASIS | `Providers/Blockchain/NextGenSoftware.OASIS.API.Providers.StarknetOASIS` | 22 | 7 | yes |
| NextGenSoftware.OASIS.API.Providers.StellarOASIS | `Providers/Blockchain/NextGenSoftware.OASIS.API.Providers.StellarOASIS` | 15 | 7 | yes |
| NextGenSoftware.OASIS.API.Providers.SuiOASIS | `Providers/Blockchain/NextGenSoftware.OASIS.API.Providers.SuiOASIS` | 80 | 33 | yes |
| NextGenSoftware.OASIS.API.Providers.SynapseOASIS | `Providers/Blockchain/NextGenSoftware.OASIS.API.Providers.SynapseOASIS` | 8 | - | - |
| NextGenSoftware.OASIS.API.Providers.TelosOASIS | `Providers/Blockchain/NextGenSoftware.OASIS.API.Providers.TelosOASIS` | 4 | 3 | yes |
| NextGenSoftware.OASIS.API.Providers.TONOASIS | `Providers/Blockchain/NextGenSoftware.OASIS.API.Providers.TONOASIS` | 26 | 8 | yes |
| NextGenSoftware.OASIS.API.Providers.TRONOASIS | `Providers/Blockchain/NextGenSoftware.OASIS.API.Providers.TRONOASIS` | 185 | 19 | yes |
| NextGenSoftware.OASIS.API.Providers.Web3CoreOASIS | `Providers/Blockchain/NextGenSoftware.OASIS.API.Providers.Web3CoreOASIS` | 97 | 6 | yes |
| NextGenSoftware.OASIS.API.Providers.WormholeOASIS | `Providers/Blockchain/NextGenSoftware.OASIS.API.Providers.WormholeOASIS` | 7 | 1 | - |
| NextGenSoftware.OASIS.API.Providers.XRPLOASIS | `Providers/Blockchain/NextGenSoftware.OASIS.API.Providers.XRPLOASIS` | 10 | 7 | yes |
| NextGenSoftware.OASIS.API.Providers.ZcashOASIS | `Providers/Blockchain/NextGenSoftware.OASIS.API.Providers.ZcashOASIS` | 24 | 7 | yes |
| NextGenSoftware.OASIS.API.Providers.ZkSyncOASIS | `Providers/Blockchain/NextGenSoftware.OASIS.API.Providers.ZkSyncOASIS` | 2 | 6 | yes |
| NextGenSoftware.OASIS.API.Providers.AppwriteOASIS | `Providers/Cloud/NextGenSoftware.OASIS.API.Providers.AppwriteOASIS` | 13 | 7 | yes |
| NextGenSoftware.OASIS.API.Providers.AWSOASIS | `Providers/Cloud/NextGenSoftware.OASIS.API.Providers.AWSOASIS` | 35 | 61 | yes |
| NextGenSoftware.OASIS.API.Providers.AWSS3OASIS | `Providers/Cloud/NextGenSoftware.OASIS.API.Providers.AWSS3OASIS` | 2 | - | yes |
| NextGenSoftware.OASIS.API.Providers.AzureCosmosDBOASIS | `Providers/Cloud/NextGenSoftware.OASIS.API.Providers.AzureCosmosDBOASIS` | 113 | 83 | yes |
| NextGenSoftware.OASIS.API.Providers.AzureStorageOASIS | `Providers/Cloud/NextGenSoftware.OASIS.API.Providers.AzureStorageOASIS` | 47 | 56 | yes |
| NextGenSoftware.OASIS.API.Providers.CloudflareD1OASIS | `Providers/Cloud/NextGenSoftware.OASIS.API.Providers.CloudflareD1OASIS` | 5 | 9 | yes |
| NextGenSoftware.OASIS.API.Providers.CloudflareOASIS | `Providers/Cloud/NextGenSoftware.OASIS.API.Providers.CloudflareOASIS` | 22 | 6 | yes |
| NextGenSoftware.OASIS.API.Providers.ConvexOASIS | `Providers/Cloud/NextGenSoftware.OASIS.API.Providers.ConvexOASIS` | 17 | 3 | yes |
| NextGenSoftware.OASIS.API.Providers.DynamoDBOASIS | `Providers/Cloud/NextGenSoftware.OASIS.API.Providers.DynamoDBOASIS` | 124 | 49 | yes |
| NextGenSoftware.OASIS.API.Providers.FaunaOASIS | `Providers/Cloud/NextGenSoftware.OASIS.API.Providers.FaunaOASIS` | 5 | 7 | yes |
| NextGenSoftware.OASIS.API.Providers.FirebaseOASIS | `Providers/Cloud/NextGenSoftware.OASIS.API.Providers.FirebaseOASIS` | 24 | 12 | yes |
| NextGenSoftware.OASIS.API.Providers.GoogleCloudOASIS | `Providers/Cloud/NextGenSoftware.OASIS.API.Providers.GoogleCloudOASIS` | 126 | 53 | yes |
| NextGenSoftware.OASIS.API.Providers.NeonOASIS | `Providers/Cloud/NextGenSoftware.OASIS.API.Providers.NeonOASIS` | 8 | 2 | yes |
| NextGenSoftware.OASIS.API.Providers.OracleObjectStorageOASIS | `Providers/Cloud/NextGenSoftware.OASIS.API.Providers.OracleObjectStorageOASIS` | 35 | 1 | yes |
| NextGenSoftware.OASIS.API.Providers.PocketBaseOASIS | `Providers/Cloud/NextGenSoftware.OASIS.API.Providers.PocketBaseOASIS` | 22 | 14 | yes |
| NextGenSoftware.OASIS.API.Providers.SupabaseOASIS | `Providers/Cloud/NextGenSoftware.OASIS.API.Providers.SupabaseOASIS` | 19 | 10 | yes |
| NextGenSoftware.OASIS.API.Providers.TursoOASIS | `Providers/Cloud/NextGenSoftware.OASIS.API.Providers.TursoOASIS` | 5 | 24 | yes |
| NextGenSoftware.OASIS.API.Providers.UpstashOASIS | `Providers/Cloud/NextGenSoftware.OASIS.API.Providers.UpstashOASIS` | 29 | 8 | yes |
| NextGenSoftware.OASIS.API.Providers.ENSOffchainOASIS | `Providers/Identity/NextGenSoftware.OASIS.API.Providers.ENSOffchainOASIS` | 7 | 2 | yes |
| NextGenSoftware.OASIS.API.Providers.HolonymOASIS | `Providers/Identity/NextGenSoftware.OASIS.API.Providers.HolonymOASIS` | 10 | - | - |
| NextGenSoftware.OASIS.API.Providers.PolygonIDOASIS | `Providers/Identity/NextGenSoftware.OASIS.API.Providers.PolygonIDOASIS` | 9 | 1 | yes |
| NextGenSoftware.OASIS.API.Providers.PrivyServerWalletsOASIS | `Providers/Identity/NextGenSoftware.OASIS.API.Providers.PrivyServerWalletsOASIS` | 9 | 1 | yes |
| NextGenSoftware.OASIS.API.Providers.ProofOfHumanityOASIS | `Providers/Identity/NextGenSoftware.OASIS.API.Providers.ProofOfHumanityOASIS` | 3 | - | - |
| NextGenSoftware.OASIS.API.Providers.SelfProtocolOASIS | `Providers/Identity/NextGenSoftware.OASIS.API.Providers.SelfProtocolOASIS` | 12 | - | - |
| NextGenSoftware.OASIS.API.Providers.zkPassOASIS | `Providers/Identity/NextGenSoftware.OASIS.API.Providers.zkPassOASIS` | 7 | 2 | yes |
| NextGenSoftware.OASIS.API.Providers.DecentralandOASIS | `Providers/Maps/NextGenSoftware.OASIS.API.Providers.DecentralandOASIS` | 1 | 1 | - |
| NextGenSoftware.OASIS.API.Providers.GOMapOASIS | `Providers/Maps/NextGenSoftware.OASIS.API.Providers.GOMapOASIS` | 79 | 10 | yes |
| NextGenSoftware.OASIS.API.Providers.GoogleMapsOASIS | `Providers/Maps/NextGenSoftware.OASIS.API.Providers.GoogleMapsOASIS` | 1 | 1 | - |
| NextGenSoftware.OASIS.API.Providers.HEREMapsOASIS | `Providers/Maps/NextGenSoftware.OASIS.API.Providers.HEREMapsOASIS` | 1 | 1 | - |
| NextGenSoftware.OASIS.API.Providers.MapboxOASIS | `Providers/Maps/NextGenSoftware.OASIS.API.Providers.MapboxOASIS` | 9 | 1 | yes |
| NextGenSoftware.OASIS.API.Providers.MapLibreOASIS | `Providers/Maps/NextGenSoftware.OASIS.API.Providers.MapLibreOASIS` | 11 | - | - |
| NextGenSoftware.OASIS.API.Providers.NianticLightshipOASIS | `Providers/Maps/NextGenSoftware.OASIS.API.Providers.NianticLightshipOASIS` | 1 | - | - |
| NextGenSoftware.OASIS.API.Providers.ReadyPlayerMeOASIS | `Providers/Maps/NextGenSoftware.OASIS.API.Providers.ReadyPlayerMeOASIS` | 1 | - | - |
| NextGenSoftware.OASIS.API.Providers.TheSandboxOASIS | `Providers/Maps/NextGenSoftware.OASIS.API.Providers.TheSandboxOASIS` | 6 | - | - |
| NextGenSoftware.OASIS.API.Providers.WRLD3DOASIS | `Providers/Maps/NextGenSoftware.OASIS.API.Providers.WRLD3DOASIS` | 3 | 3 | yes |
| NextGenSoftware.OASIS.API.Providers.ActivityPubOASIS | `Providers/Network/NextGenSoftware.OASIS.API.Providers.ActivityPubOASIS` | 122 | 20 | yes |
| NextGenSoftware.OASIS.API.Providers.AkashOASIS | `Providers/Network/NextGenSoftware.OASIS.API.Providers.AkashOASIS` | 5 | 5 | yes |
| NextGenSoftware.OASIS.API.Providers.AlchemyOASIS | `Providers/Network/NextGenSoftware.OASIS.API.Providers.AlchemyOASIS` | 5 | 5 | yes |
| NextGenSoftware.OASIS.API.Providers.AnkrOASIS | `Providers/Network/NextGenSoftware.OASIS.API.Providers.AnkrOASIS` | 8 | - | - |
| NextGenSoftware.OASIS.API.Providers.BiconomyOASIS | `Providers/Network/NextGenSoftware.OASIS.API.Providers.BiconomyOASIS` | 8 | - | - |
| NextGenSoftware.OASIS.API.Providers.BlockscoutOASIS | `Providers/Network/NextGenSoftware.OASIS.API.Providers.BlockscoutOASIS` | 8 | 1 | - |
| NextGenSoftware.OASIS.API.Providers.CelestiaOASIS | `Providers/Network/NextGenSoftware.OASIS.API.Providers.CelestiaOASIS` | 14 | 2 | yes |
| NextGenSoftware.OASIS.API.Providers.CivicOASIS | `Providers/Network/NextGenSoftware.OASIS.API.Providers.CivicOASIS` | 9 | 5 | - |
| NextGenSoftware.OASIS.API.Providers.CovalentOASIS | `Providers/Network/NextGenSoftware.OASIS.API.Providers.CovalentOASIS` | 7 | - | - |
| NextGenSoftware.OASIS.API.Providers.DuneAnalyticsOASIS | `Providers/Network/NextGenSoftware.OASIS.API.Providers.DuneAnalyticsOASIS` | 8 | - | - |
| NextGenSoftware.OASIS.API.Providers.EASOASIS | `Providers/Network/NextGenSoftware.OASIS.API.Providers.EASOASIS` | 8 | 1 | - |
| NextGenSoftware.OASIS.API.Providers.EclipseOASIS | `Providers/Network/NextGenSoftware.OASIS.API.Providers.EclipseOASIS` | 7 | 7 | yes |
| NextGenSoftware.OASIS.API.Providers.ENSOASIS | `Providers/Network/NextGenSoftware.OASIS.API.Providers.ENSOASIS` | 5 | 5 | yes |
| NextGenSoftware.OASIS.API.Providers.GitcoinPassportOASIS | `Providers/Network/NextGenSoftware.OASIS.API.Providers.GitcoinPassportOASIS` | 5 | 5 | yes |
| NextGenSoftware.OASIS.API.Providers.GoldskyOASIS | `Providers/Network/NextGenSoftware.OASIS.API.Providers.GoldskyOASIS` | 7 | - | - |
| NextGenSoftware.OASIS.API.Providers.HoloOASIS.Desktop | `Providers/Network/NextGenSoftware.OASIS.API.Providers.HoloOASIS.Desktop` | 6 | 0 | yes |
| NextGenSoftware.OASIS.API.Providers.HoloOASIS.Edge | `Providers/Network/NextGenSoftware.OASIS.API.Providers.HoloOASIS.Edge` | 11 | 0 | - |
| NextGenSoftware.OASIS.API.Providers.HoloOASIS.Unity | `Providers/Network/NextGenSoftware.OASIS.API.Providers.HoloOASIS.Unity` | 8 | 0 | yes |
| NextGenSoftware.OASIS.API.Providers.HoloOASIS | `Providers/Network/NextGenSoftware.OASIS.API.Providers.HoloOASIS` | 14 | 10 | yes |
| NextGenSoftware.OASIS.API.Providers.InfuraOASIS | `Providers/Network/NextGenSoftware.OASIS.API.Providers.InfuraOASIS` | 5 | 5 | yes |
| NextGenSoftware.OASIS.API.Providers.IPFSOASIS | `Providers/Network/NextGenSoftware.OASIS.API.Providers.IPFSOASIS` | 76 | 8 | yes |
| NextGenSoftware.OASIS.API.Providers.LayerZeroOASIS | `Providers/Network/NextGenSoftware.OASIS.API.Providers.LayerZeroOASIS` | 8 | 5 | yes |
| NextGenSoftware.OASIS.API.Providers.LivepeerOASIS | `Providers/Network/NextGenSoftware.OASIS.API.Providers.LivepeerOASIS` | 5 | 5 | yes |
| NextGenSoftware.OASIS.API.Providers.MoralisStreamsOASIS | `Providers/Network/NextGenSoftware.OASIS.API.Providers.MoralisStreamsOASIS` | 7 | - | - |
| NextGenSoftware.OASIS.API.Providers.NansenOASIS | `Providers/Network/NextGenSoftware.OASIS.API.Providers.NansenOASIS` | 7 | - | - |
| NextGenSoftware.OASIS.API.Providers.NATSJetStreamOASIS | `Providers/Network/NextGenSoftware.OASIS.API.Providers.NATSJetStreamOASIS` | 9 | 3 | yes |
| NextGenSoftware.OASIS.API.Providers.PimlicoOASIS | `Providers/Network/NextGenSoftware.OASIS.API.Providers.PimlicoOASIS` | 9 | - | - |
| NextGenSoftware.OASIS.API.Providers.PinataOASIS | `Providers/Network/NextGenSoftware.OASIS.API.Providers.PinataOASIS` | 1 | 2 | yes |
| NextGenSoftware.OASIS.API.Providers.PolybaseOASIS | `Providers/Network/NextGenSoftware.OASIS.API.Providers.PolybaseOASIS` | 5 | 6 | yes |
| NextGenSoftware.OASIS.API.Providers.PrivyOASIS | `Providers/Network/NextGenSoftware.OASIS.API.Providers.PrivyOASIS` | 5 | 5 | yes |
| NextGenSoftware.OASIS.API.Providers.PushProtocolOASIS | `Providers/Network/NextGenSoftware.OASIS.API.Providers.PushProtocolOASIS` | 5 | 5 | yes |
| NextGenSoftware.OASIS.API.Providers.QuickNodeOASIS | `Providers/Network/NextGenSoftware.OASIS.API.Providers.QuickNodeOASIS` | 6 | - | - |
| NextGenSoftware.OASIS.API.Providers.ReclaimProtocolOASIS | `Providers/Network/NextGenSoftware.OASIS.API.Providers.ReclaimProtocolOASIS` | 7 | 5 | - |
| NextGenSoftware.OASIS.API.Providers.ReservoirOASIS | `Providers/Network/NextGenSoftware.OASIS.API.Providers.ReservoirOASIS` | 7 | - | - |
| NextGenSoftware.OASIS.API.Providers.SafeOASIS | `Providers/Network/NextGenSoftware.OASIS.API.Providers.SafeOASIS` | 5 | 5 | yes |
| NextGenSoftware.OASIS.API.Providers.ScuttlebuttOASIS | `Providers/Network/NextGenSoftware.OASIS.API.Providers.ScuttlebuttOASIS` | 5 | 1 | yes |
| NextGenSoftware.OASIS.API.Providers.SignProtocolOASIS | `Providers/Network/NextGenSoftware.OASIS.API.Providers.SignProtocolOASIS` | 4 | 3 | yes |
| NextGenSoftware.OASIS.API.Providers.SOLIDOASIS | `Providers/Network/NextGenSoftware.OASIS.API.Providers.SOLIDOASIS` | 129 | 21 | yes |
| NextGenSoftware.OASIS.API.Providers.SubqueryOASIS | `Providers/Network/NextGenSoftware.OASIS.API.Providers.SubqueryOASIS` | 7 | 3 | - |
| NextGenSoftware.OASIS.API.Providers.SuiZkLoginOASIS | `Providers/Network/NextGenSoftware.OASIS.API.Providers.SuiZkLoginOASIS` | 5 | 5 | yes |
| NextGenSoftware.OASIS.API.Providers.TablelandOASIS | `Providers/Network/NextGenSoftware.OASIS.API.Providers.TablelandOASIS` | 7 | 2 | yes |
| NextGenSoftware.OASIS.API.Providers.TelegramOASIS | `Providers/Network/NextGenSoftware.OASIS.API.Providers.TelegramOASIS` | 5 | 6 | yes |
| NextGenSoftware.OASIS.API.Providers.TenderlyOASIS | `Providers/Network/NextGenSoftware.OASIS.API.Providers.TenderlyOASIS` | 7 | - | - |
| NextGenSoftware.OASIS.API.Providers.ThreeFoldOASIS | `Providers/Network/NextGenSoftware.OASIS.API.Providers.ThreeFoldOASIS` | 13 | 4 | yes |
| NextGenSoftware.OASIS.API.Providers.WakuOASIS | `Providers/Network/NextGenSoftware.OASIS.API.Providers.WakuOASIS` | 10 | 8 | yes |
| NextGenSoftware.OASIS.API.Providers.XMTPOASIS | `Providers/Network/NextGenSoftware.OASIS.API.Providers.XMTPOASIS` | 7 | - | - |
| NextGenSoftware.OASIS.API.Providers.ZapperOASIS | `Providers/Network/NextGenSoftware.OASIS.API.Providers.ZapperOASIS` | 6 | - | - |
| NextGenSoftware.OASIS.API.Providers.ZeroDevOASIS | `Providers/Network/NextGenSoftware.OASIS.API.Providers.ZeroDevOASIS` | 7 | - | - |
| NextGenSoftware.OASIS.API.Providers.ZkSyncSSOOASIS | `Providers/Network/NextGenSoftware.OASIS.API.Providers.ZkSyncSSOOASIS` | 5 | 5 | yes |
| NextGenSoftware.OASIS.API.Core.Apollo.Server | `Providers/Other/NextGenSoftware.OASIS.API.Core.Apollo.Server` | 2 | - | yes |
| NextGenSoftware.OASIS.API.Core.ARC.Membrane | `Providers/Other/NextGenSoftware.OASIS.API.Core.ARC.Membrane` | 1 | - | yes |
| NextGenSoftware.OASIS.API.Providers.CargoOASIS | `Providers/Other/NextGenSoftware.OASIS.API.Providers.CargoOASIS` | 7 | 6 | yes |
| NextGenSoftware.OASIS.API.Providers.DaprOASIS | `Providers/Other/NextGenSoftware.OASIS.API.Providers.DaprOASIS` | 1 | 2 | yes |
| NextGenSoftware.OASIS.API.Providers.GUNOASIS | `Providers/Other/NextGenSoftware.OASIS.API.Providers.GUNOASIS` | 7 | 2 | yes |
| NextGenSoftware.OASIS.API.Providers.IntelOpenVINOOASIS | `Providers/Other/NextGenSoftware.OASIS.API.Providers.IntelOpenVINOOASIS` | 17 | - | - |
| NextGenSoftware.OASIS.API.Providers.ONION-Protocol | `Providers/Other/NextGenSoftware.OASIS.API.Providers.ONION-Protocol` | 10 | - | yes |
| NextGenSoftware.OASIS.API.Providers.OrbitDBOASIS | `Providers/Other/NextGenSoftware.OASIS.API.Providers.OrbitDBOASIS` | 7 | 1 | yes |
| NextGenSoftware.OASIS.API.Providers.OrionProtocolOASIS | `Providers/Other/NextGenSoftware.OASIS.API.Providers.OrionProtocolOASIS` | 1 | 6 | yes |
| NextGenSoftware.OASIS.API.Providers.PLANOASIS | `Providers/Other/NextGenSoftware.OASIS.API.Providers.PLANOASIS` | 1 | 4 | yes |
| NextGenSoftware.OASIS.API.Providers.SEEDSOASIS | `Providers/Other/NextGenSoftware.OASIS.API.Providers.SEEDSOASIS` | 1 | 4 | yes |
| NextGenSoftware.OASIS.API.Providers.TemporalOASIS | `Providers/Other/NextGenSoftware.OASIS.API.Providers.TemporalOASIS` | 1 | 3 | - |
| NextGenSoftware.OASIS.API.Providers.UrbitOASIS | `Providers/Other/NextGenSoftware.OASIS.API.Providers.UrbitOASIS` | 8 | 7 | yes |
| NextGenSoftware.OASIS.Providers.Shared.CrossChain | `Providers/Shared/NextGenSoftware.OASIS.Providers.Shared.CrossChain` | 4 | - | - |
| NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage | `Providers/Shared/NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage` | 593 | - | - |
| NextGenSoftware.OASIS.Providers.Shared.Maps | `Providers/Shared/NextGenSoftware.OASIS.Providers.Shared.Maps` | 12 | 2 | yes |
| NextGenSoftware.OASIS.Providers.Shared.S3 | `Providers/Shared/NextGenSoftware.OASIS.Providers.Shared.S3` | 7 | - | - |
| NextGenSoftware.OASIS.API.Providers.BlueSkyOASIS | `Providers/Social/NextGenSoftware.OASIS.API.Providers.BlueSkyOASIS` | 14 | 2 | yes |
| NextGenSoftware.OASIS.API.Providers.DiscordOASIS | `Providers/Social/NextGenSoftware.OASIS.API.Providers.DiscordOASIS` | 5 | 5 | yes |
| NextGenSoftware.OASIS.API.Providers.FarcasterOASIS | `Providers/Social/NextGenSoftware.OASIS.API.Providers.FarcasterOASIS` | 5 | 6 | yes |
| NextGenSoftware.OASIS.API.Providers.LensOASIS | `Providers/Social/NextGenSoftware.OASIS.API.Providers.LensOASIS` | 9 | 8 | yes |
| NextGenSoftware.OASIS.API.Providers.LensV2OASIS | `Providers/Social/NextGenSoftware.OASIS.API.Providers.LensV2OASIS` | 5 | 5 | yes |
| NextGenSoftware.OASIS.API.Providers.LitProtocolOASIS | `Providers/Social/NextGenSoftware.OASIS.API.Providers.LitProtocolOASIS` | 5 | 5 | yes |
| NextGenSoftware.OASIS.API.Providers.LoomOASIS | `Providers/Social/NextGenSoftware.OASIS.API.Providers.LoomOASIS` | 5 | 5 | yes |
| NextGenSoftware.OASIS.API.Providers.MatrixOASIS | `Providers/Social/NextGenSoftware.OASIS.API.Providers.MatrixOASIS` | 10 | 2 | yes |
| NextGenSoftware.OASIS.API.Providers.NostrOASIS | `Providers/Social/NextGenSoftware.OASIS.API.Providers.NostrOASIS` | 18 | 7 | yes |
| NextGenSoftware.OASIS.API.Providers.StoryProtocolOASIS | `Providers/Social/NextGenSoftware.OASIS.API.Providers.StoryProtocolOASIS` | 5 | 5 | yes |
| NextGenSoftware.OASIS.API.Providers.TheGraphOASIS | `Providers/Social/NextGenSoftware.OASIS.API.Providers.TheGraphOASIS` | 11 | 5 | yes |
| NextGenSoftware.OASIS.API.Providers.WorldIDOASIS | `Providers/Social/NextGenSoftware.OASIS.API.Providers.WorldIDOASIS` | 5 | 5 | yes |
| Neo4j.Driver.OASIS | `Providers/Storage/Neo4j.Driver.OASIS` | 6 | - | - |
| NextGenSoftware.OASIS.API.Providers.AlgoliaOASIS | `Providers/Storage/NextGenSoftware.OASIS.API.Providers.AlgoliaOASIS` | 5 | 4 | yes |
| NextGenSoftware.OASIS.API.Providers.ArangoDBOASIS | `Providers/Storage/NextGenSoftware.OASIS.API.Providers.ArangoDBOASIS` | 21 | 10 | yes |
| NextGenSoftware.OASIS.API.Providers.ArcadeDBOASIS | `Providers/Storage/NextGenSoftware.OASIS.API.Providers.ArcadeDBOASIS` | 5 | 7 | yes |
| NextGenSoftware.OASIS.API.Providers.ArweaveOASIS | `Providers/Storage/NextGenSoftware.OASIS.API.Providers.ArweaveOASIS` | 32 | 8 | yes |
| NextGenSoftware.OASIS.API.Providers.BigQueryOASIS | `Providers/Storage/NextGenSoftware.OASIS.API.Providers.BigQueryOASIS` | 97 | 6 | yes |
| NextGenSoftware.OASIS.API.Providers.CassandraOASIS | `Providers/Storage/NextGenSoftware.OASIS.API.Providers.CassandraOASIS` | 14 | 9 | yes |
| NextGenSoftware.OASIS.API.Providers.ChromaOASIS | `Providers/Storage/NextGenSoftware.OASIS.API.Providers.ChromaOASIS` | 21 | 8 | yes |
| NextGenSoftware.OASIS.API.Providers.ClickHouseOASIS | `Providers/Storage/NextGenSoftware.OASIS.API.Providers.ClickHouseOASIS` | 29 | 9 | yes |
| NextGenSoftware.OASIS.API.Providers.CloudinaryOASIS | `Providers/Storage/NextGenSoftware.OASIS.API.Providers.CloudinaryOASIS` | 5 | 4 | yes |
| NextGenSoftware.OASIS.API.Providers.CockroachDBOASIS | `Providers/Storage/NextGenSoftware.OASIS.API.Providers.CockroachDBOASIS` | 8 | 8 | yes |
| NextGenSoftware.OASIS.API.Providers.CouchbaseOASIS | `Providers/Storage/NextGenSoftware.OASIS.API.Providers.CouchbaseOASIS` | 18 | 10 | yes |
| NextGenSoftware.OASIS.API.Providers.CouchDBOASIS | `Providers/Storage/NextGenSoftware.OASIS.API.Providers.CouchDBOASIS` | 28 | 10 | yes |
| NextGenSoftware.OASIS.API.Providers.DatabricksOASIS | `Providers/Storage/NextGenSoftware.OASIS.API.Providers.DatabricksOASIS` | 6 | 4 | yes |
| NextGenSoftware.OASIS.API.Providers.DenoDeployOASIS | `Providers/Storage/NextGenSoftware.OASIS.API.Providers.DenoDeployOASIS` | 2 | 2 | yes |
| NextGenSoftware.OASIS.API.Providers.DragonflyOASIS | `Providers/Storage/NextGenSoftware.OASIS.API.Providers.DragonflyOASIS` | 9 | 7 | yes |
| NextGenSoftware.OASIS.API.Providers.DruidOASIS | `Providers/Storage/NextGenSoftware.OASIS.API.Providers.DruidOASIS` | 5 | 6 | yes |
| NextGenSoftware.OASIS.API.Providers.DuckDBOASIS | `Providers/Storage/NextGenSoftware.OASIS.API.Providers.DuckDBOASIS` | 18 | 13 | yes |
| NextGenSoftware.OASIS.API.Providers.EdgeSQLiteOASIS | `Providers/Storage/NextGenSoftware.OASIS.API.Providers.EdgeSQLiteOASIS` | 28 | - | - |
| NextGenSoftware.OASIS.API.Providers.ElasticsearchOASIS | `Providers/Storage/NextGenSoftware.OASIS.API.Providers.ElasticsearchOASIS` | 20 | 9 | yes |
| NextGenSoftware.OASIS.API.Providers.FastlyOASIS | `Providers/Storage/NextGenSoftware.OASIS.API.Providers.FastlyOASIS` | 2 | 1 | yes |
| NextGenSoftware.OASIS.API.Providers.FlyIOOASIS | `Providers/Storage/NextGenSoftware.OASIS.API.Providers.FlyIOOASIS` | 3 | 2 | yes |
| NextGenSoftware.OASIS.API.Providers.GarnetOASIS | `Providers/Storage/NextGenSoftware.OASIS.API.Providers.GarnetOASIS` | 9 | 7 | yes |
| NextGenSoftware.OASIS.API.Providers.InfluxDBOASIS | `Providers/Storage/NextGenSoftware.OASIS.API.Providers.InfluxDBOASIS` | 21 | 9 | yes |
| NextGenSoftware.OASIS.API.Providers.KeyDBOASIS | `Providers/Storage/NextGenSoftware.OASIS.API.Providers.KeyDBOASIS` | 9 | 6 | yes |
| NextGenSoftware.OASIS.API.Providers.LanceDBOASIS | `Providers/Storage/NextGenSoftware.OASIS.API.Providers.LanceDBOASIS` | 20 | 3 | yes |
| NextGenSoftware.OASIS.API.Providers.LitestreamOASIS | `Providers/Storage/NextGenSoftware.OASIS.API.Providers.LitestreamOASIS` | 11 | 11 | yes |
| NextGenSoftware.OASIS.API.Providers.LocalFileOASIS | `Providers/Storage/NextGenSoftware.OASIS.API.Providers.LocalFileOASIS` | 1 | 21 | yes |
| NextGenSoftware.OASIS.API.Providers.MarqoOASIS | `Providers/Storage/NextGenSoftware.OASIS.API.Providers.MarqoOASIS` | 5 | 6 | yes |
| NextGenSoftware.OASIS.API.Providers.MeilisearchOASIS | `Providers/Storage/NextGenSoftware.OASIS.API.Providers.MeilisearchOASIS` | 18 | 8 | yes |
| NextGenSoftware.OASIS.API.Providers.MemcachedOASIS | `Providers/Storage/NextGenSoftware.OASIS.API.Providers.MemcachedOASIS` | 11 | 8 | yes |
| NextGenSoftware.OASIS.API.Providers.MilvusOASIS | `Providers/Storage/NextGenSoftware.OASIS.API.Providers.MilvusOASIS` | 17 | 6 | yes |
| NextGenSoftware.OASIS.API.Providers.MinIOOASIS | `Providers/Storage/NextGenSoftware.OASIS.API.Providers.MinIOOASIS` | 18 | 5 | yes |
| NextGenSoftware.OASIS.API.Providers.MongoDBOASIS | `Providers/Storage/NextGenSoftware.OASIS.API.Providers.MongoOASIS` | 257 | 11 | yes |
| NextGenSoftware.OASIS.API.Providers.MotherDuckOASIS | `Providers/Storage/NextGenSoftware.OASIS.API.Providers.MotherDuckOASIS` | 8 | 4 | yes |
| NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.Aura | `Providers/Storage/NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.Aura` | 5 | 6 | yes |
| NextGenSoftware.OASIS.API.Providers.Neo4jOASIS | `Providers/Storage/NextGenSoftware.OASIS.API.Providers.Neo4jOASIS` | 216 | 638 | yes |
| NextGenSoftware.OASIS.API.Providers.Neo4jOASIS2 | `Providers/Storage/NextGenSoftware.OASIS.API.Providers.Neo4jOASIS2` | 1 | 3 | yes |
| NextGenSoftware.OASIS.API.Providers.NetlifyBlobsOASIS | `Providers/Storage/NextGenSoftware.OASIS.API.Providers.NetlifyBlobsOASIS` | 2 | 2 | - |
| NextGenSoftware.OASIS.API.Providers.NileOASIS | `Providers/Storage/NextGenSoftware.OASIS.API.Providers.NileOASIS` | 3 | 4 | yes |
| NextGenSoftware.OASIS.API.Providers.OpenSearchOASIS | `Providers/Storage/NextGenSoftware.OASIS.API.Providers.OpenSearchOASIS` | 21 | 10 | yes |
| NextGenSoftware.OASIS.API.Providers.OracleDBOASIS | `Providers/Storage/NextGenSoftware.OASIS.API.Providers.OracleDBOASIS` | 73 | 112 | yes |
| NextGenSoftware.OASIS.API.Providers.PgVectorOASIS | `Providers/Storage/NextGenSoftware.OASIS.API.Providers.PgVectorOASIS` | 5 | 7 | yes |
| NextGenSoftware.OASIS.API.Providers.PineconeOASIS | `Providers/Storage/NextGenSoftware.OASIS.API.Providers.PineconeOASIS` | 21 | 6 | yes |
| NextGenSoftware.OASIS.API.Providers.PinotOASIS | `Providers/Storage/NextGenSoftware.OASIS.API.Providers.PinotOASIS` | 5 | 6 | yes |
| NextGenSoftware.OASIS.API.Providers.PlanetScaleOASIS | `Providers/Storage/NextGenSoftware.OASIS.API.Providers.PlanetScaleOASIS` | 5 | 9 | yes |
| NextGenSoftware.OASIS.API.Providers.PostgreSQLOASIS | `Providers/Storage/NextGenSoftware.OASIS.API.Providers.PostgreSQLOASIS` | 29 | 30 | yes |
| NextGenSoftware.OASIS.API.Providers.PouchDBOASIS | `Providers/Storage/NextGenSoftware.OASIS.API.Providers.PouchDBOASIS` | 5 | 7 | yes |
| NextGenSoftware.OASIS.API.Providers.QdrantOASIS | `Providers/Storage/NextGenSoftware.OASIS.API.Providers.QdrantOASIS` | 23 | 8 | yes |
| NextGenSoftware.OASIS.API.Providers.QuestDBOASIS | `Providers/Storage/NextGenSoftware.OASIS.API.Providers.QuestDBOASIS` | 18 | 10 | yes |
| NextGenSoftware.OASIS.API.Providers.RavenDBOASIS | `Providers/Storage/NextGenSoftware.OASIS.API.Providers.RavenDBOASIS` | 16 | 10 | yes |
| NextGenSoftware.OASIS.API.Providers.RedisOASIS | `Providers/Storage/NextGenSoftware.OASIS.API.Providers.RedisOASIS` | 23 | 17 | yes |
| NextGenSoftware.OASIS.API.Providers.RedshiftOASIS | `Providers/Storage/NextGenSoftware.OASIS.API.Providers.RedshiftOASIS` | 1 | 4 | yes |
| NextGenSoftware.OASIS.API.Providers.ScyllaDBOASIS | `Providers/Storage/NextGenSoftware.OASIS.API.Providers.ScyllaDBOASIS` | 14 | 8 | yes |
| NextGenSoftware.OASIS.API.Providers.SnowflakeOASIS | `Providers/Storage/NextGenSoftware.OASIS.API.Providers.SnowflakeOASIS` | 6 | 4 | yes |
| NextGenSoftware.OASIS.API.Providers.SolrOASIS | `Providers/Storage/NextGenSoftware.OASIS.API.Providers.SolrOASIS` | 19 | 9 | yes |
| NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS | `Providers/Storage/NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS` | 114 | 651 | yes |
| NextGenSoftware.OASIS.API.Providers.SQLServerDBOASIS | `Providers/Storage/NextGenSoftware.OASIS.API.Providers.SQLServerDBOASIS` | 19 | 39 | yes |
| NextGenSoftware.OASIS.API.Providers.SurrealDBOASIS | `Providers/Storage/NextGenSoftware.OASIS.API.Providers.SurrealDBOASIS` | 17 | 13 | yes |
| NextGenSoftware.OASIS.API.Providers.TigrisOASIS | `Providers/Storage/NextGenSoftware.OASIS.API.Providers.TigrisOASIS` | 2 | - | yes |
| NextGenSoftware.OASIS.API.Providers.TimescaleDBOASIS | `Providers/Storage/NextGenSoftware.OASIS.API.Providers.TimescaleDBOASIS` | 8 | 8 | yes |
| NextGenSoftware.OASIS.API.Providers.TypesenseOASIS | `Providers/Storage/NextGenSoftware.OASIS.API.Providers.TypesenseOASIS` | 19 | 7 | yes |
| NextGenSoftware.OASIS.API.Providers.ValKeyOASIS | `Providers/Storage/NextGenSoftware.OASIS.API.Providers.ValKeyOASIS` | 9 | 6 | yes |
| NextGenSoftware.OASIS.API.Providers.VercelKVOASIS | `Providers/Storage/NextGenSoftware.OASIS.API.Providers.VercelKVOASIS` | 2 | - | yes |
| NextGenSoftware.OASIS.API.Providers.WeaviateOASIS | `Providers/Storage/NextGenSoftware.OASIS.API.Providers.WeaviateOASIS` | 26 | 10 | yes |
| NextGenSoftware.OASIS.API.Providers.XataOASIS | `Providers/Storage/NextGenSoftware.OASIS.API.Providers.XataOASIS` | 1 | 5 | yes |
| NextGenSoftware.OASIS.API.Providers.ZillizOASIS | `Providers/Storage/NextGenSoftware.OASIS.API.Providers.ZillizOASIS` | 1 | 5 | yes |
| EdgeReleaseInspector | `Scripts/EdgeReleaseInspector` | 5 | - | - |
| SubscriptionLedger.Migration | `Scripts/SubscriptionLedger.Migration` | - | - | - |
| SubscriptionLedger.OutboxAdmin | `Scripts/SubscriptionLedger.OutboxAdmin` | 9 | - | - |
| NextGenSoftware.OASIS.STAR.CLI.Lib | `STAR ODK/NextGenSoftware.OASIS.STAR.CLI.Lib` | 16 | - | yes |
| NextGenSoftware.OASIS.STAR.CLI | `STAR ODK/NextGenSoftware.OASIS.STAR.CLI` | 2 | - | - |
| NextGenSoftware.OASIS.STAR.DNA | `STAR ODK/NextGenSoftware.OASIS.STAR.STARDNA` | - | - | - |
| NextGenSoftware.OASIS.STAR.WebAPI | `STAR ODK/NextGenSoftware.OASIS.STAR.WebAPI` | 105 | 17 | - |
| NextGenSoftware.OASIS.STAR.WebUI | `STAR ODK/NextGenSoftware.OASIS.STAR.WebUI` | - | 0 | - |
| NextGenSoftware.OASIS.STAR | `STAR ODK/NextGenSoftware.OASIS.STAR` | 10 | - | yes |
| NextGenSoftware.OASIS.STAR.DNATemplates.OAPP.Console.DLL | `STAR ODK/STAR OAPP DNA Templates/NextGenSoftware.OASIS.STAR.DNATemplates.OAPP.Console.DLL` | - | - | - |
| NextGenSoftware.OASIS.STAR.DNATemplates.OApp.Console.NuGet | `STAR ODK/STAR OAPP DNA Templates/NextGenSoftware.OASIS.STAR.DNATemplates.OAPP.Console.NuGet` | - | - | - |
| MongoReplicaSetCoordinator | `Tools/MongoReplicaSetCoordinator` | 2 | - | - |
| NextGenSoftware.OASIS.HyperDrive.Migration | `Tools/NextGenSoftware.OASIS.HyperDrive.Migration` | 5 | - | - |
| OasisDnaTrim | `Tools/OasisDnaTrim` | 4 | - | - |
| NextGenSoftware.OASIS.Edge.Unity | `UnityPackages/NextGenSoftware.OASIS.Edge.Unity.NuGet` | - | - | - |
| NextGenSoftware.OASIS.Web10.Core | `WEB10/NextGenSoftware.OASIS.Web10.Core` | 3 | - | - |
| NextGenSoftware.OASIS.Web10.WebAPI | `WEB10/NextGenSoftware.OASIS.Web10.WebAPI` | 3 | - | - |
| NextGenSoftware.OASIS.MCP.Server | `WEB6/NextGenSoftware.OASIS.MCP.Server` | - | - | - |
| NextGenSoftware.OASIS.MCP.Tools | `WEB6/NextGenSoftware.OASIS.MCP.Tools` | 20 | - | - |
| NextGenSoftware.OASIS.Web6.Core | `WEB6/NextGenSoftware.OASIS.Web6.Core` | 151 | - | - |
| NextGenSoftware.OASIS.Web6.WebAPI | `WEB6/NextGenSoftware.OASIS.Web6.WebAPI` | - | 37 | - |
| NextGenSoftware.OASIS.Web7.Core | `WEB7/NextGenSoftware.OASIS.Web7.Core` | 8 | - | - |
| NextGenSoftware.OASIS.Web7.WebAPI | `WEB7/NextGenSoftware.OASIS.Web7.WebAPI` | 3 | - | - |
| NextGenSoftware.OASIS.Web8.Core | `WEB8/NextGenSoftware.OASIS.Web8.Core` | 7 | - | - |
| NextGenSoftware.OASIS.Web8.WebAPI | `WEB8/NextGenSoftware.OASIS.Web8.WebAPI` | 3 | - | - |
| NextGenSoftware.OASIS.Web9.Core | `WEB9/NextGenSoftware.OASIS.Web9.Core` | 5 | - | - |
| NextGenSoftware.OASIS.Web9.WebAPI | `WEB9/NextGenSoftware.OASIS.Web9.WebAPI` | 3 | - | - |
