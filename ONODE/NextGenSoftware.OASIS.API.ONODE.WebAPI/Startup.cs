using NextGenSoftware.OASIS.API.RestTransport.Web4;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Cors.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using System.Threading.RateLimiting;
using Microsoft.OpenApi.Models;
using NextGenSoftware.Logging;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Helpers;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Middleware;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.JsonConverters;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.GrpcServices;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.GraphQL;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI
{
    public class Startup
    {
        // Browser clients must be able to retain the same operation identity that
        // direct HTTP callers receive, including when the query outcome is uncertain.
        internal static void ConfigureCorsPolicy(CorsPolicyBuilder policy)
            => policy.AllowAnyOrigin().AllowAnyMethod().AllowAnyHeader()
                .WithExposedHeaders("X-OASIS-Operation-Id", "X-OASIS-CQL-Path", "X-OASIS-CQL-Text", "X-OASIS-CQL-Scalar-Alias", "X-OASIS-CQL-Parse-Ms");

        // Runs before every action, so no route can change node-wide routing without the check.
        internal static void ConfigureMvcFilters(Microsoft.AspNetCore.Mvc.MvcOptions options)
            => options.Filters.Add(new Filters.NodeRoutingAuthorizationFilter());

        /// <summary>The JSON the REST API writes. Tests use this too, so they check exactly what clients receive.</summary>
        internal static void ConfigureApiJson(System.Text.Json.JsonSerializerOptions options)
        {
            options.IgnoreNullValues = true;
            options.ReferenceHandler = System.Text.Json.Serialization.ReferenceHandler.IgnoreCycles;
            options.Converters.Add(new ISTARNETDNAJsonConverter());
            options.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter(allowIntegerValues: true));
            Helpers.HolonJsonContracts.Configure(options);
            Helpers.WalletJsonContracts.Configure(options);
            NextGenSoftware.OASIS.API.Core.Objects.Search.SearchJsonContracts.Configure(options);
            Helpers.AvatarSecretJsonContracts.Configure(options);
        }

        internal const string SessionCookieOrigin = "https://web4.oasisomniverse.one";

        internal static CorsPolicyBuilder ConfigureSessionCookieCorsPolicy(CorsPolicyBuilder policy)
            => policy.WithOrigins(SessionCookieOrigin).AllowCredentials().AllowAnyMethod().AllowAnyHeader()
                .WithExposedHeaders("X-OASIS-Operation-Id", "X-OASIS-CQL-Path", "X-OASIS-CQL-Text", "X-OASIS-CQL-Scalar-Alias", "X-OASIS-CQL-Parse-Ms");

        internal const string DevelopmentSessionCookieOrigin = "https://sandbox.web4.oasisomniverse.one";

        /// <summary>The CORS services: the browser policies of <see cref="ConfigureBrowserCors"/> and the named policy of the OASIS
        /// sign-in hub endpoints (<see cref="Services.Oidc.OidcHubOrigins.CorsPolicyName"/>), built from OASIS.Security.Oidc.HubOrigins.</summary>
        internal static void AddBrowserCors(IServiceCollection services, System.Collections.Generic.IEnumerable<string> oidcHubOrigins)
            => services.AddCors(options => Services.Oidc.OidcHubOrigins.AddPolicy(options, oidcHubOrigins));

        internal static void ConfigureBrowserCors(IApplicationBuilder app,
            NextGenSoftware.OASIS.API.DNA.SandboxSettings sandbox, Func<string, string> environment = null)
        {
            var allowDevelopmentPreview = sandbox?.EnableDevelopmentWeb4Preview == true
                && NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.ProgrammaticVerificationPolicy
                    .IsDevelopmentEnvironment(environment);
            var cookieOrigins = allowDevelopmentPreview
                ? new[] { SessionCookieOrigin, DevelopmentSessionCookieOrigin }
                : new[] { SessionCookieOrigin };

            bool CookieOrigin(HttpContext context)
                => Array.IndexOf(cookieOrigins, context.Request.Headers.Origin.ToString()) >= 0;
            app.Use(async (context, next) =>
            {
                context.Response.Headers.AppendCommaSeparatedValues("Vary", "Origin");
                await next();
            });
            // An endpoint that names its own CORS policy ([EnableCors("name")], [DisableCors]) gets exactly that policy, chosen by the
            // routed endpoint, never by the path text: /oauth/authorize answers with an authorisation code, so only the OASIS sign-in
            // hub may read it from a browser (Services.Oidc.OidcHubOrigins.CorsPolicyName), whatever the case or trailing slash of the
            // path. Routing runs first, so a preflight resolves to the same endpoint as the request it announces. Every other endpoint,
            // including one with an unnamed [EnableCors()], keeps the global policies below.
            static bool EndpointCors(HttpContext context)
                => context.GetEndpoint()?.Metadata.GetMetadata<Microsoft.AspNetCore.Cors.Infrastructure.ICorsMetadata>() switch
                {
                    Microsoft.AspNetCore.Cors.Infrastructure.IDisableCorsAttribute => true,
                    Microsoft.AspNetCore.Cors.Infrastructure.ICorsPolicyMetadata => true,
                    Microsoft.AspNetCore.Cors.Infrastructure.IEnableCorsAttribute named => named.PolicyName != null,
                    _ => false,
                };
            app.UseWhen(EndpointCors, branch => branch.UseCors());
            app.UseWhen(context => !EndpointCors(context) && CookieOrigin(context), branch => branch.UseCors(policy => ConfigureSessionCookieCorsPolicy(policy).WithOrigins(cookieOrigins)));
            app.UseWhen(context => !EndpointCors(context) && !CookieOrigin(context), branch => branch.UseCors(ConfigureCorsPolicy));
        }

        private string VERSION
        {
            get
            {
                return $"WEB 4 OASIS API v{OASISBootLoader.OASISBootLoader.OASISAPIVersion}";
            }
        }

        // Helper method to get a unique display name for types, including generic types
        private static string GetTypeDisplayName(Type type)
        {
            if (!type.IsGenericType)
                return type.Name;
            
            var genericTypeName = type.Name.Split('`')[0];
            var genericArgs = string.Join("", type.GetGenericArguments().Select(arg => GetTypeDisplayName(arg)));
            return $"{genericTypeName}Of{genericArgs}";
        }
        
        public Startup(IConfiguration configuration)
        {
            Configuration = configuration;
        }

        public IConfiguration Configuration { get; }

        // This method gets called by the runtime. Use this method to add services to the container.
        public void ConfigureServices(IServiceCollection services)
        {
            // Validate required authorization before storage initialization hosts start.
            Services.Cql.CqlReadPolicyEnrollment.AddConfiguredCqlReadAccessPolicy(services, Configuration);
            services.Configure<HostOptions>(options =>
                options.BackgroundServiceExceptionBehavior = BackgroundServiceExceptionBehavior.Ignore);

            // Configuration-backed services are registered before the request pipeline is built, so the
            // middleware cannot be responsible for loading DNA needed by dependency injection.
            var dnaLoadResult = NextGenSoftware.OASIS.API.DNA.OASISDNAManager.LoadDNA();
            if(Configuration["PREPARED_STORAGE_ADMISSION_JSON"]!=null){
                if(dnaLoadResult.IsError||dnaLoadResult.Result==null)throw new InvalidOperationException(dnaLoadResult.Message);
                if(dnaLoadResult.Result.OASIS?.ONET?.EnableHyperDriveSyncHost==true)
                    throw new InvalidOperationException("Admitted storage cannot start unreserved ONET sync provider activation; disable the sync host until it has its own authorized fee owner.");
                var passiveBoot=OASISBootLoader.OASISBootLoader.BootOASISForAdmittedStorageAsync(dnaLoadResult.Result).GetAwaiter().GetResult();
                if(passiveBoot.IsError||!passiveBoot.Result)throw new InvalidOperationException(passiveBoot.Message);
            }
            if (dnaLoadResult == null || dnaLoadResult.IsError || dnaLoadResult.Result == null)
                throw new InvalidOperationException(
                    $"OASIS DNA must load before service registration. {dnaLoadResult?.Message ?? "No load result was returned."}");

            // If you wish to change the logging framework from the default (NLog) then set it below (or just change in OASIS_DNA - prefered way)
            //LoggingManager.CurrentLoggingFramework = LoggingFramework.NLog;

            //services.Configure<OASISSettings>(Configuration.GetSection("OASIS")); // Replaced by OASISConfigManager in OASISMiddleware so shares same codebase to STAR ODK.
            // services.AddMvc();

            // services.AddDbContext<DataContext>();
            services.AddHttpClient("ONODESupervisor", client =>
            {
                client.BaseAddress = new Uri("http://127.0.0.1:8765/");
                client.Timeout = TimeSpan.FromSeconds(5);
            });
            AddBrowserCors(services, dnaLoadResult.Result.OASIS?.Security?.Oidc?.HubOrigins);
            // Add exception filter with configuration
            services.AddControllers(x =>
            {
                x.Filters.Add(new Filters.ServiceExceptionInterceptor(Configuration));
                // Flags responses that carry fabricated data, so callers are not
                // left unable to tell test data from live data.
                x.Filters.Add(new Filters.TestDataResponseFilter());
                ConfigureMvcFilters(x);
            })
                .AddJsonOptions(x => ConfigureApiJson(x.JsonSerializerOptions));
            services.AddAutoMapper(_ => { }, AppDomain.CurrentDomain.GetAssemblies());
            services.AddSwaggerGen(c =>
            {
                // Resolve conflicting actions (e.g. two controllers sharing the same route prefix)
                c.ResolveConflictingActions(apiDescriptions => apiDescriptions.First());

                // Configure custom schema ID resolver to handle duplicate class names and generic types
                c.CustomSchemaIds(type =>
                {
                    // If the type is from the WebAPI Models namespace, use a different schema ID
                    if (type.Namespace != null && type.Namespace.Contains("NextGenSoftware.OASIS.API.ONODE.WebAPI.Models"))
                    {
                        return $"{type.Name}WebAPI";
                    }

                    // Handle generic types to include the full generic parameter information
                    if (type.IsGenericType)
                    {
                        var genericTypeName = type.Name.Split('`')[0]; // Get the base name (e.g., "EnumValue")
                        var genericArgs = string.Join("", type.GetGenericArguments().Select(arg => GetTypeDisplayName(arg)));
                        return $"{genericTypeName}Of{genericArgs}";
                    }

                    // Use fully-qualified name to prevent collisions between same-named types across providers
                    return type.FullName?.Replace("+", ".") ?? type.Name;
                });
                
                c.SwaggerDoc("v1", new OpenApiInfo
                {
                    Contact = new OpenApiContact()
                    {
                        Email = "ourworld@nextgensoftware.co.uk",
                        Name = "OASIS API"
                    },
                    Description = @"The OASIS API that powers Our World and the satellite apps/games/websites (OAPP's/Moons) that plug into it. Check out <a target='_blank' href='https://drive.google.com/file/d/1nnhGpXcprr6kota1Y85HDDKsBfJHN6sn/view?usp=sharing'>The POWER Of The OASIS API</a> for more info.

To use the OASIS API follow these steps: 

 <ol><li>First you need to create your avatar using the avatar/register method.</li><li>You will then receive an email to confirm your address with a token. You then need to call the avatar/verify-email method with this token to verify and activate your new avatar.</li><li>Now you can call the avatar/authenticate method to login and authenticate. This will return your avatar object, which will contain a JWT (JSON Web Token) Security Token.</li><li>You can then set this in your HEADER for all future API calls. See descriptions below for each method for more details on how to use the OASIS API...</li></ol>

You will note that every request below has a corresponding overload that also takes a providerType. This allows you to overwrite the default provider configured for the ONODE you are making the request from. The ONODE can be configured to have a list of default providers, which it will fail over to the next one if that provider goes down/is too slow, etc. It will automatically switch to the fastest provider available (and load balance between them) but if the overload is used it will override this default behaviour. Set the setGlobal flag to false if you wish to override only for that given request or to true if you wish to persist this override for all subsequent calls. The current list of providers supported are as follows:

<ul>
<li><b>MongoDBOASIS</b> - MongoDB Provider (Document/Object Database).</li>
<li><b>SQLLiteDBOASIS</b> - SQLLite Provider (Relational Database).</li>
<li><b>Neo4jOASIS</b> - Neo4j Provider (Graph Database).</li>
<li><b>LocalFileOASIS</b> - Local File Storage Provider.</li>
<li><b>AzureCosmosDBOASIS</b> - Azure COSMOS DB Provider (MS Cloud).</li>
<li><b>GoogleCloudOASIS</b> - Google Cloud Provider.</li>
<li><b>AWSOASIS</b> - Amazon Web Services Provider.</li>
<li><b>IPFSOASIS</b> - IPFS Provider.</li>
<li><b>PinataOASIS</b> - Pinata IPFS Provider.</li>
<li><b>ArweaveOASIS</b> - Arweave Permanent Decentralised Storage Provider.</li>
<li><b>HoloOASIS</b> - Holochain Provider.</li>
<li><b>UrbitOASIS</b> - Urbit Provider.</li>
<li><b>ThreeFoldOASIS</b> - ThreeFold Provider.</li>
<li><b>SOLIDOASIS</b> - SOLID (Social Linked Data) Provider.</li>
<li><b>ActivityPubOASIS</b> - ActivityPub Provider.</li>
<li><b>EthereumOASIS</b> - Ethereum Provider.</li>
<li><b>ArbitrumOASIS</b> - Arbitrum (Ethereum L2) Provider.</li>
<li><b>OptimismOASIS</b> - Optimism (Ethereum L2) Provider.</li>
<li><b>PolygonOASIS</b> - Polygon Provider.</li>
<li><b>BaseOASIS</b> - Base (Coinbase L2) Provider.</li>
<li><b>AvalancheOASIS</b> - Avalanche Provider.</li>
<li><b>BNBChainOASIS</b> - BNB Smart Chain Provider.</li>
<li><b>FantomOASIS</b> - Fantom Provider.</li>
<li><b>SolanaOASIS</b> - Solana Provider.</li>
<li><b>CardanoOASIS</b> - Cardano Provider.</li>
<li><b>PolkadotOASIS</b> - Polkadot Provider.</li>
<li><b>BitcoinOASIS</b> - Bitcoin Provider.</li>
<li><b>NEAROASIS</b> - NEAR Protocol Provider.</li>
<li><b>SuiOASIS</b> - Sui Provider.</li>
<li><b>AptosOASIS</b> - Aptos Provider.</li>
<li><b>CosmosBlockChainOASIS</b> - Cosmos SDK/IBC Provider.</li>
<li><b>EOSIOOASIS</b> - EOSIO Provider.</li>
<li><b>TelosOASIS</b> - Telos Provider.</li>
<li><b>SEEDSOASIS</b> - SEEDS Provider.</li>
<li><b>TONOASIS</b> - TON Provider.</li>
<li><b>ZcashOASIS</b> - Zcash Provider.</li>
<li><b>MidenOASIS</b> - Miden Provider.</li>
<li><b>AztecOASIS</b> - Aztec Provider.</li>
<li><b>MonadOASIS</b> - Monad Provider.</li>
<li><b>RadixOASIS</b> - Radix Provider.</li>
<li><b>StarknetOASIS</b> - Starknet Provider.</li>
<li><b>RootstockOASIS</b> - Rootstock (RSK) Bitcoin L2 Provider.</li>
<li><b>HashgraphOASIS</b> - Hedera Hashgraph Provider.</li>
<li><b>ElrondOASIS</b> - MultiversX (formerly Elrond) Provider.</li>
<li><b>TRONOASIS</b> - TRON Provider.</li>
<li><b>XRPLOASIS</b> - XRP Ledger Provider.</li>
<li><b>BlockStackOASIS</b> - Stacks (formerly BlockStack) Provider.</li>
<li><b>ChainLinkOASIS</b> - Chainlink Provider.</li>
<li><b>LoomOASIS</b> - Loom Video Messaging Provider (workspace users → Avatars, videos → Holons; two-step upload flow).</li>
<li><b>StellarOASIS</b> - Stellar Provider.</li>
<li><b>ZkSyncOASIS</b> - zkSync Provider.</li>
<li><b>ScrollOASIS</b> - Scroll Provider.</li>
<li><b>LineaOASIS</b> - Linea (Consensys L2) Provider.</li>
<li><b>AbstractOASIS</b> - Abstract (Consumer L2) Provider.</li>
<li><b>BerachainOASIS</b> - Berachain EVM L1 Provider (chain ID 80094; Proof-of-Liquidity consensus; transactions → Holons, addresses → Avatars).</li>
<li><b>AxelarOASIS</b> - Axelar Cross-Chain Interoperability Provider (Cosmos-based; cross-chain messaging and token transfers; GMP calls → Holons).</li>
<li><b>WormholeOASIS</b> - Wormhole Cross-Chain Bridge Provider (VAA messages → Holons; multi-chain asset transfers and messaging).</li>
<li><b>FhenixOASIS</b> - Fhenix FHE L2 Provider (Fully Homomorphic Encryption L2; encrypted smart contract state; transactions → Holons, addresses → Avatars).</li>
<li><b>Web3CoreOASIS</b> - Web3Core EVM Universal Adapter Provider (supports any EVM-compatible chain; transactions → Holons, addresses → Avatars).</li>
<li><b>TelegramOASIS</b> - Telegram Provider.</li>
<li><b>MoralisOASIS</b> - Moralis Web3 API Provider.</li>
<li><b>SQLServerDBOASIS</b> - SQL Server Provider (ADO.NET, MERGE upserts, JSON_VALUE search).</li>
<li><b>OracleDBOASIS</b> - Oracle DB Provider (Oracle.ManagedDataAccess.Core, CLOB JSON, Oracle MERGE).</li>
<li><b>AzureStorageOASIS</b> - Azure Blob Storage Provider (Azure.Storage.Blobs SDK; holons and avatars stored as JSON blobs).</li>
<li><b>FastlyOASIS</b> - Fastly Edge CDN / KV Provider (edge KV store; holons cached and retrieved at the network edge).</li>
<li><b>DenoDeployOASIS</b> - Deno Deploy Edge Functions Provider (Deno KV; holons stored as key-value pairs at the edge).</li>
<li><b>PLANOASIS</b> - PLAN (Personal Local Area Network) Provider.</li>
<li><b>OrionProtocolOASIS</b> - Orion Protocol DEX Aggregator Provider (read-only: order-book and swap quotes via Orion REST API).</li>
<li><b>OnionOASIS</b> - Tor / Onion Protocol Provider (routes all OASIS storage calls through a SOCKS5 Tor proxy to an onion-hosted OASIS backend).</li>
<li><b>GOMapOASIS</b> - GO Map Unity AR Provider (spatial / AR mapping integration for Unity apps).</li>
<li><b>MapboxOASIS</b> - Mapbox Geospatial Provider (geospatial tiles, geocoding, directions via Mapbox REST API).</li>
<li><b>GoogleMapsOASIS</b> - Google Maps Provider (Places API, Geocoding, Directions; locations → Holons, users → Avatars).</li>
<li><b>HEREMapsOASIS</b> - HERE Maps Provider (HERE REST APIs; geocoding, routing, places → Holons).</li>
<li><b>MapLibreOASIS</b> - MapLibre Open-Source Maps Provider (vector tile rendering; tile sources → Holons).</li>
<li><b>NianticLightshipOASIS</b> - Niantic Lightship AR Provider (VPS anchors and AR content → Holons; real-world AR platform).</li>
<li><b>WRLD3DOASIS</b> - WRLD 3D Metaverse Provider (3D world / metaverse geospatial layer integration).</li>
<li><b>CargoOASIS</b> - Cargo NFT Marketplace Provider (NFT marketplace and minting via Cargo API).</li>
<li><b>HoloWebOASIS</b> - HoloWeb Provider.</li>
<li><b>ScuttlebuttOASIS</b> - Scuttlebutt (SSB) Provider.</li>
<li><b>FarcasterOASIS</b> - Farcaster Decentralised Social Provider.</li>
<li><b>NostrOASIS</b> - Nostr Decentralised Social Protocol Provider (BIP-340 Schnorr signing, WebSocket relay).</li>
<li><b>LensOASIS</b> - Lens Protocol Decentralised Social Graph Provider (Polygon/Lens Network, GraphQL).</li>
<li><b>LensV2OASIS</b> - Lens Protocol v2 Provider.</li>
<li><b>BlueSkyOASIS</b> - BlueSky / AT Protocol Decentralised Social Provider (XRPC REST, DIDs, AT-URIs; posts → Holons, profiles → Avatars).</li>
<li><b>MatrixOASIS</b> - Matrix Client-Server API v3 Decentralised Messaging Provider (room events → Holons, @user:server → Avatars).</li>
<li><b>FilecoinOASIS</b> - Filecoin EVM (FEVM) storage Provider (Web3Core contract records via the Lotus Ethereum JSON-RPC; Glif.io public node).</li>
<li><b>AlgorandOASIS</b> - Algorand Provider (Algod v2 REST + Indexer; transactions → Holons, accounts → Avatars, ASA support).</li>
<li><b>CeramicOASIS</b> - Ceramic Network / ComposeDB Provider (TileDocument streams → Holons, DID resolution → Avatars; HTTP API, pin/unpin).</li>
<li><b>BasechainOASIS</b> - Basechain (Loom Network) EVM Provider (Ethereum JSON-RPC; transactions → Holons, addresses → Avatars).</li>
<li><b>DiscordOASIS</b> - Discord REST API v10 Provider (guild members → Avatars, channel messages → Holons; bot-token auth).</li>
<li><b>TheGraphOASIS</b> - The Graph Protocol Indexing Provider (GraphQL subgraph; blockchain entities → Holons, indexers → Avatars).</li>
<li><b>WorldIDOASIS</b> - World ID (Worldcoin) Proof-of-Humanity Provider (ZK verification → Avatars; Sybil resistance for OASIS karma).</li>
<li><b>LitProtocolOASIS</b> - Lit Protocol Decentralised Access Control Provider (threshold encryption; karma-gated conditions; wallet addresses → Avatars).</li>
<li><b>StoryProtocolOASIS</b> - Story Protocol Programmable IP Blockchain Provider (IP Assets → Holons, creators → Avatars).</li>
<li><b>CivicOASIS</b> - Civic Decentralised Identity Provider (Civic Pass verification → Avatars; on-chain identity attestations).</li>
<li><b>ReclaimProtocolOASIS</b> - Reclaim Protocol ZK Identity Proofs Provider (zero-knowledge proofs of web credentials → Avatars).</li>
<li><b>SeiOASIS</b> - Sei Network EVM Provider (chain ID 1329; EVM JSON-RPC; transactions → Holons, addresses → Avatars).</li>
<li><b>CelestiaOASIS</b> - Celestia Modular DA Network Provider (celestia-node JSON-RPC; encrypted append-only blob records).</li>
<li><b>EclipseOASIS</b> - Eclipse SVM L2 Provider (Solana JSON-RPC on mainnetbeta-rpc.eclipse.xyz; transactions → Holons).</li>
<li><b>PushProtocolOASIS</b> - Push Protocol Decentralised Notifications Provider (REST API; notifications → Holons).</li>
<li><b>ENSOASIS</b> - ENS (Ethereum Name Service) Provider (The Graph GraphQL subgraph; ENS names → Avatars).</li>
<li><b>AlchemyOASIS</b> - Alchemy Web3 Infrastructure Provider (ETH JSON-RPC + NFT v3 API; transactions → Holons).</li>
<li><b>InfuraOASIS</b> - Infura Web3 Gateway Provider (ETH JSON-RPC + IPFS pinning; holons stored as IPFS objects).</li>
<li><b>SafeOASIS</b> - Gnosis Safe Multisig Provider (Safe Transaction REST API; multisig txs → Holons, safe addresses → Avatars).</li>
<li><b>TablelandOASIS</b> - Tableland Decentralised SQL Provider (encrypted key-value rows in a wallet-owned table; writes are signed registry transactions, reads via the validator API).</li>
<li><b>WakuOASIS</b> - Waku v2 Decentralised Messaging Provider (REST API; relay messages → Holons).</li>
<li><b>LivepeerOASIS</b> - Livepeer Decentralised Video Provider (Livepeer Studio REST API; assets/streams → Holons).</li>
<li><b>AkashOASIS</b> - Akash Decentralised Cloud Provider (Cosmos LCD REST; deployments → Holons, wallet addresses → Avatars).</li>
<li><b>UrbitOASIS</b> - Urbit Peer-to-Peer Personal Server OS Provider (HTTP airlock, graph-store, contact-store).</li>
<li><b>ChainflipOASIS</b> - Chainflip Native Cross-Chain Swap Provider (non-custodial swaps between BTC, ETH, DOT, USDC → Holons).</li>
<li><b>deBridgeOASIS</b> - deBridge Cross-Chain Liquidity Transfer Provider (cross-chain asset transfers → Holons).</li>
<li><b>StargateOASIS</b> - Stargate LayerZero Liquidity Bridge Provider (composable native asset bridge → Holons).</li>
<li><b>SynapseOASIS</b> - Synapse Cross-Chain Bridge Provider (cross-chain communication and bridge → Holons).</li>
<li><b>VercelKVOASIS</b> - Vercel KV Edge Key-Value Store Provider (serverless key-value storage → Holons).</li>
<li><b>NetlifyBlobsOASIS</b> - Netlify Blobs Edge Object Store Provider (edge-native object storage → Holons).</li>
<li><b>FlyIOOASIS</b> - Fly.io Distributed Application Platform Provider (edge-native distributed apps with global Postgres → Holons).</li>
<li><b>PolygonIDOASIS</b> - Polygon ID ZK Decentralised Identity Provider (ZK credentials and verifications → Avatars).</li>
<li><b>zkPassOASIS</b> - zkPass ZK Data Verification Provider (privacy-preserving data proofs → Avatars).</li>
<li><b>HolonymOASIS</b> - Holonym ZK Proof of Unique Humanity Provider (sybil resistance without revealing personal data → Avatars).</li>
<li><b>LayerZeroV2OASIS</b> - LayerZero V2 Omnichain Messaging Provider (cross-chain dApp interactions across 50+ networks → Holons).</li>
<li><b>HyperlaneOASIS</b> - Hyperlane Permissionless Interoperability Provider (deploy cross-chain apps on any chain → Holons).</li>
<li><b>ConnextOASIS</b> - Connext Modular Cross-Chain Provider (fast trust-minimised token transfers and messaging → Holons).</li>
<li><b>SelfProtocolOASIS</b> - Self Protocol ZK Identity Verification Provider (privacy-preserving credential verification → Avatars).</li>
<li><b>ProofOfHumanityOASIS</b> - Proof of Humanity Sybil-Resistant Registry Provider (on-chain human verification → Avatars).</li>
<li><b>QuickNodeOASIS</b> - QuickNode Blockchain RPC and API Infrastructure Provider (enterprise-grade node access across chains → Holons).</li>
<li><b>TenderlyOASIS</b> - Tenderly Web3 Development and Simulation Provider (transaction simulation and debugging → Holons).</li>
<li><b>MoralisStreamsOASIS</b> - Moralis Streams Real-Time Blockchain Event Provider (webhooks for on-chain events → Holons).</li>
<li><b>SubqueryOASIS</b> - SubQuery Blockchain Data Indexing Provider (GraphQL APIs for any chain → Holons).</li>
<li><b>EigenLayerOASIS</b> - EigenLayer Restaking Protocol Provider (restake ETH to secure AVS networks → Holons).</li>
<li><b>EspressoSystemsOASIS</b> - Espresso Systems Shared Sequencer Provider (decentralised sequencing for L2 rollups → Holons).</li>
<li><b>AnkrOASIS</b> - Ankr Multi-Chain RPC Infrastructure Provider (enterprise-grade node access across 40+ chains → Holons).</li>
<li><b>NansenOASIS</b> - Nansen On-Chain Analytics Provider (wallet intelligence and blockchain analytics → Holons).</li>
<li><b>GoldskyOASIS</b> - Goldsky Real-Time Subgraph Indexing Provider (instant GraphQL APIs for any chain → Holons).</li>
<li><b>TigrisOASIS</b> - Tigris Globally Distributed S3-Compatible Object Storage Provider (edge-native object storage → Holons).</li>
<li><b>NileOASIS</b> - Nile Serverless Postgres Multi-Tenant Provider (isolated per-tenant Postgres → Holons).</li>
<li><b>ENSOffchainOASIS</b> - ENS Off-Chain Resolver Provider (off-chain ENS name resolution without on-chain gas → Avatars).</li>
<li><b>PrivyServerWalletsOASIS</b> - Privy Server Wallets Provider (programmatic embedded wallets via API → Avatars).</li>
<li><b>NATSJetStreamOASIS</b> - NATS JetStream High-Performance Messaging Provider (persistent pub/sub at scale → Holons).</li>
<li><b>TemporalOASIS</b> - Temporal Workflow Orchestration Provider (durable distributed workflow execution → Holons).</li>
<li><b>DaprOASIS</b> - Dapr Distributed Application Runtime Provider (portable microservices building blocks → Holons).</li>
<li><b>IntelOpenVINOOASIS</b> - Intel OpenVINO AI/ML Inference Runtime Provider (optimised AI inference on Intel hardware → Holons).</li>
<li><b>CovalentOASIS</b> - Covalent Multi-Chain Unified Data API Provider (balances, transactions, NFTs across 100+ chains → Holons).</li>
<li><b>DuneAnalyticsOASIS</b> - Dune Analytics On-Chain SQL Query Provider (SQL-queryable blockchain data → Holons).</li>
<li><b>ReservoirOASIS</b> - Reservoir NFT Data and Trading API Provider (unified NFT liquidity and data → Holons).</li>
<li><b>BlockscoutOASIS</b> - Blockscout Open-Source Block Explorer API Provider (transparent on-chain data → Holons).</li>
<li><b>OpenZeppelinDefenderOASIS</b> - OpenZeppelin Defender Smart Contract Security Provider (automated monitoring and response → Holons).</li>
<li><b>GelatoNetworkOASIS</b> - Gelato Network Smart Contract Automation Provider (cron, webhooks, off-chain triggers → Holons).</li>
<li><b>ChainlinkFunctionsOASIS</b> - Chainlink Functions Serverless On-Chain Compute Provider (call any API from smart contracts → Holons).</li>
<li><b>ReadyPlayerMeOASIS</b> - Ready Player Me Cross-Platform Avatar SDK Provider (interoperable 3D avatars → OASIS Avatars).</li>
<li><b>DecentralandOASIS</b> - Decentraland Metaverse World Integration Provider (virtual land, wearables, scenes → Holons).</li>
<li><b>TheSandboxOASIS</b> - The Sandbox Metaverse and Voxel Gaming Provider (LAND, ASSETS, game experiences → Holons).</li>
<li><b>BittensorOASIS</b> - Bittensor Decentralised ML Network Provider (permissionless AI model marketplace → Holons).</li>
<li><b>RitualOASIS</b> - Ritual AI Coprocessor Provider (verifiable AI inference for any blockchain → Holons).</li>

</ul>

The list above reflects the latest integrated providers. Please check the GitHub repo link below for more details and updates.

The Avatar (complete), half the Karma & half the Provider API's are currently implemented. The rest are coming soon... The SCMS (Smart Contract Management System) API's are completed but need to be refactored with some being removed so these also cannot be used currently. These are currently used for our first business use case, B.E.B (Built Environment Blockchain), a construction platform built on top of the OASIS API. More detailed documentation & future releases coming soon... 

<b>Please <a target='_blank' href='https://oasisweb4.one/postman/OASIS_API.postman_collection.json'>download the Postman JSON file</a> and import it into <a href='https://www.postman.com/' target='_blank'>Postman</a> if you wish to have a play/test and get familiar with the OASIS API before plugging it into your website/app/game/service.<br><br> You can download the Postman Dev Environment files below:<br><br><a target='_blank' href='https://oasisweb4.one/postman/OASIS_API_DEV.postman_environment.json'>Postman DEV Environment JSON</a><br><a target='_blank' href='https://oasisweb4.one/postman/OASIS_API_STAGING.postman_environment.json'>Postman STAGING Environment JSON</a><br><a target='_blank' href='https://oasisweb4.one/postman/OASIS_API_LIVE.postman_environment.json'>Postman LIVE Environment JSON</a><br>

This project is Open Source and if you have any feedback or better still, wish to get involved we would love to hear from you, please contact us on <a target='_blank' href='https://github.com/NextGenSoftwareUK/Our-World-OASIS-API-HoloNET-HoloUnity-And-.NET-HDK'>GitHub</a>, <a target='_blank' href='https://t.me/ourworldthegamechat'>Telegram</a>, <a target='_blank' href='https://discord.gg/RU6Z8YJ'>Discord</a> or using the <a href='mailto:ourworld@nextgensoftware.co.uk'>Contact</a> link below, we look forward to hearing from you...</b>

<b>If you wish to receive FREE training on how to code and still get to help build a better world with us then please sign up at <a target='_blank' href='https://www.thejusticeleagueaccademy.icu/'>The Justice League Academy</a>. This is a superhero training platform that enables you to unleash your inner superhero and <b>FULL POTENTAL!</b> We <b>BELEIVE</b> in <b>YOU</b> and we will help you find your gift for the world...</b>

<b>Check out the <a href='https://drive.google.com/file/d/1QPgnb39fsoXqcQx_YejdIhhoPbmSuTnF/view?usp=sharing' target='_blank'>DEV Plan/Roadmap</a> to see what has already been built and what is left to be built.</b>

<b>Please join the <a target='_blank' href='https://t.me/oasisapihackalong'>OASIS API Weekly Hackalong Telegram Group</a> if you wish to get the latest news and developments as well as take part in weekly hackalongs where we can help you get up to speed ASAP.</b>

<b>Please consider giving a <a target='_blank' href='http://www.gofundme.com/ourworldthegame'>donation</a> to help keep this vital project going... thank you.</b>



<br><b><b>Want to make a difference in the world?

What will be your legacy?

Ready to be a hero?</b>



<br>Please come join the Our World Tribe on <a href='https://t.me/ourworldthegamechat'>Telegram</a> or <a href='https://discord.gg/q9gMKU6'>Discord.</a>, we look forward to seeing you there... :)</b><b><b>

TOGETHER WE CAN CREATE A BETTER WORLD...</b></b>

<br><a href='https://github.com/dellamsOmega/OASIS/blob/master/NextGenSoftware.OASIS.API.ONODE.WebAPI/OASIS%20API%20RELEASE%20HISTORY.md'>Release History</a>

<a href='https://www.ourworldthegame.com/single-post/oasis-api-v0-0-1-altha-live'>v0.0.1 ALTHA</a>

<br><b>Links</b>

<a href='http://www.ourworldthegame.com'>http://www.ourworldthegame.com</a><br><a href='http://www.nextgensoftware.co.uk'>http://www.nextgensoftware.co.uk</a><br><a href='http://www.yoga4autism.com'>http://www.yoga4autism.com</a><br><a href='https://www.thejusticeleagueaccademy.icu/'>https://www.thejusticeleagueaccademy.icu/</a>

<a href='https://github.com/NextGenSoftwareUK/Our-World-OASIS-API-HoloNET-HoloUnity-And-.NET-HDK'>https://github.com/NextGenSoftwareUK/Our-World-OASIS-API-HoloNET-HoloUnity-And-.NET-HDK</a><br><a href='http://www.gofundme.com/ourworldthegame'>http://www.gofundme.com/ourworldthegame</a>

<a href='https://drive.google.com/file/d/1QPgnb39fsoXqcQx_YejdIhhoPbmSuTnF/view?usp=sharing'>DEV Plan/Roadmap</a><br><a href='https://drive.google.com/file/d/1nnhGpXcprr6kota1Y85HDDKsBfJHN6sn/view?usp=sharing'>The POWER Of The OASIS API</a><br>

<a href='https://drive.google.com/file/d/1b_G08UTALUg4H3jPlBdElZAFvyRcVKj1/view?usp=sharing'>Join The Our World Tribe (Dev Requirements)</a><br><a href='https://drive.google.com/file/d/12pCk20iLw_uA1yIfojcP6WwvyOT4WRiO/view?usp=sharing'>The Our World Mission/Summary</a>

<a href='http://www.facebook.com/ourworldthegame'>http://www.facebook.com/ourworldthegame</a><br><a href='http://www.twitter.com/ourworldthegame'>http://www.twitter.com/ourworldthegame</a><br><a href='https://www.youtube.com/channel/UC0_O4RwdY3lq1m3-K-njUxA'>https://www.youtube.com/channel/UC0_O4RwdY3lq1m3-K-njUxA</a>

<a href='https://t.me/ourworldthegamechat'>https://t.me/ourworldthegamechat</a> (Telegram General Chat)<br><a href='https://t.me/ourworldthegame'>https://t.me/ourworldthegame</a> (Telegram Our World Announcements)<br><a href='https://t.me/ourworldtechupdates'>https://t.me/ourworldtechupdates</a> (Telegram Our World Tech Updates)<br><a href='https://t.me/oasisapihackalong'>https://t.me/oasisapihackalong</a> OASIS API Weekly Hackalongs

<a href='https://discord.gg/q9gMKU6'>https://discord.gg/q9gMKU6</a>",
                    Title = VERSION,
                    Version = "v1",
                });

                // Set the comments path for the Swagger JSON and UI.
                var xmlFiles = new[]
                {
                    $"{Assembly.GetExecutingAssembly().GetName().Name}.xml",
                    "NextGenSoftware.OASIS.API.Core.xml",
                    "NextGenSoftware.OASIS.API.ONODE.Core.xml"
                };

                foreach (var xml in xmlFiles)
                {
                    var path = Path.Combine(AppContext.BaseDirectory, xml);
                    if (System.IO.File.Exists(path))
                        c.IncludeXmlComments(path, includeControllerXmlComments: true);
                }
            });

            /*
            services.Configure<CookiePolicyOptions>(options =>
            {
                // This lambda determines whether user consent for non-essential cookies is needed for a given request.
                options.CheckConsentNeeded = context => true;
                options.MinimumSameSitePolicy = SameSiteMode.None;
            });

            services.AddSession(options =>
            {
                options.IdleTimeout = TimeSpan.FromSeconds(10);
                options.Cookie.HttpOnly = true;
                options.Cookie.IsEssential = true;
            });*/

            // configure strongly typed settings object
            // services.Configure<AppSettings>(Configuration.GetSection("AppSettings"));

            // configure DI for application services
            //services.AddScoped<IEmailService, EmailService>();
            //services.AddScoped<ISolanaService, SolanaService>(); //TODO: Not sure we need this? Want to remove this along with all other services ASAP! Use Managers in OASIS.API.Core and OASIS.API.ONODE.Core instead!
            //services.AddScoped<ICargoService, CargoService>();
            //services.AddScoped<INftService, NftService>();
            //services.AddScoped<IOlandService, OlandService>();
            services.AddHttpContextAccessor();
            var offlineGrantSettings = NextGenSoftware.OASIS.API.DNA.OASISDNAManager.OASISDNA?.OASIS?.OfflineSessionGrants;
            if (offlineGrantSettings?.Enabled == true)
            {
                // Construct during startup so an enabled deployment cannot accept traffic with a missing or invalid signing key.
                var offlineGrantIssuer = new Services.HyperDriveOfflineSessionGrantIssuer(offlineGrantSettings);
                services.AddSingleton<Services.IHyperDriveOfflineSessionGrantIssuer>(offlineGrantIssuer);
            }
            var pushSettings = NextGenSoftware.OASIS.API.DNA.OASISDNAManager.OASISDNA?.OASIS?.MessagingPush ?? new NextGenSoftware.OASIS.API.DNA.MessagingPushSettings();
            // An enabled deployment builds the sender now, so unusable VAPID keys fail startup instead of the first push.
            Services.Messaging.IWebPushSender pushSender = pushSettings.Enabled
                ? new Services.Messaging.WebPushLibrarySender(pushSettings) : new Services.Messaging.DisabledWebPushSender();
            Services.Messaging.MessagingPushService.Current = new Services.Messaging.MessagingPushService(pushSettings,
                new Services.Messaging.HolonPushSubscriptionStore(() => NextGenSoftware.OASIS.API.Core.Managers.HolonManager.Instance), pushSender);
            // COSMIC X07: shared, certificate-protected federation cursor key ring (all hosts mount one key volume).
            var cursorHost = Services.Cql.CqlFederationKeyRing.HostFromEnvironment();
            if (cursorHost.IsError)
                throw new System.InvalidOperationException($"{cursorHost.ErrorCode}: {cursorHost.Message}", cursorHost.Exception);
            if (cursorHost.Result != null)
                services.AddSingleton(cursorHost.Result);
            services.AddSingleton<Services.HyperDrive.HyperDriveHostedProviderAccessor>();
            services.AddHostedService<Services.HyperDrive.OASISInitializationHostedService>();
            // Registered on every WEB4, but it does nothing unless that node's DNA has OASIS.Sandbox.Enabled (see SandboxCleanupHostedService).
            Services.Operations.HostedMongoWorkerControl.AddMaintenanceWorker<Services.Sandbox.SandboxCleanupHostedService>(services, Configuration);

            // Opt-in features, all configured in OASIS_DNA.json and OFF by default (OASIS.AccessLog, OASIS.Security.Mfa).
            services.AddHttpContextAccessor();
            services.AddSingleton<System.Func<NextGenSoftware.OASIS.API.DNA.AccessLogSettings>>(_ => () => OASISBootLoader.OASISBootLoader.OASISDNA?.OASIS?.AccessLog);
            services.AddSingleton(provider => new Services.AccessLog.AccessLogService(() => OASISBootLoader.OASISBootLoader.OASISDNA?.OASIS?.AccessLog,
                new Services.AccessLog.MongoAccessLogStore(provider.GetRequiredService<Services.Subscription.Ledger.LedgerStore>())));
            services.AddHostedService<Services.AccessLog.AccessLogFlushHostedService>();
            // Opt-in sealed (tamper-evident) holon history: OASIS.HolonSeal in OASIS_DNA.json, off by default; avatars and apps choose.
            services.AddSingleton(_ => new Services.Seal.HolonSealPolicy(() => OASISBootLoader.OASISBootLoader.OASISDNA?.OASIS?.HolonSeal));
            services.AddSingleton<Services.Seal.IHolonSealStore>(provider => new Services.Seal.MongoHolonSealStore(provider.GetRequiredService<Services.Subscription.Ledger.LedgerStore>()));
            services.AddHostedService<Services.Seal.HolonSealRefreshHostedService>();
            // Opt-in purge of earlier saved versions of deleted holons: OASIS.VersionPurge in OASIS_DNA.json, off by default; avatars and apps choose.
            services.AddSingleton(_ => new Services.Purge.HolonPurgePolicy(() => OASISBootLoader.OASISBootLoader.OASISDNA?.OASIS?.VersionPurge));
            services.AddSingleton<Services.Purge.IHolonPurgeStore>(provider => new Services.Purge.MongoHolonPurgeStore(provider.GetRequiredService<Services.Subscription.Ledger.LedgerStore>()));
            services.AddSingleton<Services.Purge.IHolonPurgeBackend>(_ => new Services.Purge.HolonManagerPurgeBackend(
                () => new NextGenSoftware.OASIS.API.Core.Managers.HolonManager(null, OASISBootLoader.OASISBootLoader.OASISDNA, NextGenSoftware.OASIS.API.Core.Managers.ProviderManager.Instance)));
            services.AddSingleton<Services.Purge.HolonPurgeService>();
            services.AddHostedService<Services.Purge.HolonPurgeHostedService>();
            // Opt-in anchoring of each hour's OCHAIN stamps to test networks: OASIS.OChain.Anchoring in OASIS_DNA.json, off by default.
            services.AddHostedService(provider => new Services.OChain.OChainAnchorHostedService(() => OASISBootLoader.OASISBootLoader.OASISDNA,
                dna => new NextGenSoftware.OASIS.API.Core.Managers.HolonManager(null, dna, NextGenSoftware.OASIS.API.Core.Managers.ProviderManager.Instance),
                provider.GetRequiredService<Microsoft.Extensions.Logging.ILogger<Services.OChain.OChainAnchorHostedService>>()));
            services.AddScoped<Services.AccessLog.AccessLogFilter>();
            // The second sign-in step lives in Core (AvatarManager applies it for every host); the MFA endpoints use the same service.
            services.AddSingleton(_ => NextGenSoftware.OASIS.API.Core.Security.Mfa.AvatarSecondFactor.Service);
            NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage.ConfiguredHolonReplicationRegistration.AddConfiguredCosmicHolonReplicationFromServices(
                services, Configuration["COSMIC_HOLON_REPLICATION_JSON"], provider =>
                    new NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage.HolonReplicationProviderResolver(
                        authority => NextGenSoftware.OASIS.API.Core.Managers.ProviderManager.Instance.GetStorageProvider(authority),
                        async cancellation => {
                            var initialized = await provider.GetRequiredService<Services.HyperDrive.HyperDriveHostedProviderAccessor>().GetAsync().ConfigureAwait(false);
                            cancellation.ThrowIfCancellationRequested();
                            if (initialized == null || initialized.IsError || initialized.IsWarning || initialized.Result == null)
                                throw new InvalidOperationException("Enabled COSMIC replication requires successful shared OASIS initialization.", initialized?.Exception);
                        }));
            Services.Operations.HostedMongoWorkerControl.AddHyperDriveWorker<Services.HyperDrive.HyperDriveCommandHostedService>(services, Configuration);
            Services.Operations.HostedMongoWorkerControl.AddHyperDriveWorker<Services.HyperDrive.HyperDriveFanOutHostedService>(services, Configuration);
            Services.Operations.HostedMongoWorkerControl.AddHyperDriveWorker<Services.HyperDrive.HyperDriveDomainChangeCaptureHostedService>(services, Configuration);
            Services.Operations.HostedMongoWorkerControl.AddHyperDriveWorker<Services.HyperDrive.HyperDriveSyncCompactionHostedService>(services, Configuration);
            services.TryAddSingleton<NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage.IHolonReplicationAuthorizationPolicy,
                Services.HyperDrive.CommittedOwnerReplicationPolicy>();
            Services.Operations.HostedMongoWorkerControl.AddHyperDriveWorker<Services.HyperDrive.HolonReplicationDeliveryHostedService>(services, Configuration);
            Services.OLand.OLandCommerceRegistration.AddOLandCommerce(services, Configuration);
            services.AddSingleton<Services.Places.WorldscapePlaceCatalogue>();
            services.AddSingleton<Services.Places.PlaceVisitService>();
            services.AddSingleton<Services.Gardens.GardenService>();
            Services.Operations.HostedMongoWorkerControl.AddMaintenanceWorker<Services.Gardens.GardenRewardWorker>(services, Configuration);
            // The ledger scope is the environment's one database name (OASISAPI_DEV/STAGING/LIVE/SANDBOX). Resolve it now so a
            // missing or wrong DNA setting stops start-up with a clear message instead of failing the first billing request.
            var subscriptionLedgerScope = Services.Subscription.SubscriptionMongoConfiguration.DatabaseName(Configuration);
            Microsoft.Extensions.DependencyInjection.Extensions.ServiceCollectionDescriptorExtensions.TryAddSingleton(services, _ => Services.OurWorld.OurWorldHolonStore.ForHost());
            services.AddSingleton(provider => new Services.Subscription.Ledger.LedgerStore(provider.GetRequiredService<Services.OurWorld.OurWorldHolonStore>()));
            services.AddSingleton(provider => new Services.Subscription.MongoSubscriptionUsageRepository(
                provider.GetRequiredService<Services.Subscription.Ledger.LedgerStore>(), subscriptionLedgerScope, TimeProvider.System,
                initializeEmptyLedger: Services.Subscription.SubscriptionMongoConfiguration.InitializeEmptyLedger(provider.GetRequiredService<IConfiguration>()),
                appPayAsYouGoEnabled: () => OASISBootLoader.OASISBootLoader.OASISDNA?.OASIS?.UsageVisibility?.AppPayAsYouGoEnabled ?? true));
            services.AddSingleton(provider => new Services.Subscription.HolonBootstrapAuthority(
                provider.GetRequiredService<Services.Subscription.Ledger.LedgerStore>()));
            services.AddSingleton<Services.Subscription.AccountClosureAdmissionService>();
            // One-off move of the old billing records into holons; off unless David turns it on for the release.
            if (string.Equals(Configuration[Services.Subscription.OldBillingImport.EnabledSetting], "true", StringComparison.OrdinalIgnoreCase))
                services.AddHostedService<Services.Subscription.OldBillingImport>();
            services.AddSingleton<Services.Subscription.ISubscriptionUsageRepository>(provider => provider.GetRequiredService<Services.Subscription.MongoSubscriptionUsageRepository>());
            services.AddSingleton<Services.Subscription.ISubscriptionBillingRepository>(provider => provider.GetRequiredService<Services.Subscription.MongoSubscriptionUsageRepository>());
            services.AddSingleton<Services.Subscription.IUsageSeriesSource>(provider => provider.GetRequiredService<Services.Subscription.MongoSubscriptionUsageRepository>());
            services.AddSingleton<Services.Subscription.ISandboxSubscriptionStore>(provider => provider.GetRequiredService<Services.Subscription.MongoSubscriptionUsageRepository>());
            services.AddSingleton(provider => new Services.Sandbox.SandboxSubscriptionLifecycle(
                () => provider.GetRequiredService<Services.Subscription.ISandboxSubscriptionStore>(),
                () => {
                    var routes = provider.GetService<NextGenSoftware.OASIS.API.Core.Services.Subscriptions.StorageAdmissionRoutes>();
                    foreach (var path in new[] { "/api/data/query-cql", "/api/data/query-cql/scalar", "/api/data/query-cql/federation" }) {
                        var request = new Microsoft.AspNetCore.Http.DefaultHttpContext();
                        request.Request.Method = "POST"; request.Request.Path = path;
                        if (routes?.Resolve(request) != null) return true;
                    }
                    return false;
                },
                () => new Services.Sandbox.SandboxSubscriptionPolicy(
                    NextGenSoftware.OASIS.API.Core.Managers.SandboxOptions.Enabled,
                    NextGenSoftware.OASIS.API.Core.Managers.SandboxOptions.Current.DemoAvatarUsernamePrefix,
                    NextGenSoftware.OASIS.API.Core.Managers.SandboxOptions.Current.DemoAvatarEmailDomain,
                    NextGenSoftware.OASIS.API.Core.Managers.SandboxOptions.Retention)));
            services.AddSingleton<Services.Subscription.IDelegatedUsageGrantRepository>(provider => provider.GetRequiredService<Services.Subscription.MongoSubscriptionUsageRepository>());
            services.AddSingleton<Services.Subscription.IAppAccountRepository>(provider => provider.GetRequiredService<Services.Subscription.MongoSubscriptionUsageRepository>());
            services.AddSingleton(new Services.Founders.FounderHoldings(
                new Services.Founders.HolonFounderRecords(() => OASISBootLoader.OASISBootLoader.OASISDNA,
                    () => NextGenSoftware.OASIS.API.Core.Managers.HolonManager.Instance),
                new Services.Founders.DasNftOwners(() => OASISBootLoader.OASISBootLoader.OASISDNA)));
            services.AddSingleton<Services.Subscription.ISubscriptionService, Services.Subscription.SubscriptionService>();
            services.AddSingleton<Services.Subscription.UsageWarningReader>();
            services.AddHttpClient("UsageWarningEmail", client => client.Timeout = TimeSpan.FromSeconds(15));
            services.AddTransient<Services.Subscription.UsageWarningEmailGateway>(sp =>
                new Services.Subscription.UsageWarningEmailGateway(
                    sp.GetRequiredService<System.Net.Http.IHttpClientFactory>().CreateClient("UsageWarningEmail"), TimeProvider.System));
            services.AddTransient<Services.Subscription.UsageWarningEmailDispatcher>();
            services.AddTransient<Services.Subscription.UsageWarningEmailService>();
            services.AddSingleton<Services.Subscription.ISubscriptionPlanPriceReader, Services.Subscription.StripeSubscriptionPlanPriceReader>();
            services.AddSingleton<Services.Subscription.SubscriptionPlanCatalogue>();
            services.AddSingleton<Services.Subscription.ISubscriptionBillingPortal, Services.Subscription.StripeSubscriptionBillingPortal>();
            services.AddSingleton<Services.Subscription.IPlatformExposureStore>(provider => provider.GetRequiredService<Services.Subscription.MongoSubscriptionUsageRepository>());
            services.AddSingleton<Services.Subscription.IPaidOverageStatementStore>(provider => provider.GetRequiredService<Services.Subscription.MongoSubscriptionUsageRepository>());
            services.AddSingleton<Services.Subscription.IPaidOverageGateway, Services.Subscription.StripePaidOverageGateway>();
            services.AddSingleton<Services.Subscription.PaidOverageBillingService>();
            Services.Subscription.LocalUsageAuthorityRegistration.AddLocalUsageAuthority(services,
                (avatarId, token) => Controllers.SubscriptionController.GetCurrentKarmaAsync(avatarId.ToString("D"), token));
            bool subscriptionUsageEnabled = string.Equals(Configuration["SUBSCRIPTION_USAGE_ENABLED"], "true", StringComparison.OrdinalIgnoreCase);
            services.AddSingleton<Services.Cql.ICqlV1Providers, Services.Cql.CqlV1Providers>();

            // SQL-like and free-text CQL (api/data/query-cql/sql and /ask).
            services.AddSingleton<Services.Cql.CqlTextCompiler>();
            services.AddHttpClient(Services.Cql.CqlTextMiddleware.Web6Client, client => client.Timeout = TimeSpan.FromSeconds(90))
                .ConfigurePrimaryHttpMessageHandler(() => new System.Net.Http.HttpClientHandler { AllowAutoRedirect = false });
            // What owners shared with a caller (and their groups) is part of every CQL query, per OASIS.Cql in the DNA.
            Services.Cql.CqlV1Compiler.SharedReads = new Services.Cql.DnaCqlSharedReads();
            services.AddSingleton<Services.Cql.CqlV1ResourceFilter>();
            services.AddHostedService<Services.Cosmic.CosmicRecoveryReadiness>();
            var storageUsagePolicy=NextGenSoftware.OASIS.API.Core.Services.Subscriptions.ConfiguredStorageAdmission.AddConfiguredStorageAdmission(
                services,Configuration,subscriptionUsageEnabled,_=>null,
                ()=>NextGenSoftware.OASIS.API.Core.Managers.ProviderManager.Instance.GetAllRegisteredProviders());
            if (Configuration["CQL_SEI_PUBLIC_SOURCE_JSON"] is string seiPublicSource)
                services.AddSingleton<Services.Cql.CqlReadSourceProfile>(_ => new Services.Cql.CqlReadSourceProfile(
                    NextGenSoftware.OASIS.API.Providers.SeiOASIS.SeiPublicAccountMetadataSource.FromJson(seiPublicSource)));
            if (Configuration["CQL_ARWEAVE_PUBLIC_SOURCE_JSON"] is string arweavePublicSource)
                services.AddSingleton<Services.Cql.CqlReadSourceProfile>(_ => new Services.Cql.CqlReadSourceProfile(
                    NextGenSoftware.OASIS.API.Providers.ArweaveOASIS.ArweavePublicHeaderMetadataSource.FromJson(arweavePublicSource)));
            if (Configuration["CQL_CARDANO_PUBLIC_SOURCE_JSON"] is string cardanoPublicSource)
                services.AddSingleton<Services.Cql.CqlReadSourceProfile>(_ => new Services.Cql.CqlReadSourceProfile(
                    NextGenSoftware.OASIS.API.Providers.CardanoOASIS.CardanoPublicHeaderMetadataSource.FromJson(cardanoPublicSource)));
            if (Configuration["CQL_STARKNET_PUBLIC_SOURCE_JSON"] is string starknetPublicSource)
                services.AddSingleton<Services.Cql.CqlReadSourceProfile>(_ => new Services.Cql.CqlReadSourceProfile(
                    NextGenSoftware.OASIS.API.Providers.StarknetOASIS.StarknetPublicHeaderMetadataSource.FromJson(starknetPublicSource)));
            if (Configuration["CQL_RADIX_PUBLIC_SOURCE_JSON"] is string radixPublicSource)
                services.AddSingleton<Services.Cql.CqlReadSourceProfile>(_ => new Services.Cql.CqlReadSourceProfile(
                    NextGenSoftware.OASIS.API.Providers.RadixOASIS.RadixPublicResourceMetadataSource.FromJson(radixPublicSource)));
            if (Configuration["CQL_ELROND_PUBLIC_SOURCE_JSON"] is string elrondPublicSource)
                services.AddSingleton<Services.Cql.CqlReadSourceProfile>(_ => new Services.Cql.CqlReadSourceProfile(
                    NextGenSoftware.OASIS.API.Providers.ElrondOASIS.ElrondPublicAccountMetadataSource.FromJson(elrondPublicSource)));
            if (Configuration["CQL_QUICKNODE_PUBLIC_SOURCE_JSON"] is string quickNodePublicSource)
                services.AddSingleton<Services.Cql.CqlReadSourceProfile>(_ => new Services.Cql.CqlReadSourceProfile(
                    Services.Cql.QuickNodePublicAccountMetadataSource.FromJson(quickNodePublicSource)));
            if (Configuration["CQL_GELATO_RELAY_PUBLIC_SOURCE_JSON"] is string gelatoRelayPublicSource)
                services.AddSingleton<Services.Cql.CqlReadSourceProfile>(_ => new Services.Cql.CqlReadSourceProfile(
                    Services.Cql.GelatoRelayPublicContractMetadataSource.FromJson(gelatoRelayPublicSource)));
            if (Configuration["CQL_SUI_PUBLIC_SOURCE_JSON"] is string suiPublicSource)
                services.AddSingleton<Services.Cql.CqlReadSourceProfile>(_ => new Services.Cql.CqlReadSourceProfile(
                    NextGenSoftware.OASIS.API.Providers.SuiOASIS.SuiPublicObjectMetadataSource.FromJson(suiPublicSource)));
            if (Configuration["CQL_APTOS_PUBLIC_SOURCE_JSON"] is string aptosPublicSource)
                services.AddSingleton<Services.Cql.CqlReadSourceProfile>(_ => new Services.Cql.CqlReadSourceProfile(
                    NextGenSoftware.OASIS.API.Providers.AptosOASIS.AptosPublicAccountMetadataSource.FromJson(aptosPublicSource)));
            if (Configuration["CQL_ALGORAND_PUBLIC_SOURCE_JSON"] is string algorandPublicSource)
                services.AddSingleton<Services.Cql.CqlReadSourceProfile>(_ => new Services.Cql.CqlReadSourceProfile(
                    NextGenSoftware.OASIS.API.Providers.AlgorandOASIS.AlgorandPublicAccountMetadataSource.FromJson(algorandPublicSource)));
            if (Configuration["CQL_STELLAR_PUBLIC_SOURCE_JSON"] is string stellarPublicSource)
                services.AddSingleton<Services.Cql.CqlReadSourceProfile>(_ => new Services.Cql.CqlReadSourceProfile(
                    NextGenSoftware.OASIS.API.Providers.StellarOASIS.StellarPublicHeaderMetadataSource.FromJson(stellarPublicSource)));
            if (Configuration["CQL_XRPL_PUBLIC_SOURCE_JSON"] is string xrplPublicSource)
                services.AddSingleton<Services.Cql.CqlReadSourceProfile>(_ => new Services.Cql.CqlReadSourceProfile(
                    NextGenSoftware.OASIS.API.Providers.XRPLOASIS.XrplPublicHeaderMetadataSource.FromJson(xrplPublicSource)));
            if (Configuration["CQL_BITCOIN_PUBLIC_SOURCE_JSON"] is string bitcoinPublicSource)
                services.AddSingleton<Services.Cql.CqlReadSourceProfile>(_ => new Services.Cql.CqlReadSourceProfile(
                    NextGenSoftware.OASIS.API.Providers.BitcoinOASIS.BitcoinPublicHeaderMetadataSource.FromJson(bitcoinPublicSource)));
            // Public grid summaries do not enable compute provisioning or MinIO writes.
            if (Configuration["CQL_THREEFOLD_PUBLIC_SOURCE_JSON"] is string threeFoldPublicSource)
                services.AddSingleton<Services.Cql.CqlReadSourceProfile>(_ => new Services.Cql.CqlReadSourceProfile(
                    NextGenSoftware.OASIS.API.Providers.ThreeFoldOASIS.ThreeFoldPublicNodeMetadataSource.FromJson(threeFoldPublicSource)));

            // Public country SQL reads never enroll owned ClickHouse table writes.
            if (Configuration["CQL_CLICKHOUSE_PUBLIC_SOURCE_JSON"] is string clickHousePublicSource)
                services.AddSingleton<Services.Cql.CqlReadSourceProfile>(_ => new Services.Cql.CqlReadSourceProfile(
                    NextGenSoftware.OASIS.API.Providers.ClickHouseOASIS.ClickHousePublicCountryMetadataSource.FromJson(clickHousePublicSource)));

            // Zcash summaries are an explicit anonymous read profile, never wallet operations.
            if (Configuration["CQL_ZCASH_PUBLIC_SOURCE_JSON"] is string zcashPublicSource)
                services.AddSingleton<Services.Cql.CqlReadSourceProfile>(_ => new Services.Cql.CqlReadSourceProfile(
                    NextGenSoftware.OASIS.API.Providers.ZcashOASIS.ZcashPublicBlockMetadataSource.FromJson(zcashPublicSource)));

            // Public Finney headers never enable Bittensor signing or AI operations.
            if (Configuration["CQL_BITTENSOR_PUBLIC_SOURCE_JSON"] is string bittensorPublicSource)
                services.AddSingleton<Services.Cql.CqlReadSourceProfile>(_ => new Services.Cql.CqlReadSourceProfile(
                    NextGenSoftware.OASIS.API.Providers.BittensorOASIS.BittensorPublicHeaderMetadataSource.FromJson(bittensorPublicSource)));

            // Public Akash indexer reads do not enable compute provisioning or writes.
            if (Configuration["CQL_AKASH_PUBLIC_SOURCE_JSON"] is string akashPublicSource)
                services.AddSingleton<Services.Cql.CqlReadSourceProfile>(_ => new Services.Cql.CqlReadSourceProfile(
                    NextGenSoftware.OASIS.API.Providers.AkashOASIS.AkashPublicProviderMetadataSource.FromJson(akashPublicSource)));

            // Eclipse metadata reads do not enable transaction or wallet writes.
            if (Configuration["CQL_ECLIPSE_PUBLIC_SOURCE_JSON"] is string eclipsePublicSource)
                services.AddSingleton<Services.Cql.CqlReadSourceProfile>(_ => new Services.Cql.CqlReadSourceProfile(
                    NextGenSoftware.OASIS.API.Providers.EclipseOASIS.EclipsePublicAccountMetadataSource.FromJson(eclipsePublicSource)));

            // ENS direct-resolution reads do not enable registration or wallet writes.
            if (Configuration["CQL_ENS_PUBLIC_SOURCE_JSON"] is string ensPublicSource)
                services.AddSingleton<Services.Cql.CqlReadSourceProfile>(_ => new Services.Cql.CqlReadSourceProfile(
                    NextGenSoftware.OASIS.API.Providers.ENSOASIS.EnsPublicNameMetadataSource.FromJson(ensPublicSource)));

            // Anonymous Blockscout address observations never enable signed writes.
            if (Configuration["CQL_BLOCKSCOUT_PUBLIC_SOURCE_JSON"] is string blockscoutPublicSource)
                services.AddSingleton<Services.Cql.CqlReadSourceProfile>(_ => new Services.Cql.CqlReadSourceProfile(
                    NextGenSoftware.OASIS.API.Providers.BlockscoutOASIS.BlockscoutOASIS.FromPublicQueryConfiguration(blockscoutPublicSource),
                    Services.Cql.CqlReadSourceActivationPolicy.TransientServerErrorOnce));

            // Pinned Celestia header reads never enable blob submission or node wallets.
            if (Configuration["CQL_CELESTIA_PUBLIC_SOURCE_JSON"] is string celestiaPublicSource)
                services.AddSingleton<Services.Cql.CqlReadSourceProfile>(_ => new Services.Cql.CqlReadSourceProfile(
                    NextGenSoftware.OASIS.API.Providers.CelestiaOASIS.CelestiaPublicHeaderMetadataSource.FromJson(celestiaPublicSource)));

            // Historical Chainflip swap observations never enable quotes or dispatch.
            if (Configuration["CQL_CHAINFLIP_PUBLIC_SOURCE_JSON"] is string chainflipPublicSource)
                services.AddSingleton<Services.Cql.CqlReadSourceProfile>(_ => new Services.Cql.CqlReadSourceProfile(
                    NextGenSoftware.OASIS.API.Providers.ChainflipOASIS.ChainflipPublicSwapMetadataSource.FromJson(chainflipPublicSource)));
            // Hyperlane Explorer metadata is a query-only source.
            if (Configuration["CQL_HYPERLANE_PUBLIC_SOURCE_JSON"] is string hyperlanePublicSource)
                services.AddSingleton<Services.Cql.CqlReadSourceProfile>(_ => new Services.Cql.CqlReadSourceProfile(
                    NextGenSoftware.OASIS.API.Providers.HyperlaneOASIS.HyperlanePublicMessageMetadataSource.FromJson(hyperlanePublicSource)));
            // Wormhole indexed messages are read-only, separate from cross-chain dispatch.
            if (Configuration["CQL_WORMHOLE_PUBLIC_SOURCE_JSON"] is string wormholePublicSource)
                services.AddSingleton<Services.Cql.CqlReadSourceProfile>(_ => new Services.Cql.CqlReadSourceProfile(
                    NextGenSoftware.OASIS.API.Providers.WormholeOASIS.WormholePublicOperationMetadataSource.FromJson(wormholePublicSource)));
            // Public Stacks principal reads are separate from Gaia/wallet storage.
            if (Configuration["CQL_STACKS_PUBLIC_SOURCE_JSON"] is string stacksPublicSource)
                services.AddSingleton<Services.Cql.CqlReadSourceProfile>(_ => new Services.Cql.CqlReadSourceProfile(
                    NextGenSoftware.OASIS.API.Providers.BlockStackOASIS.StacksPublicPrincipalMetadataSource.FromJson(stacksPublicSource)));
            // Anonymous Matrix aliases are a read-only profile, not a login session.
            if (Configuration["CQL_MATRIX_PUBLIC_SOURCE_JSON"] is string matrixPublicSource)
                services.AddSingleton<Services.Cql.CqlReadSourceProfile>(_ => new Services.Cql.CqlReadSourceProfile(
                    NextGenSoftware.OASIS.API.Providers.MatrixOASIS.MatrixPublicRoomMetadataSource.FromJson(matrixPublicSource)));
            // Signed public Nostr events are a separate read-only relay profile.
            if (Configuration["CQL_NOSTR_PUBLIC_SOURCE_JSON"] is string nostrPublicSource)
                services.AddSingleton<Services.Cql.CqlReadSourceProfile>(_ => new Services.Cql.CqlReadSourceProfile(
                    NextGenSoftware.OASIS.API.Providers.NostrOASIS.NostrOASIS.FromPublicQueryConfiguration(nostrPublicSource)));
            // Anonymous cached AppView profiles stay separate from PDS sessions.
            if (Configuration["CQL_BLUESKY_PUBLIC_SOURCE_JSON"] is string blueSkyPublicSource)
                services.AddSingleton<Services.Cql.CqlReadSourceProfile>(_ => new Services.Cql.CqlReadSourceProfile(
                    NextGenSoftware.OASIS.API.Providers.BlueSkyOASIS.BlueSkyPublicProfileMetadataSource.FromJson(blueSkyPublicSource)));
            // ChainLink AggregatorV3 reads are a separate unsigned query profile.
            if (Configuration["CQL_CHAINLINK_PUBLIC_SOURCE_JSON"] is string chainLinkPublicSource)
                services.AddSingleton<Services.Cql.CqlReadSourceProfile>(_ => new Services.Cql.CqlReadSourceProfile(
                    NextGenSoftware.OASIS.API.Providers.ChainLinkOASIS.ChainLinkPublicFeedMetadataSource.FromJson(chainLinkPublicSource)));
            // Native EOSIO/Vaulta account reads stay outside signed storage.
            // Explicit public Telos EVM reads, outside Antelope/wallet storage.
            if (Configuration["CQL_TELOS_PUBLIC_SOURCE_JSON"] is string telosPublicSource)
                services.AddSingleton<Services.Cql.CqlReadSourceProfile>(_ => new Services.Cql.CqlReadSourceProfile(
                    NextGenSoftware.OASIS.API.Providers.TelosOASIS.TelosPublicAccountMetadataSource.FromJson(telosPublicSource)));
            // Filecoin native identity and public FEVM reads are a separate
            // query profile, never wallet storage or default write authority.
            if (Configuration["CQL_FILECOIN_PUBLIC_SOURCE_JSON"] is string filecoinPublicSource)
                services.AddSingleton<Services.Cql.CqlReadSourceProfile>(_ => new Services.Cql.CqlReadSourceProfile(
                    NextGenSoftware.OASIS.API.Providers.FilecoinOASIS.FilecoinPublicAccountMetadataSource.FromJson(filecoinPublicSource)));
            if (Configuration["CQL_FANTOM_PUBLIC_SOURCE_JSON"] is string fantomPublicSource)
                services.AddSingleton<Services.Cql.CqlReadSourceProfile>(_ => new Services.Cql.CqlReadSourceProfile(
                    NextGenSoftware.OASIS.API.Providers.FantomOASIS.FantomPublicAccountMetadataSource.FromJson(fantomPublicSource)));
            if (Configuration["CQL_BERACHAIN_PUBLIC_SOURCE_JSON"] is string berachainPublicSource)
                services.AddSingleton<Services.Cql.CqlReadSourceProfile>(_ => new Services.Cql.CqlReadSourceProfile(
                    NextGenSoftware.OASIS.API.Providers.BerachainOASIS.BerachainPublicAccountMetadataSource.FromJson(berachainPublicSource)));
            if (Configuration["CQL_MONAD_PUBLIC_SOURCE_JSON"] is string monadPublicSource)
                services.AddSingleton<Services.Cql.CqlReadSourceProfile>(_ => new Services.Cql.CqlReadSourceProfile(
                    NextGenSoftware.OASIS.API.Providers.MonadOASIS.MonadPublicAccountMetadataSource.FromJson(monadPublicSource)));
            if (Configuration["CQL_ZKSYNC_PUBLIC_SOURCE_JSON"] is string zksyncPublicSource)
                services.AddSingleton<Services.Cql.CqlReadSourceProfile>(_ => new Services.Cql.CqlReadSourceProfile(
                    NextGenSoftware.OASIS.API.Providers.ZkSyncOASIS.ZkSyncPublicAccountMetadataSource.FromJson(zksyncPublicSource)));
            if (Configuration["CQL_ABSTRACT_PUBLIC_SOURCE_JSON"] is string abstractPublicSource)
                services.AddSingleton<Services.Cql.CqlReadSourceProfile>(_ => new Services.Cql.CqlReadSourceProfile(
                    NextGenSoftware.OASIS.API.Providers.AbstractOASIS.AbstractPublicAccountMetadataSource.FromJson(abstractPublicSource)));
            if (Configuration["CQL_LINEA_PUBLIC_SOURCE_JSON"] is string lineaPublicSource)
                services.AddSingleton<Services.Cql.CqlReadSourceProfile>(_ => new Services.Cql.CqlReadSourceProfile(
                    NextGenSoftware.OASIS.API.Providers.LineaOASIS.LineaPublicAccountMetadataSource.FromJson(lineaPublicSource)));
            if (Configuration["CQL_SCROLL_PUBLIC_SOURCE_JSON"] is string scrollPublicSource)
                services.AddSingleton<Services.Cql.CqlReadSourceProfile>(_ => new Services.Cql.CqlReadSourceProfile(
                    NextGenSoftware.OASIS.API.Providers.ScrollOASIS.ScrollPublicAccountMetadataSource.FromJson(scrollPublicSource)));
            if (Configuration["CQL_OPTIMISM_PUBLIC_SOURCE_JSON"] is string optimismPublicSource)
                services.AddSingleton<Services.Cql.CqlReadSourceProfile>(_ => new Services.Cql.CqlReadSourceProfile(
                    NextGenSoftware.OASIS.API.Providers.OptimismOASIS.OptimismPublicAccountMetadataSource.FromJson(optimismPublicSource)));
            if (Configuration["CQL_BASE_PUBLIC_SOURCE_JSON"] is string basePublicSource)
                services.AddSingleton<Services.Cql.CqlReadSourceProfile>(_ => new Services.Cql.CqlReadSourceProfile(
                    NextGenSoftware.OASIS.API.Providers.BaseOASIS.BasePublicAccountMetadataSource.FromJson(basePublicSource)));
            if (Configuration["CQL_AVALANCHE_PUBLIC_SOURCE_JSON"] is string avalanchePublicSource)
                services.AddSingleton<Services.Cql.CqlReadSourceProfile>(_ => new Services.Cql.CqlReadSourceProfile(
                    NextGenSoftware.OASIS.API.Providers.AvalancheOASIS.AvalanchePublicAccountMetadataSource.FromJson(avalanchePublicSource)));
            if (Configuration["CQL_BNB_PUBLIC_SOURCE_JSON"] is string bnbPublicSource)
                services.AddSingleton<Services.Cql.CqlReadSourceProfile>(_ => new Services.Cql.CqlReadSourceProfile(
                    NextGenSoftware.OASIS.API.Providers.BNBChainOASIS.BnbPublicAccountMetadataSource.FromJson(bnbPublicSource)));
            if (Configuration["CQL_QUESTDB_SYMBOL_SOURCE_JSON"] is string questDbSymbols)
                services.AddSingleton<Services.Cql.CqlReadSourceProfile>(_ => new Services.Cql.CqlReadSourceProfile(
                    NextGenSoftware.OASIS.API.Providers.QuestDBOASIS.QuestDbSymbolQuerySource.FromJson(questDbSymbols)));
            if (Configuration["CQL_ENSOFFCHAIN_PUBLIC_SOURCE_JSON"] is string ensOffchainPublicSource)
                services.AddSingleton<Services.Cql.CqlReadSourceProfile>(_ => new Services.Cql.CqlReadSourceProfile(
                    NextGenSoftware.OASIS.API.Providers.ENSOffchainOASIS.EnsOffchainPublicNameSource.FromJson(ensOffchainPublicSource)));
            if (Configuration["CQL_ROOTSTOCK_PUBLIC_SOURCE_JSON"] is string rootstockPublicSource)
                services.AddSingleton<Services.Cql.CqlReadSourceProfile>(_ => new Services.Cql.CqlReadSourceProfile(
                    NextGenSoftware.OASIS.API.Providers.RootstockOASIS.RootstockPublicAccountMetadataSource.FromJson(rootstockPublicSource)));
            if (Configuration["CQL_STORY_PUBLIC_SOURCE_JSON"] is string storyPublicSource)
                services.AddSingleton<Services.Cql.CqlReadSourceProfile>(_ => new Services.Cql.CqlReadSourceProfile(
                    NextGenSoftware.OASIS.API.Providers.StoryProtocolOASIS.StoryPublicAccountMetadataSource.FromJson(storyPublicSource)));
            if (Configuration["CQL_GITCOIN_PASSPORT_PUBLIC_SOURCE_JSON"] is string passportPublicSource)
                services.AddSingleton<Services.Cql.CqlReadSourceProfile>(_ => new Services.Cql.CqlReadSourceProfile(
                    NextGenSoftware.OASIS.API.Providers.GitcoinPassportOASIS.GitcoinPassportPublicContractMetadataSource.FromJson(passportPublicSource)));
            if (Configuration["CQL_LIT_CHIPOTLE_PUBLIC_SOURCE_JSON"] is string litPublicSource)
                services.AddSingleton<Services.Cql.CqlReadSourceProfile>(_ => new Services.Cql.CqlReadSourceProfile(
                    NextGenSoftware.OASIS.API.Providers.LitProtocolOASIS.LitChipotlePublicContractMetadataSource.FromJson(litPublicSource)));
            if (Configuration["CQL_LENS_V2_PUBLIC_SOURCE_JSON"] is string lensV2PublicSource)
                services.AddSingleton<Services.Cql.CqlReadSourceProfile>(_ => new Services.Cql.CqlReadSourceProfile(
                    NextGenSoftware.OASIS.API.Providers.LensV2OASIS.LensV2PublicContractMetadataSource.FromJson(lensV2PublicSource)));
            if (Configuration["CQL_ZKSYNC_SSO_PUBLIC_SOURCE_JSON"] is string ssoPublicSource)
                services.AddSingleton<Services.Cql.CqlReadSourceProfile>(_ => new Services.Cql.CqlReadSourceProfile(
                    NextGenSoftware.OASIS.API.Providers.ZkSyncSSOOASIS.ZkSyncSsoPublicContractSource.FromJson(ssoPublicSource)));
            if (Configuration["CQL_LENS_PUBLIC_SOURCE_JSON"] is string lensPublicSource)
                services.AddSingleton<Services.Cql.CqlReadSourceProfile>(_ => new Services.Cql.CqlReadSourceProfile(
                    NextGenSoftware.OASIS.API.Providers.LensOASIS.LensPublicAccountMetadataSource.FromJson(lensPublicSource)));
            if (Configuration["CQL_AZURE_BLOB_PUBLIC_SOURCE_JSON"] is string azureBlobPublicSource)
                services.AddSingleton<Services.Cql.CqlReadSourceProfile>(_ => new Services.Cql.CqlReadSourceProfile(
                    NextGenSoftware.OASIS.API.Providers.AzureStorageOASIS.AzureBlobPublicMetadataSource.FromJson(azureBlobPublicSource)));
            if (Configuration["CQL_GCS_PUBLIC_SOURCE_JSON"] is string googlePublicSource)
                services.AddSingleton<Services.Cql.CqlReadSourceProfile>(_ => new Services.Cql.CqlReadSourceProfile(
                    NextGenSoftware.OASIS.API.Providers.GoogleCloudOASIS.GoogleCloudPublicMetadataSource.FromJson(googlePublicSource)));
            if (Configuration["CQL_LAYERZERO_V2_PUBLIC_SOURCE_JSON"] is string layerZeroPublicSource)
                services.AddSingleton<Services.Cql.CqlReadSourceProfile>(_ => new Services.Cql.CqlReadSourceProfile(
                    NextGenSoftware.OASIS.API.Providers.LayerZeroV2OASIS.LayerZeroPublicMessageMetadataSource.FromJson(layerZeroPublicSource)));

            if (Configuration["CQL_STARGATE_PUBLIC_SOURCE_JSON"] is string stargatePublicSource)
                services.AddSingleton<Services.Cql.CqlReadSourceProfile>(_ => new Services.Cql.CqlReadSourceProfile(
                    NextGenSoftware.OASIS.API.Providers.StargateOASIS.StargatePublicMessageMetadataSource.FromJson(stargatePublicSource)));

            if (Configuration["CQL_DEBRIDGE_PUBLIC_SOURCE_JSON"] is string deBridgePublicSource)
                services.AddSingleton<Services.Cql.CqlReadSourceProfile>(_ => new Services.Cql.CqlReadSourceProfile(
                    NextGenSoftware.OASIS.API.Providers.deBridgeOASIS.DeBridgePublicOrderMetadataSource.FromJson(deBridgePublicSource)));

            if (Configuration["CQL_SYNAPSE_PUBLIC_SOURCE_JSON"] is string synapsePublicSource)
                services.AddSingleton<Services.Cql.CqlReadSourceProfile>(_ => new Services.Cql.CqlReadSourceProfile(
                    NextGenSoftware.OASIS.API.Providers.SynapseOASIS.SynapsePublicTransactionMetadataSource.FromJson(synapsePublicSource)));

            if (Configuration["CQL_CONNEXT_PUBLIC_SOURCE_JSON"] is string connextPublicSource)
                services.AddSingleton<Services.Cql.CqlReadSourceProfile>(_ => new Services.Cql.CqlReadSourceProfile(
                    NextGenSoftware.OASIS.API.Providers.ConnextOASIS.ConnextOASIS.FromPublicQueryConfiguration(connextPublicSource),
                    Services.Cql.CqlReadSourceActivationPolicy.TransientServerErrorOnce));

            if (Configuration["CQL_MIDEN_PUBLIC_SOURCE_JSON"] is string midenPublicSource)
                services.AddSingleton<Services.Cql.CqlReadSourceProfile>(_ => new Services.Cql.CqlReadSourceProfile(
                    NextGenSoftware.OASIS.API.Providers.MidenOASIS.MidenPublicBlockHeaderSource.FromJson(midenPublicSource)));

            if (Configuration["CQL_ESPRESSO_PUBLIC_SOURCE_JSON"] is string espressoPublicSource)
                services.AddSingleton<Services.Cql.CqlReadSourceProfile>(_ => new Services.Cql.CqlReadSourceProfile(
                    NextGenSoftware.OASIS.API.Providers.EspressoSystemsOASIS.EspressoPublicBlockHeaderSource.FromJson(espressoPublicSource)));

            if (Configuration["CQL_EIGENLAYER_PUBLIC_SOURCE_JSON"] is string eigenLayerPublicSource)
                services.AddSingleton<Services.Cql.CqlReadSourceProfile>(_ => new Services.Cql.CqlReadSourceProfile(
                    NextGenSoftware.OASIS.API.Providers.EigenLayerOASIS.EigenLayerPublicOperatorSource.FromJson(eigenLayerPublicSource)));

            if (Configuration["CQL_FHENIX_PUBLIC_SOURCE_JSON"] is string fhenixPublicSource)
                services.AddSingleton<Services.Cql.CqlReadSourceProfile>(_ => new Services.Cql.CqlReadSourceProfile(
                    NextGenSoftware.OASIS.API.Providers.FhenixOASIS.FhenixPublicTaskManagerSource.FromJson(fhenixPublicSource)));

            if (Configuration["CQL_AXELAR_PUBLIC_SOURCE_JSON"] is string axelarPublicSource)
                services.AddSingleton<Services.Cql.CqlReadSourceProfile>(_ => new Services.Cql.CqlReadSourceProfile(
                    NextGenSoftware.OASIS.API.Providers.AxelarOASIS.AxelarOASIS.FromPublicQueryConfiguration(axelarPublicSource),
                    Services.Cql.CqlReadSourceActivationPolicy.TransientServerErrorOnce));

            if (Configuration["CQL_RITUAL_PUBLIC_SOURCE_JSON"] is string ritualPublicSource)
                services.AddSingleton<Services.Cql.CqlReadSourceProfile>(_ => new Services.Cql.CqlReadSourceProfile(
                    NextGenSoftware.OASIS.API.Providers.RitualOASIS.RitualPublicBlockSource.FromJson(ritualPublicSource)));

            Services.Cql.CqlDaprReadSourceRegistration.AddDaprReadSource(services, Configuration);
            Services.Cql.CqlHoloOasisReadSourceRegistration.AddHoloOasisReadSource(services, Configuration);

            if (Configuration["CQL_NATS_PUBLIC_SOURCE_JSON"] is string natsPublicSource)
                services.AddSingleton<Services.Cql.CqlReadSourceProfile>(_ => new Services.Cql.CqlReadSourceProfile(
                    NextGenSoftware.OASIS.API.Providers.NATSJetStreamOASIS.NatsPublicCqlProfile.FromConfiguredJson(natsPublicSource,
                        Configuration["CQL_NATS_PUBLIC_SOURCE_USERNAME"],
                        Configuration["CQL_NATS_PUBLIC_SOURCE_PASSWORD"], Configuration["OASIS_SANDBOX_NATS"],
                        NextGenSoftware.OASIS.API.Core.Managers.SandboxOptions.Enabled)));

            if (Configuration["CQL_DUCKDB_QUERY_CONNECTION_STRING"] is string duckDbQueryConnection)
                services.AddSingleton<Services.Cql.CqlReadSourceProfile>(_ => new Services.Cql.CqlReadSourceProfile(
                    new NextGenSoftware.OASIS.API.Providers.DuckDBOASIS.DuckDBOASIS(duckDbQueryConnection)));

            Services.Cql.CqlReviewedNetworkReadSourceRegistration.AddReviewedNetworkReadSources(services, Configuration,
                NextGenSoftware.OASIS.API.Core.Managers.SandboxOptions.Enabled);
            Services.Cql.CqlPouchDbReadSourceRegistration.AddPouchDbReadSource(services, Configuration);
            Services.Cql.CqlSupabaseReadSourceRegistration.AddSupabaseReadSource(services, Configuration,
                NextGenSoftware.OASIS.API.Core.Managers.SandboxOptions.Enabled);
            Services.Cql.CqlConvexReadSourceRegistration.AddConvexReadSource(services, Configuration,
                NextGenSoftware.OASIS.API.Core.Managers.SandboxOptions.Enabled);
            Services.Cql.CqlPlanetScaleReadSourceRegistration.AddPlanetScaleReadSource(services, Configuration);
            Services.Cql.CqlCouchDbReadSourceRegistration.AddCouchDbReadSource(services, Configuration);
            Services.Cql.CqlInfluxDbReadSourceRegistration.AddInfluxDbReadSource(services, Configuration);
            Services.Cql.CqlWeaviateReadSourceRegistration.AddWeaviateReadSource(services, Configuration);
            Services.Cql.CqlUrbitReadSourceRegistration.AddUrbitReadSource(services, Configuration);
            Services.Cql.CqlCloudinaryReadSourceRegistration.AddCloudinaryReadSource(services, Configuration);
            Services.Cql.CqlLoopbackTeachingSourceRegistration.AddLoopbackTeachingSources(services, Configuration);
            Services.Cql.CqlRegistryAndObjectReadSourceRegistration.AddRegistryAndObjectReadSources(services, Configuration);
            Services.Cql.LocalFileCqlRegistration.AddConfigured(services, Configuration,
                NextGenSoftware.OASIS.API.Core.Managers.SandboxOptions.Enabled);
            services.AddSingleton<Services.Cql.ICqlHostedSourceRegistry, Services.Cql.CqlHostedSourceRegistry>();
            services.AddSingleton(Services.Cql.CqlHostedQueryExamples.FromConfiguration(Configuration));
            services.AddSingleton(provider => new Services.Cql.CqlHostedSources(
                provider.GetService<NextGenSoftware.OASIS.API.Core.Services.Subscriptions.IPreparedStorageAdmissionFactory>()
                    as NextGenSoftware.OASIS.API.Core.Services.Subscriptions.PricedStorageAdmissionFactory,
                provider.GetRequiredService<Services.Cql.ICqlHostedSourceRegistry>(),
                provider.GetRequiredService<Microsoft.Extensions.Logging.ILogger<Services.Cql.CqlHostedSources>>(),
                provider.GetRequiredService<Services.Cql.CqlHostedQueryExamples>(),
                provider.GetServices<Services.Cql.CqlPublicReadCatalogue>()));
            services.AddSingleton<IHostedService>(provider => provider.GetRequiredService<Services.Cql.CqlHostedSources>());
            if(Configuration["PREPARED_STORAGE_ADMISSION_JSON"]!=null)
                NextGenSoftware.OASIS.API.Core.Services.Subscriptions.LocalWeb4UsageLedgerRegistration.AddLocalWeb4UsageLedger(services,Configuration,
                    context => GraphQL.GraphQlPlacesUsageAdmission.SelectUsagePolicy(context, storageUsagePolicy(context)));
            if (subscriptionUsageEnabled)
            {
                Services.Operations.HostedMongoWorkerControl.AddMaintenanceWorker<Services.Subscription.SubscriptionUsageExpiryWorker>(services, Configuration);
                Services.Operations.HostedMongoWorkerControl.AddMaintenanceWorker<Services.Subscription.PaidOverageBillingWorker>(services, Configuration);
                NextGenSoftware.OASIS.API.Core.Services.Subscriptions.SubscriptionTelemetryRegistration.AddSubscriptionUsageTelemetry(services, Configuration, "WEB4");
            }
            Services.SubscriptionReconciliation.UsageReconciliationRegistration.AddUsageReconciliation(services,
                subscriptionUsageEnabled && Services.Operations.HostedMongoWorkerControl.ReconciliationMayStart(Configuration));
            // Use distributed counter for multi-pod safety; falls back to in-process when storage is unavailable
            services.AddSingleton<Services.IHerzCounterService, Services.DistributedHerzCounterService>();
            services.AddSingleton<Services.IQeaSealService, Services.QeaSealService>();
            // Voice biometrics — wire Azure impl when configured, no-op otherwise
            services.AddSingleton<Services.IVoiceBiometricService>(sp =>
            {
                var cfg = NextGenSoftware.OASIS.API.DNA.OASISDNAManager.OASISDNA?.OASIS?.Security?.Biometric;
                if (cfg != null && cfg.Enabled && cfg.VoiceEnabled)
                    return new Services.AzureVoiceBiometricService();
                return new Services.NullVoiceBiometricService();
            });

            // Per-IP rate limiting — config driven via OASISDNA.OASIS.Security.RateLimiting
            // Config is read per-request so hot-changes to OASISDNA take effect without restart
            services.AddRateLimiter(options =>
            {
                options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
                {
                    var cfg = OASISBootLoader.OASISBootLoader.OASISDNA?.OASIS?.Security?.RateLimiting;

                    // OASISDNA not yet loaded (first request) or feature disabled — pass through
                    if (cfg == null || !cfg.Enabled)
                        return RateLimitPartition.GetNoLimiter("no-limit");

                    var clientIp = NextGenSoftware.OASIS.API.Core.Services.Hosting.ClientAddress.Of(context) ?? "unknown";
                    return RateLimitPartition.GetSlidingWindowLimiter(clientIp,
                        _ => new SlidingWindowRateLimiterOptions
                        {
                            PermitLimit      = cfg.RequestsPerWindow,
                            Window           = TimeSpan.FromSeconds(cfg.WindowSeconds),
                            SegmentsPerWindow = cfg.WindowSegments,
                            QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                            QueueLimit       = cfg.QueueLimit
                        });
                });

                // Forgot-password starts account work after the reply, so one client address gets only a few a minute.
                options.AddPolicy(Security.ForgotPasswordRateLimit.PolicyName, Security.ForgotPasswordRateLimit.Partition);

                options.OnRejected = async (ctx, token) =>
                {
                    ctx.HttpContext.Response.StatusCode = 429;
                    ctx.HttpContext.Response.ContentType = "application/json";
                    await ctx.HttpContext.Response.WriteAsync(
                        "{\"IsError\":true,\"Message\":\"Too many requests. Please slow down and try again later.\"}", token);
                };
            });
            services.AddAuthentication("OASIS")
                .AddScheme<Microsoft.AspNetCore.Authentication.AuthenticationSchemeOptions, Middleware.OASISAuthHandler>("OASIS", null);
            NextGenSoftware.OASIS.API.RestTransport.RestOperationRegistration.AddRestOperationDispatcher(services);
            services.AddGrpc(options => options.Interceptors.Add<Security.OASISGrpcAuthorizationInterceptor>());

            services.AddGraphQLServer()
                .DisableIntrospection(false)
                .AddWeb4RequestLimits()
                .AddType(new HotChocolate.Types.AnyType("JSON"))
                .BindRuntimeType<System.Collections.Generic.Dictionary<string, object>>("JSON")
                .AddQueryType<Query>()
                .AddMutationType<Mutation>()
                .AddRestOperationFields()
                .UseField<Security.OASISGraphQLAuthorizationMiddleware>()
                .AddType<GraphQL.Types.AvatarType>()
                .AddType<GraphQL.Types.HolonType>()
                .AddOasisDataTypes()
                // Removes the IHolon persistence methods that HotChocolate would otherwise infer as fields
                // taking an 'IHolon (Input)' argument, which made the whole schema fail to build.
                .TryAddTypeInterceptor<GraphQL.OASISMethodFieldTypeInterceptor>();

            //services.AddCors(options =>
            //{
            //    options.AddPolicy(MyAllowSpecificOrigins,
            //    builder =>
            //    {
            //        builder.WithOrigins("https://localhost:44371").AllowAnyOrigin().AllowAnyHeader().AllowAnyMethod();
            //        builder.WithOrigins("https://localhost").AllowAnyOrigin().AllowAnyHeader().AllowAnyMethod();
            //    });
            //});

            //  services.AddControllers();

            //TODO: Don't think this is used anymore? Take out...
            // configure basic authentication 
            //  services.AddAuthentication("BasicAuthentication")
            //     .AddScheme<AuthenticationSchemeOptions, BasicAuthenticationHandler>("BasicAuthentication", null);
        }

        // This method gets called by the runtime. Use this method to configure the HTTP request pipeline.
        //public void Configure(IApplicationBuilder app, IWebHostEnvironment env, DataContext context)
        public void Configure(IApplicationBuilder app, IWebHostEnvironment env)
        {
            // First, so a generated gRPC/GraphQL operation runs through every middleware below.
            // Before everything else: a request wakes an idle host before anything handles it.
            NextGenSoftware.OASIS.API.Core.Services.Hosting.IdleSleepMiddleware.UseOASISIdleSleep(app);
            NextGenSoftware.OASIS.API.RestTransport.RestOperationRegistration.UseRestOperationDispatcher(app);
            // Railway terminates TLS at its edge and forwards plain HTTP, so without this UseHttpsRedirection
            // saw scheme=http and 301-redirected https://.../graphql to http://.../graphql (a downgrade).
            // Must run before UseHttpsRedirection/UseRouting so Request.Scheme is already corrected.
            // Only from the proxy networks in OASIS.Security.TrustedProxyNetworks; X-Forwarded-Host is never honoured.
            NextGenSoftware.OASIS.API.Core.Services.Hosting.TrustedProxyForwarding.UseOASISForwardedHeaders(app);


            // Fail loudly at startup when outbound email is not configured - a stale/blank Resend key
            // previously only showed up as a per-registration warning in the client response.
            try
            {
                var emailDna = NextGenSoftware.OASIS.API.DNA.OASISDNAManager.OASISDNA;
                if (emailDna?.OASIS?.Email != null && !emailDna.OASIS.Email.DisableAllEmails
                    && string.IsNullOrWhiteSpace(emailDna.OASIS.Email.ResendKey)
                    && string.IsNullOrWhiteSpace(emailDna.OASIS.Email.SmtpHost))
                {
                    LoggingManager.Log("EMAIL NOT CONFIGURED: no Resend API key found (set OASIS_RESEND_KEY or RESEND_API_KEY, or OASIS.Email.ResendKey in OASIS_DNA.json). Verification / forgot-password / reset-password emails will NOT be delivered.", LogType.Error);
                }
            }
            catch (Exception emailCfgEx)
            {
                LoggingManager.Log($"Could not validate email configuration at startup: {emailCfgEx.Message}", LogType.Error);
            }

            // OAuth sign-in serves only registered clients and usable redirect URIs; say at startup what it will refuse.
            var oidcSettings = NextGenSoftware.OASIS.API.DNA.OASISDNAManager.OASISDNA?.OASIS?.Security?.Oidc;
            if (oidcSettings?.Enabled == true)
            {
                if (oidcSettings.Clients == null || oidcSettings.Clients.Count == 0)
                    LoggingManager.Log("OIDC: no client is registered in OASIS.Security.Oidc.Clients, so /oauth/authorize and /oauth/token refuse every request.", LogType.Warning);
                foreach (var problem in NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Oidc.OidcClientRegistry.Validate(oidcSettings))
                    LoggingManager.Log("OIDC CLIENT SETTINGS: " + problem, LogType.Error);
                foreach (var problem in NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Oidc.OidcHubOrigins.Validate(oidcSettings))
                    LoggingManager.Log("OIDC HUB ORIGINS: " + problem, LogType.Error);
            }

            // Wire up the DID challenge nonce store based on OASISDNA config
            var didStoreCfg = NextGenSoftware.OASIS.API.DNA.OASISDNAManager.OASISDNA?.OASIS?.Security?.DIDChallengeStore;
            if (didStoreCfg?.Provider?.Equals("Redis", StringComparison.OrdinalIgnoreCase) == true
                && !string.IsNullOrWhiteSpace(didStoreCfg.RedisConnectionString))
            {
                DIDChallengeStore.SetProvider(new RedisDIDChallengeStore(
                    didStoreCfg.RedisConnectionString,
                    didStoreCfg.RedisKeyPrefix ?? "oasis:did:challenge:",
                    didStoreCfg.NonceTtlSeconds > 0 ? didStoreCfg.NonceTtlSeconds : DIDChallengeStore.NonceTtlSeconds));
                LoggingManager.Log("DID challenge store: Redis", LogType.Info);
            }
            else
            {
                LoggingManager.Log("DID challenge store: InMemory (single-node)", LogType.Info);
            }

            LoggingManager.Log("Starting up The OASIS... (REST API)", LogType.Info);
            LoggingManager.Log("Test Debug", LogType.Debug);
            LoggingManager.Log("Test Info", LogType.Info);
            LoggingManager.Log("Test Warning", LogType.Warning);
            LoggingManager.Log("Test Error", LogType.Error);

            // migrate database changes on startup (includes initial db creation)
            //context.Database.Migrate();

            //            IApplicationBuilder app, IHostingEnvironment env)
            //{
            //                app.UseDeveloperExceptionPage();
            //                app.UseStaticFiles();
            //                app.UseMvcWithDefaultRoute();
            //            }


            // generated swagger json and swagger ui middleware
            app.UseSwagger();
            app.UseSwaggerUI(config =>
            {
                config.SwaggerEndpoint("/swagger/v1/swagger.json", VERSION);
                config.ConfigObject.AdditionalItems["tagsSorter"] = "alpha";
                config.ConfigObject.AdditionalItems["syntaxHighlight"] = new Dictionary<string, object>
                {
                    ["activated"] = false
                };
            });


            if (env.IsDevelopment())
                app.UseDeveloperExceptionPage();
            app.UseMiddleware<NextGenSoftware.OASIS.API.ONODE.WebAPI.Middleware.SecurityHeadersMiddleware>();
            app.UseStaticFiles();
            // app.UseMvcWithDefaultRoute();

            // Skip HTTPS redirect in Testing/Development — no local TLS cert, and Railway terminates TLS externally
            if (!string.Equals(env.EnvironmentName, "Testing", StringComparison.OrdinalIgnoreCase)
                && !env.IsDevelopment())
                app.UseHttpsRedirection();

            // WebSocket support — used by OPORTAL in local mode for real-time state push
            app.UseWebSockets(new WebSocketOptions { KeepAliveInterval = TimeSpan.FromSeconds(30) });

            // Each request gets its own file scope: the managers may use only the temporary folders that request made.
            app.Use(async (context, next) =>
            {
                using (NextGenSoftware.OASIS.API.ONODE.Core.Managers.ServerFiles.BeginRequest())
                    await next();
            });

            app.UseRouting();
            //app.UseSession();

            // global cors policy — open to any origin so OASIS APIs are pluggable everywhere
            ConfigureBrowserCors(app, NextGenSoftware.OASIS.API.DNA.OASISDNAManager.OASISDNA?.OASIS?.Sandbox);

            //TODO: Was this, check later...
            //app.UseCors(MyAllowSpecificOrigins);

            // Rate limiting: per-IP sliding window, config via OASISDNA.OASIS.Security.RateLimiting
            app.UseMiddleware<RequestTimingMiddleware>();
            app.UseRateLimiter();

            // Any request may read or write HoloOASIS, by name or through failover. If its on-demand conductor is running it must not stop part-way through one.
            // This neither starts it nor counts as use.
            app.Use(async (context, next) =>
            {
                using var holo = context.WebSockets.IsWebSocketRequest ? null : Services.Cql.HoloOasisOnDemand.Current?.TryHold();
                await next();
            });

            app.UseMiddleware<OASISRequestContextMiddleware>();
            // The calling app is its VERIFIED id (id and key checked against the app accounts), never the bare header a client
            // can set. Resolved once here; the second sign-in step, sealed history, purge scheduling, the access log and the
            // purge audit all read it from OASISRequestContext.AppId.
            app.UseMiddleware<VerifiedAppIdentityMiddleware>();
            app.UseMiddleware<OASISMiddleware>();
            app.UseMiddleware<ErrorHandlerMiddleware>();
            // API key gate, shared by every host: off unless OASISDNA.OASIS.Security.RequireApiKey is true and a key is set
            // (Security.ApiKey, or the OASIS_API_KEY environment variable, which wins).
            NextGenSoftware.OASIS.API.HostMiddleware.ApiKeyMiddleware.Use(app, Web4ApiKeyGatePaths.Paths);
            NextGenSoftware.OASIS.API.HostMiddleware.PasswordResetShutdown.Register(app); // finish pending forgot-password emails before stopping
            // Messaging socket upgrades (/ws/messaging?ticket=...) run after the rate limiter, so a ticket holder is limited like
            // any other caller; the ticket, not a bearer header, authenticates them, so this stays before JwtMiddleware.
            app.UseMiddleware<NextGenSoftware.OASIS.API.ONODE.WebAPI.Middleware.MessagingWebSocketMiddleware>();
            Services.Subscription.MintLimitsRegistration.Apply(app.ApplicationServices, () => OASISBootLoader.OASISBootLoader.OASISDNA);
            app.UseMiddleware<JwtMiddleware>();
            app.UseAuthentication();
            app.UseAuthorization();

            // Browser subscriptions authenticate through JwtMiddleware before acceptance.
            app.Use(async (context, next) =>
            {
                if (!context.Request.Path.StartsWithSegments("/ws/onode", out var remainder)
                    || !context.WebSockets.IsWebSocketRequest)
                { await next(); return; }
                if (context.Items["Avatar"] is not NextGenSoftware.OASIS.API.Core.Interfaces.IAvatar avatar)
                { context.Response.StatusCode = StatusCodes.Status401Unauthorized; return; }
                if (avatar.AvatarType?.Value != NextGenSoftware.OASIS.API.Core.Enums.AvatarType.Wizard)
                { context.Response.StatusCode = StatusCodes.Status403Forbidden; return; }
                if (!context.WebSockets.WebSocketRequestedProtocols.Contains("oasis-onode-v1"))
                { context.Response.StatusCode = StatusCodes.Status400BadRequest; return; }
                var nodeId = remainder.Value?.TrimStart('/') ?? "";
                if (string.IsNullOrWhiteSpace(nodeId))
                { context.Response.StatusCode = StatusCodes.Status400BadRequest; return; }
                using var socket = await context.WebSockets.AcceptWebSocketAsync("oasis-onode-v1");
                Hubs.ONODEWebSocketHub.Register(nodeId, socket);
                try
                {
                    var buffer = new byte[128];
                    while (socket.State == System.Net.WebSockets.WebSocketState.Open)
                    {
                        var received = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), context.RequestAborted);
                        if (received.MessageType == System.Net.WebSockets.WebSocketMessageType.Close)
                        {
                            await socket.CloseOutputAsync(System.Net.WebSockets.WebSocketCloseStatus.NormalClosure,
                                "Closed by client", context.RequestAborted);
                            break;
                        }
                    }
                }
                catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested) { }
                catch (System.Net.WebSockets.WebSocketException) { }
                finally { Hubs.ONODEWebSocketHub.Unregister(nodeId, socket); }
            });

            // Must run before usage admission: it gives a text query the path of the typed query it compiles to.
            app.UseMiddleware<Services.Cql.CqlTextMiddleware>();

            if(Configuration["PREPARED_STORAGE_ADMISSION_JSON"]!=null)
            {
                // Generated gRPC/GraphQL operations are metered once, as the REST route they run.
                NextGenSoftware.OASIS.API.RestTransport.RestOperationMetering.UseMeteringExceptGeneratedCarriers(app, metered =>
                {
                    metered.UseMiddleware<GraphQL.GraphQlPlacesUsageAdmission>();
                    metered.UseMiddleware<NextGenSoftware.OASIS.API.Core.Services.Subscriptions.Web4UsageLedgerMiddleware>();
                    NextGenSoftware.OASIS.API.Core.Services.Subscriptions.ConfiguredStorageAdmission.UseConfiguredStorageAdmission(metered,
                        GraphQL.GraphQlPlacesUsageAdmission.RequiresPreparedStorage);
                });
            }

            app.UseEndpoints(endpoints =>
            {
                endpoints.MapGraphQL();
                endpoints.MapControllers();
                Services.HyperDrive.CosmicHolonReplicationEndpoints.MapCosmicHolonReplicationReadiness(endpoints);
                NextGenSoftware.OASIS.API.RestTransport.Web4.RestGrpcEndpoints.MapRestOperationGrpcServices(endpoints);
                endpoints.MapGrpcService<AvatarGrpcService>();
                endpoints.MapGrpcService<KarmaGrpcService>();
                endpoints.MapGrpcService<DataGrpcService>();
                endpoints.MapGrpcService<SocialGrpcService>();
                endpoints.MapGrpcService<ClanGrpcService>();
                endpoints.MapGrpcService<ChatGrpcService>();
                endpoints.MapGrpcService<MessagingGrpcService>();
                endpoints.MapGrpcService<FilesGrpcService>();
                endpoints.MapGrpcService<GiftsGrpcService>();
                endpoints.MapGrpcService<EggsGrpcService>();
                endpoints.MapGrpcService<VideoGrpcService>();
                endpoints.MapGrpcService<StatsGrpcService>();
                endpoints.MapGrpcService<SettingsGrpcService>();
                endpoints.MapGrpcService<HyperDriveGrpcService>();
                endpoints.MapGrpcService<BridgeGrpcService>();
                endpoints.MapGrpcService<WalletGrpcService>();
                endpoints.MapGrpcService<CompetitionGrpcService>();
                endpoints.MapGrpcService<SeedsGrpcService>();
                endpoints.MapGrpcService<SearchGrpcService>();
                endpoints.MapGrpcService<ONETGrpcService>();
                endpoints.MapGrpcService<ONODEGrpcService>();
                endpoints.MapGrpcService<ProviderGrpcService>();
                endpoints.MapGrpcService<KeysGrpcService>();
                endpoints.MapGrpcService<EOSIOGrpcService>();
                endpoints.MapGrpcService<HolochainGrpcService>();
                endpoints.MapGrpcService<MapGrpcService>();
                endpoints.MapGrpcService<PlacesGrpcService>();
                endpoints.MapGrpcService<OLandGrpcService>();
                endpoints.MapGrpcService<ShareGrpcService>();
                endpoints.MapGrpcService<SolanaGrpcService>();
                endpoints.MapGrpcService<NftGrpcService>();
                endpoints.MapGrpcService<SubscriptionGrpcService>();
                endpoints.MapGet("/", context =>
                {
                    context.Response.Redirect("/swagger");
                    return Task.CompletedTask;
                });
            });

            //  string dbConn = configuration.GetSection("MySettings").GetSection("DbConnection").Value;

            /*
            app.UseEndpoints(endpoints =>
            {
                endpoints.MapControllerRoute(
                    name: "default",
                    pattern: "{controller=Home}/{action=Index}/{id?}");

                //endpoints.MapControllerRoute(name: "phases",
                //    pattern: "phases/",
                //    //pattern: "phases/{*article}",
                //    defaults: new { controller = "SmartContractManagement", action = "GetAllPhases" });
            });*/
        }
    }
}

















//using System;
//using System.Collections.Generic;
//using System.Linq;
//using System.Threading.Tasks;
//using Microsoft.AspNetCore.Builder;
//using Microsoft.AspNetCore.Hosting;
//using Microsoft.AspNetCore.HttpsPolicy;
//using Microsoft.AspNetCore.Mvc;
//using Microsoft.Extensions.Configuration;
//using Microsoft.Extensions.DependencyInjection;
//using Microsoft.Extensions.Logging;
//using Microsoft.Extensions.Options;

//namespace NextGenSoftware.OASIS.API.ONODE.WebAPI
//{
//    public class Startup
//    {
//        public Startup(IConfiguration configuration)
//        {
//            Configuration = configuration;
//        }

//        public IConfiguration Configuration { get; }

//        // This method gets called by the runtime. Use this method to add services to the container.
//        public void ConfigureServices(IServiceCollection services)
//        {
//            services.AddMvc().SetCompatibilityVersion(CompatibilityVersion.Version_2_2);
//        }

//        // This method gets called by the runtime. Use this method to configure the HTTP request pipeline.
//        public void Configure(IApplicationBuilder app, IHostingEnvironment env)
//        {
//            if (env.IsDevelopment())
//            {
//                app.UseDeveloperExceptionPage();
//            }
//            else
//            {
//                // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
//                app.UseHsts();
//            }

//            app.UseHttpsRedirection();
//            app.UseMvc();
//        }
//    }
//}
