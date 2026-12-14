using NextGenSoftware.OASIS.API.Providers.TONOASIS;
//using NextGenSoftware.OASIS.API.Providers.ZkSyncOASIS;
//using NextGenSoftware.OASIS.API.Providers.LineaOASIS;
//using NextGenSoftware.OASIS.API.Providers.ScrollOASIS;
//using NextGenSoftware.OASIS.API.Providers.XRPLOASIS;
using NextGenSoftware.CLI.Engine;
using NextGenSoftware.Logging;
using NextGenSoftware.Logging.NLogger;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.Providers.ActivityPubOASIS;
using NextGenSoftware.OASIS.API.Providers.AptosOASIS;
using NextGenSoftware.OASIS.API.Providers.ArbitrumOASIS;
using NextGenSoftware.OASIS.API.Providers.AvalancheOASIS;
using NextGenSoftware.OASIS.API.Providers.AzureCosmosDBOASIS;
using NextGenSoftware.OASIS.API.Providers.BaseOASIS;
using NextGenSoftware.OASIS.API.Providers.BitcoinOASIS;
using NextGenSoftware.OASIS.API.Providers.BNBChainOASIS;
using NextGenSoftware.OASIS.API.Providers.CardanoOASIS;
using NextGenSoftware.OASIS.API.Providers.ChainLinkOASIS;
using NextGenSoftware.OASIS.API.Providers.CosmosBlockChainOASIS;
using NextGenSoftware.OASIS.API.Providers.EOSIOOASIS;
using NextGenSoftware.OASIS.API.Providers.EthereumOASIS;
using NextGenSoftware.OASIS.API.Providers.FantomOASIS;
using NextGenSoftware.OASIS.API.Providers.GoogleCloudOASIS;
using NextGenSoftware.OASIS.API.Providers.HashgraphOASIS;
using NextGenSoftware.OASIS.API.Providers.HoloOASIS;
using NextGenSoftware.OASIS.API.Providers.IPFSOASIS;
using NextGenSoftware.OASIS.API.Providers.LocalFileOASIS;
using NextGenSoftware.OASIS.API.Providers.MongoDBOASIS;
using NextGenSoftware.OASIS.API.Providers.Neo4jOASIS;
using NextGenSoftware.OASIS.API.Providers.OptimismOASIS;
using NextGenSoftware.OASIS.API.Providers.ArweaveOASIS;
using NextGenSoftware.OASIS.API.Providers.PinataOASIS;
using NextGenSoftware.OASIS.API.Providers.PolygonOASIS;
using NextGenSoftware.OASIS.API.Providers.RootstockOASIS;
using NextGenSoftware.OASIS.API.Providers.SEEDSOASIS;
using NextGenSoftware.OASIS.API.Providers.SOLANAOASIS;
using NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS;
using NextGenSoftware.OASIS.API.Providers.SuiOASIS;
using NextGenSoftware.OASIS.API.Providers.TelosOASIS;
using NextGenSoftware.OASIS.API.Providers.ThreeFoldOASIS;
using NextGenSoftware.OASIS.API.Providers.NEAROASIS;
using NextGenSoftware.OASIS.API.Providers.TRONOASIS; // TODO: Fix TRONOASIS build errors
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;
using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using System.Threading.Tasks;
//using NextGenSoftware.OASIS.API.Providers.ElrondOASIS;
//using NextGenSoftware.OASIS.API.Providers.PolkaDotOASIS;

namespace NextGenSoftware.OASIS.OASISBootLoader
{
    public static partial class OASISBootLoader
    {
        private static OASISResult<IOASISStorageProvider> RegisterProviderInternal(ProviderType providerType, string overrideConnectionString = null, bool forceRegister = false, string polkadotPublicHeaderConfiguration = null)
        {
            OASISResult<IOASISStorageProvider> result = new OASISResult<IOASISStorageProvider>();

            try
            {
                // If they wish to forceRegister then if it is already registered then unregister it first (when connectionstring changes for example).
                if (forceRegister && ProviderManager.Instance.IsProviderRegistered(providerType))
                    ProviderManager.Instance.UnRegisterProvider(providerType);

                if (RetiredProviders.IsRetired(providerType, out string retired))
                {
                    OASISErrorHandling.HandleError(ref result, retired);
                    return result;
                }

                if (!ProviderManager.Instance.IsProviderRegistered(providerType))
                {
                    if (!ProviderHosting.CanHost(OASISDNA, providerType.ToString(), out string unavailable))
                    {
                        OASISErrorHandling.HandleError(ref result, $"{providerType} is not available on this node because {unavailable}.");
                        return result;
                    }
                    overrideConnectionString ??= ProviderHosting.LocalAddressOf(OASISDNA, providerType.ToString());

                    switch (providerType)
                    {
                        case ProviderType.HoloOASIS:
                            {
                                HoloOASIS holoOASIS = new HoloOASIS(
                                            overrideConnectionString == null
                                                ? OASISDNA.OASIS.StorageProviders.HoloOASIS.LocalNodeURI
                                                : overrideConnectionString,
                                            OASISDNA, // Inject OASISDNA into constructor
                                            OASISDNA.OASIS.StorageProviders.HoloOASIS.HoloNetworkURI, 
                                            OASISDNA.OASIS.StorageProviders.HoloOASIS.UseLocalNode, 
                                            OASISDNA.OASIS.StorageProviders.HoloOASIS.UseHoloNetwork, 
                                            OASISDNA.OASIS.StorageProviders.HoloOASIS.HoloNETORMUseReflection);

                                holoOASIS.OnStorageProviderError += HoloOASIS_StorageProviderError;
                                result.Result = holoOASIS;
                            }
                            break;

                        case ProviderType.PocketBaseOASIS:
                            var pocketBaseUrl = OASISDNA?.OASIS?.StorageProviders?.PocketBaseOASIS?.ConnectionString;
                            if (!Uri.TryCreate(pocketBaseUrl, UriKind.Absolute, out var pocketBaseEndpoint) ||
                                (pocketBaseEndpoint.Scheme != Uri.UriSchemeHttps &&
                                 (pocketBaseEndpoint.Scheme != Uri.UriSchemeHttp || !pocketBaseEndpoint.IsLoopback)) ||
                                pocketBaseEndpoint.UserInfo.Length != 0 || pocketBaseEndpoint.Query.Length != 0 ||
                                pocketBaseEndpoint.Fragment.Length != 0)
                                throw new InvalidOperationException("PocketBase registration requires an HTTPS service URL or a loopback HTTP URL.");
                            if (overrideConnectionString != null && !string.Equals(overrideConnectionString, pocketBaseUrl, StringComparison.Ordinal))
                                throw new ArgumentException("PocketBase registration requires the configured service URL.", nameof(overrideConnectionString));
                            var pocketBaseEmail = Environment.GetEnvironmentVariable("OASIS_POCKETBASE_ADMIN_EMAIL");
                            var pocketBasePassword = Environment.GetEnvironmentVariable("OASIS_POCKETBASE_ADMIN_PASSWORD");
                            if (string.IsNullOrWhiteSpace(pocketBaseEmail) || string.IsNullOrWhiteSpace(pocketBasePassword))
                                throw new InvalidOperationException("PocketBase registration requires its administrator credentials in the process environment.");
                            result.Result = new API.Providers.PocketBaseOASIS.PocketBaseOASIS(
                                pocketBaseUrl, pocketBaseEmail, pocketBasePassword);
                            break;

                        case ProviderType.TursoOASIS:
                            var tursoUrl = OASISDNA?.OASIS?.StorageProviders?.TursoOASIS?.ConnectionString;
                            if (!Uri.TryCreate(tursoUrl, UriKind.Absolute, out var tursoEndpoint) ||
                                (tursoEndpoint.Scheme != Uri.UriSchemeHttps &&
                                 (tursoEndpoint.Scheme != Uri.UriSchemeHttp || !tursoEndpoint.IsLoopback)) ||
                                tursoEndpoint.UserInfo.Length != 0 || tursoEndpoint.Query.Length != 0 ||
                                tursoEndpoint.Fragment.Length != 0)
                                throw new InvalidOperationException("Turso registration requires an HTTPS service URL or a loopback HTTP URL.");
                            if (overrideConnectionString != null && !string.Equals(overrideConnectionString, tursoUrl, StringComparison.Ordinal))
                                throw new ArgumentException("Turso registration requires the configured service URL.", nameof(overrideConnectionString));
                            var tursoToken = Environment.GetEnvironmentVariable("OASIS_TURSO_AUTH_TOKEN");
                            if (string.IsNullOrWhiteSpace(tursoToken))
                                throw new InvalidOperationException("Turso registration requires an authentication token in the process environment.");
                            result.Result = new API.Providers.TursoOASIS.TursoOASIS(tursoUrl, tursoToken);
                            break;

                        case ProviderType.SQLServerDBOASIS:
                            result.Result = new API.Providers.SQLServerDBOASIS.SQLServerDBOASIS(
                                overrideConnectionString ?? OASISDNA?.OASIS?.StorageProviders?.SQLServerDBOASIS?.ConnectionString);
                            break;

                        case ProviderType.FirebaseOASIS:
                        {
                            var settings = OASISDNA.OASIS.StorageProviders.FirebaseOASIS;
                            if (settings == null || overrideConnectionString != null ||
                                !Uri.TryCreate(settings.ConnectionString, UriKind.Absolute, out var endpoint) ||
                                endpoint.Scheme != Uri.UriSchemeHttps || endpoint.UserInfo.Length != 0 ||
                                endpoint.AbsolutePath != "/" || endpoint.Query.Length != 0 || endpoint.Fragment.Length != 0 ||
                                string.IsNullOrWhiteSpace(settings.DatabaseAuthToken) == string.IsNullOrWhiteSpace(settings.BearerToken))
                                throw new InvalidOperationException("Firebase requires an explicit HTTPS database and one configured credential.");

                            var client = new System.Net.Http.HttpClient(new System.Net.Http.HttpClientHandler { AllowAutoRedirect = false });
                            if (!string.IsNullOrWhiteSpace(settings.BearerToken))
                                client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue(
                                    "Bearer", settings.BearerToken);
                            result.Result = new API.Providers.FirebaseOASIS.FirebaseOASIS(
                                endpoint.AbsoluteUri, settings.DatabaseAuthToken, client, settings.DatabaseNamespace)
                            {
                                IsVersionControlEnabled = settings.IsVersionControlEnabled
                            };
                            break;
                        }

                        case ProviderType.LitestreamOASIS:
                        {
                            var settings = OASISDNA.OASIS.StorageProviders.LitestreamOASIS;
                            if (settings == null || string.IsNullOrWhiteSpace(settings.DatabasePath) ||
                                !Path.IsPathFullyQualified(settings.DatabasePath) || overrideConnectionString != null)
                                throw new InvalidOperationException("Litestream requires an explicitly configured absolute database path.");
                            result.Result = new API.Providers.LitestreamOASIS.LitestreamOASIS(
                                Path.GetFullPath(settings.DatabasePath))
                            {
                                IsVersionControlEnabled = settings.IsVersionControlEnabled
                            };
                            break;
                        }

                        case ProviderType.RavenDBOASIS:
                        {
                            var settings = OASISDNA.OASIS.StorageProviders.RavenDBOASIS;
                            if (settings == null || overrideConnectionString != null ||
                                !Uri.TryCreate(settings.ConnectionString, UriKind.Absolute, out var endpoint) ||
                                endpoint.Scheme != Uri.UriSchemeHttps || endpoint.UserInfo.Length != 0 ||
                                endpoint.AbsolutePath != "/" || endpoint.Query.Length != 0 || endpoint.Fragment.Length != 0 ||
                                string.IsNullOrWhiteSpace(settings.DatabaseName) ||
                                !Path.IsPathFullyQualified(settings.ClientCertificatePath ?? string.Empty))
                                throw new InvalidOperationException("RavenDB requires an explicit HTTPS database and an absolute client certificate path.");

                            var certificate = System.Security.Cryptography.X509Certificates.X509CertificateLoader.LoadPkcs12FromFile(
                                settings.ClientCertificatePath, settings.ClientCertificatePassword,
                                System.Security.Cryptography.X509Certificates.X509KeyStorageFlags.EphemeralKeySet);
                            if (!certificate.HasPrivateKey)
                            {
                                certificate.Dispose();
                                throw new InvalidOperationException("The configured RavenDB certificate requires its private key.");
                            }
                            result.Result = new API.Providers.RavenDBOASIS.RavenDBOASIS(
                                new[] { endpoint.AbsoluteUri }, settings.DatabaseName, certificate)
                            {
                                IsVersionControlEnabled = settings.IsVersionControlEnabled,
                                UseConfiguredGateway = settings.UseConfiguredGateway
                            };
                            break;
                        }

                        case ProviderType.PostgreSQLOASIS:
                            var postgresConnection = overrideConnectionString ?? OASISDNA?.OASIS?.StorageProviders?.PostgreSQLOASIS?.ConnectionString;
                            if (string.IsNullOrWhiteSpace(postgresConnection))
                                throw new InvalidOperationException("PostgreSQL storage requires its configured connection string.");
                            result.Result = new API.Providers.PostgreSQLOASIS.PostgreSQLOASIS(postgresConnection);
                            break;

                        case ProviderType.UpstashOASIS:
                            var upstashOrigin = OASISDNA?.OASIS?.StorageProviders?.UpstashOASIS?.ConnectionString;
                            if (string.IsNullOrWhiteSpace(upstashOrigin))
                                throw new InvalidOperationException("Upstash storage requires its configured REST origin.");
                            if (overrideConnectionString != null && !string.Equals(overrideConnectionString, upstashOrigin, StringComparison.Ordinal))
                                throw new ArgumentException("Upstash credentials can only be used with the configured origin.", nameof(overrideConnectionString));
                            var upstashToken = Environment.GetEnvironmentVariable("OASIS_UPSTASH_REST_TOKEN");
                            if (string.IsNullOrWhiteSpace(upstashToken))
                                throw new InvalidOperationException("Upstash storage requires a REST token in the process environment.");
                            result.Result = new API.Providers.UpstashOASIS.UpstashOASIS(upstashOrigin, upstashToken);
                            break;

                        case ProviderType.SQLLiteDBOASIS:
                            {
                                //TODO: need to fix or re-write SQLLiteDBOASIS Provider ASAP!

                                SQLLiteDBOASIS SQLLiteDBOASIS = new SQLLiteDBOASIS(overrideConnectionString == null
                                    ? OASISDNA.OASIS.StorageProviders.SQLLiteDBOASIS.ConnectionString
                                    : overrideConnectionString);
                                SQLLiteDBOASIS.NativeImportConnectionString = OASISDNA.OASIS.StorageProviders.SQLLiteDBOASIS.NativeImportConnectionString;
                                SQLLiteDBOASIS.OnStorageProviderError += SQLLiteDBOASIS_StorageProviderError;
                                result.Result = SQLLiteDBOASIS;
                            }
                            break;

                        case ProviderType.OracleDBOASIS:
                            {
                                result.Result = OracleProviderFactory.Create(
                                    OASISDNA.OASIS.StorageProviders.OracleDBOASIS, overrideConnectionString);
                            }
                            break;

                        case ProviderType.AWSS3OASIS:
                            {
                                var settings = OASISDNA.OASIS.StorageProviders.AWSS3OASIS;
                                result.Result = settings?.PublicObjectMetadataOnly == true
                                    ? AwsS3ProviderFactory.CreatePublicMetadata(settings, overrideConnectionString)
                                    : AwsS3ProviderFactory.Create(settings, overrideConnectionString);
                            }
                            break;

                        case ProviderType.OracleObjectStorageOASIS:
                            {
                                result.Result = OracleObjectStorageProviderFactory.Create(
                                    OASISDNA.OASIS.StorageProviders.OracleObjectStorageOASIS, overrideConnectionString);
                            }
                            break;

                        case ProviderType.MongoDBOASIS:
                            {
                                MongoDBOASIS mongoOASIS =
                                    new MongoDBOASIS(
                                        overrideConnectionString == null
                                            ? OASISDNA.OASIS.StorageProviders.MongoDBOASIS.ConnectionString
                                            : overrideConnectionString, OASISDNA.OASIS.StorageProviders.MongoDBOASIS.DBName, OASISDNA);
                                mongoOASIS.NativeImportDatabaseName = OASISDNA.OASIS.StorageProviders.MongoDBOASIS.NativeImportDBName;
                                mongoOASIS.OnStorageProviderError += MongoOASIS_StorageProviderError;
                                result.Result = mongoOASIS;
                            }
                            break;

                        case ProviderType.SolanaOASIS:
                            {
                                SolanaOASIS solanaOasis = new(
                                    OASISDNA.OASIS.StorageProviders.SolanaOASIS.ConnectionString,
                                    OASISDNA.OASIS.StorageProviders.SolanaOASIS.PrivateKey,
                                    OASISDNA.OASIS.StorageProviders.SolanaOASIS.PublicKey)
                                {
                                    NativeImportPrograms = OASISDNA.OASIS.StorageProviders.SolanaOASIS.NativeImportPrograms
                                };
                                solanaOasis.OnStorageProviderError += SolanaOASIS_StorageProviderError;
                                result.Result = solanaOasis;
                            }
                            break;

                        case ProviderType.TONOASIS:
                            result.Result = new TONOASIS();
                            break;

                        case ProviderType.EOSIOOASIS:
                            {
                                var eosioProvider = new EOSIOOASIS(
                                    OASISDNA.OASIS.StorageProviders.EOSIOOASIS.ConnectionString,
                                    OASISDNA.OASIS.StorageProviders.EOSIOOASIS.AccountName,
                                    OASISDNA.OASIS.StorageProviders.EOSIOOASIS.ChainId,
                                    OASISDNA.OASIS.StorageProviders.EOSIOOASIS.AccountPrivateKey);
                                eosioProvider.OnStorageProviderError += EOSIOOASIS_StorageProviderError;
                                result.Result = eosioProvider;
                            }
                            break;

                        case ProviderType.TelosOASIS:
                            {
                                var telosProvider = new TelosOASIS(
                                    OASISDNA.OASIS.StorageProviders.EOSIOOASIS.ConnectionString,
                                    OASISDNA.OASIS.StorageProviders.EOSIOOASIS.AccountName,
                                    OASISDNA.OASIS.StorageProviders.EOSIOOASIS.ChainId,
                                    OASISDNA.OASIS.StorageProviders.EOSIOOASIS.AccountPrivateKey);
                                telosProvider.OnStorageProviderError += TelosOASIS_StorageProviderError;
                                result.Result = telosProvider;
                            }
                            break;

                        case ProviderType.SEEDSOASIS:
                            {
                                var seedsProvider = new SEEDSOASIS(new TelosOASIS(
                                    OASISDNA.OASIS.StorageProviders.TelosOASIS.RpcEndpoint ?? OASISDNA.OASIS.StorageProviders.TelosOASIS.ConnectionString,
                                    OASISDNA.OASIS.StorageProviders.TelosOASIS.AccountName,
                                    OASISDNA.OASIS.StorageProviders.TelosOASIS.ChainId,
                                    OASISDNA.OASIS.StorageProviders.TelosOASIS.AccountPrivateKey));
                                seedsProvider.OnStorageProviderError += SEEDSOASIS_StorageProviderError;
                                result.Result = seedsProvider;
                            }
                            break;

                        case ProviderType.Neo4jOASIS:
                            {
                                Neo4jOASIS Neo4jOASIS = Neo4jProviderFactory.Create(
                                    OASISDNA.OASIS.StorageProviders.Neo4jOASIS, overrideConnectionString);
                                Neo4jOASIS.OnStorageProviderError += Neo4jOASIS_StorageProviderError;
                                result.Result = Neo4jOASIS;
                            }
                            break;

                        case ProviderType.IPFSOASIS:
                            {
                                IPFSOASIS IPFSOASIS = null;

                                //Example of how to pass in OASISDNA if the Provider needs to update the DNA.
                                if (overrideConnectionString != null)
                                {
                                    OASISDNA overrideDNA = OASISDNA;
                                    overrideDNA.OASIS.StorageProviders.IPFSOASIS.ConnectionString = overrideConnectionString;
                                    IPFSOASIS = new IPFSOASIS(overrideDNA, OASISDNAPath)
                                        { EnableCqlCidKeySets = overrideDNA.OASIS.StorageProviders.IPFSOASIS.EnableCqlCidKeySets };
                                }
                                else
                                    IPFSOASIS = new IPFSOASIS(OASISDNA, OASISDNAPath)
                                        { EnableCqlCidKeySets = OASISDNA.OASIS.StorageProviders.IPFSOASIS.EnableCqlCidKeySets };

                                IPFSOASIS.OnStorageProviderError += IPFSOASIS_StorageProviderError;
                                result.Result = IPFSOASIS;
                            }
                            break;

                        case ProviderType.PinataOASIS:
                            {
                                PinataOASIS PinataOASIS = null;

                                //Example of how to pass in OASISDNA if the Provider needs to update the DNA.
                                if (overrideConnectionString != null)
                                {
                                    OASISDNA overrideDNA = OASISDNA;
                                    overrideDNA.OASIS.StorageProviders.PinataOASIS.ConnectionString = overrideConnectionString;
                                    PinataOASIS = new PinataOASIS(overrideDNA, OASISDNAPath);
                                }
                                else
                                    PinataOASIS = new PinataOASIS(OASISDNA, OASISDNAPath);

                                PinataOASIS.OnStorageProviderError += PinataOASIS_StorageProviderError;
                                result.Result = PinataOASIS;
                            }
                            break;

                        case ProviderType.ArweaveOASIS:
                            {
                                ArweaveOASIS ArweaveOASIS = null;

                                if (overrideConnectionString != null)
                                {
                                    OASISDNA overrideDNA = OASISDNA;
                                    overrideDNA.OASIS.StorageProviders.ArweaveOASIS.ConnectionString = overrideConnectionString;
                                    ArweaveOASIS = new ArweaveOASIS(overrideDNA, OASISDNAPath);
                                }
                                else
                                    ArweaveOASIS = new ArweaveOASIS(OASISDNA, OASISDNAPath);

                                ArweaveOASIS.OnStorageProviderError += ArweaveOASIS_StorageProviderError;
                                result.Result = ArweaveOASIS;
                            }
                            break;

                        case ProviderType.EthereumOASIS:
                            {
                                var ethereumProvider = EthereumProviderFactory.CreateForMode(OASISDNA.OASIS.StorageProviders.EthereumOASIS,OASISDNA.OASIS.HyperDriveMode,overrideConnectionString);
                                ethereumProvider.OnStorageProviderError += EthereumOASIS_StorageProviderError;
                                result.Result = ethereumProvider;
                            }
                            break;

                        case ProviderType.ArbitrumOASIS:
                            {
                                var ArbitrumOASIS = EvmProviderFactory.CreateArbitrum(
                                    OASISDNA.OASIS.StorageProviders.ArbitrumOASIS,OASISDNA.OASIS.HyperDriveMode,overrideConnectionString);
                                ArbitrumOASIS.OnStorageProviderError += ArbitrumOASIS_StorageProviderError;
                                result.Result = ArbitrumOASIS;
                            }
                            break;
                        case ProviderType.RootstockOASIS:
                            {
                                var RootstockOASIS = EvmProviderFactory.CreateRootstock(
                                    OASISDNA.OASIS.StorageProviders.RootstockOASIS,overrideConnectionString);
                                RootstockOASIS.OnStorageProviderError += RootstockOASIS_StorageProviderError;
                                result.Result = RootstockOASIS;
                            }
                            break;
                        case ProviderType.PolygonOASIS:
                            {
                                var PolygonOASIS = EvmProviderFactory.CreatePolygon(
                                    OASISDNA.OASIS.StorageProviders.PolygonOASIS,overrideConnectionString);
                                PolygonOASIS.OnStorageProviderError += PolygonOASIS_StorageProviderError;
                                result.Result = PolygonOASIS;
                            }
                            break;

                        case ProviderType.ThreeFoldOASIS:
                            {
                                var threeFoldProvider = new ThreeFoldOASIS(overrideConnectionString == null
                                    ? OASISDNA.OASIS.StorageProviders.ThreeFoldOASIS.ConnectionString
                                    : overrideConnectionString);
                                threeFoldProvider.OnStorageProviderError += ThreeFoldOASIS_StorageProviderError;
                                result.Result = threeFoldProvider;
                            }
                            break;

                        case ProviderType.LocalFileOASIS:
                            {
                                var settings = OASISDNA.OASIS.StorageProviders.LocalFileOASIS;
                                LocalFileOASIS localFileOASIS = new LocalFileOASIS(
                                    filePath: settings.FilePath, storageDirectory: settings.StorageDirectory);
                                localFileOASIS.OnStorageProviderError += LocalFileOASIS_StorageProviderError;
                                result.Result = localFileOASIS;
                            }
                            break;

                        case ProviderType.SupabaseOASIS:
                        {
                            var settings = OASISDNA.OASIS.StorageProviders.SupabaseOASIS
                                ?? throw new InvalidOperationException("Supabase storage settings are required.");
                            if (overrideConnectionString != null &&
                                !string.Equals(overrideConnectionString, settings.ConnectionString, StringComparison.Ordinal))
                                throw new ArgumentException("Supabase storage requires the configured endpoint.",
                                    nameof(overrideConnectionString));
                            result.Result = new API.Providers.SupabaseOASIS.SupabaseOASIS(
                                settings.ConnectionString, settings.ApiKey)
                            {
                                IsVersionControlEnabled = settings.IsVersionControlEnabled
                            };
                            break;
                        }

                        case ProviderType.DynamoDBOASIS:
                            result.Result = CloudProviderFactory.CreateDynamo(OASISDNA.OASIS.StorageProviders.DynamoDBOASIS, overrideConnectionString);
                            break;
                        case ProviderType.AWSOASIS:
                            result.Result = CloudProviderFactory.CreateAws(OASISDNA.OASIS.StorageProviders.AWSOASIS,overrideConnectionString);
                            break;
                        case ProviderType.SOLIDOASIS:
                            result.Result = SolidProviderFactory.Create(OASISDNA.OASIS.StorageProviders.SOLIDOASIS,overrideConnectionString);
                            break;
                        case ProviderType.ActivityPubOASIS:
                            result.Result = ActivityPubProviderConfiguration.Create(OASISDNA.OASIS.StorageProviders.ActivityPubOASIS,overrideConnectionString);
                            break;
                        case ProviderType.AzureStorageOASIS:
                            result.Result = CloudProviderFactory.CreateAzureStorage(OASISDNA.OASIS.StorageProviders.AzureStorageOASIS,overrideConnectionString);
                            break;
                        case ProviderType.AzureCosmosDBOASIS:
                        {
                            var settings = OASISDNA.OASIS.StorageProviders.AzureCosmosDBOASIS
                                ?? throw new InvalidOperationException("Azure Cosmos DB storage settings are required.");
                            if (overrideConnectionString != null &&
                                !string.Equals(overrideConnectionString, settings.ServiceEndpoint, StringComparison.Ordinal))
                                throw new ArgumentException("Azure Cosmos DB registration requires the configured service endpoint.",
                                    nameof(overrideConnectionString));

                            var provider = new AzureCosmosDBOASIS(
                                new Uri(settings.ServiceEndpoint),
                                settings.AuthKey,
                                settings.DBName,
                                ListHelper.ConvertToList(settings.CollectionNames))
                            {
                                IsVersionControlEnabled = settings.IsVersionControlEnabled,
                                NativeImportDatabaseName = settings.NativeImportDatabaseName,
                                NativeImportContainers = settings.NativeImportContainers
                            };
                            provider.OnStorageProviderError += AzureCosmosDBOASIS_StorageProviderError;
                            result.Result = provider;
                            break;
                        }

                        //case ProviderType.CardanoOASIS:
                        //    {
                        //        CardanoOASIS cardanoOASIS = new CardanoOASIS(
                        //            OASISDNA.OASIS.StorageProviders.CardanoOASIS.RpcEndpoint,
                        //            OASISDNA.OASIS.StorageProviders.CardanoOASIS.NetworkId);
                        //        result.Result = cardanoOASIS;
                        //    }
                        //    break;

                        case ProviderType.AlgorandOASIS:
                        {
                            var provider = CreateAlgorandProvider(OASISDNA?.OASIS?.StorageProviders?.AlgorandOASIS, overrideConnectionString);
                            provider.OnStorageProviderError += (_, error) => HandleProviderError("AlgorandOASIS", error);
                            result.Result = provider;
                            break;
                        }

                        case ProviderType.PolkadotOASIS:
                        {
                            if (polkadotPublicHeaderConfiguration != null)
                            {
                                var reader = NextGenSoftware.OASIS.API.Providers.PolkadotOASIS.PolkadotOASIS
                                    .CreatePublicHeaderReader(polkadotPublicHeaderConfiguration);
                                reader.OnStorageProviderError += (_, error) => HandleProviderError("PolkadotOASIS", error);
                                result.Result = reader;
                                break;
                            }
                            var settings = OASISDNA.OASIS.StorageProviders.PolkadotOASIS
                                ?? throw new InvalidOperationException("Polkadot storage settings are required.");
                            if (!System.Text.RegularExpressions.Regex.IsMatch(settings.GenesisHash ?? "", "^0x[0-9a-fA-F]{64}$"))
                                throw new InvalidOperationException("Polkadot storage requires the expected genesis hash.");
                            var storage = new NextGenSoftware.OASIS.API.Providers.PolkadotOASIS.PolkadotStorageConfiguration(
                                settings.StorageContractAccountId, settings.StorageCodeHash, settings.StorageOwnerAccountId);
                            var provider = new NextGenSoftware.OASIS.API.Providers.PolkadotOASIS.PolkadotOASIS(
                                overrideConnectionString ?? settings.RpcEndpoint, settings.GenesisHash,
                                settings.ChainPrivateKey, bridgePoolAddress: null, storage: storage);
                            provider.OnStorageProviderError += (_, error) => HandleProviderError("PolkadotOASIS", error);
                            result.Result = provider;
                        }
                        break;

                        case ProviderType.BNBChainOASIS:
                        {
                            var settings = OASISDNA.OASIS.StorageProviders.BNBChainOASIS
                                ?? throw new InvalidOperationException("BNB Smart Chain storage settings are required.");
                            var provider = new BNBChainOASIS(overrideConnectionString ?? settings.RpcEndpoint,
                                settings.ChainPrivateKey, settings.ContractAddress,
                                EvmProviderFactory.ParseChainId(settings.ChainId, "BNB Smart Chain"));
                            provider.OnStorageProviderError += (_, error) => HandleProviderError("BNBChainOASIS", error);
                            result.Result = provider;
                        }
                        break;

                        //case ProviderType.FantomOASIS:
                        //    {
                        //        FantomOASIS fantomOASIS = new FantomOASIS(
                        //            OASISDNA.OASIS.StorageProviders.FantomOASIS.RpcEndpoint,
                        //            OASISDNA.OASIS.StorageProviders.FantomOASIS.NetworkId,
                        //            OASISDNA.OASIS.StorageProviders.FantomOASIS.ChainId);
                        //        result.Result = fantomOASIS;
                        //    }
                        //    break;

                        //case ProviderType.OptimismOASIS:
                        //    {
                        //        OptimismOASIS optimismOASIS = new OptimismOASIS(
                        //            OASISDNA.OASIS.StorageProviders.OptimismOASIS.RpcEndpoint,
                        //            OASISDNA.OASIS.StorageProviders.OptimismOASIS.NetworkId,
                        //            OASISDNA.OASIS.StorageProviders.OptimismOASIS.ChainId);
                        //        result.Result = optimismOASIS;
                        //    }
                        //    break;

                        //case ProviderType.ChainLinkOASIS:
                        //    {
                        //        ChainLinkOASIS chainLinkOASIS = new ChainLinkOASIS(
                        //            OASISDNA.OASIS.StorageProviders.ChainLinkOASIS.RpcEndpoint,
                        //            OASISDNA.OASIS.StorageProviders.ChainLinkOASIS.NetworkId,
                        //            OASISDNA.OASIS.StorageProviders.ChainLinkOASIS.ChainId);
                        //        result.Result = chainLinkOASIS;
                        //    }
                        //    break;

                        //case ProviderType.ElrondOASIS:
                        //    {
                        //        ElrondOASIS elrondOASIS = new ElrondOASIS(
                        //            OASISDNA.OASIS.StorageProviders.ElrondOASIS.RpcEndpoint,
                        //            OASISDNA.OASIS.StorageProviders.ElrondOASIS.Network,
                        //            OASISDNA.OASIS.StorageProviders.ElrondOASIS.ChainId);
                        //        result.Result = elrondOASIS;
                        //    }
                        //    break;

                        case ProviderType.AptosOASIS:
                        {
                            var aptosProvider = new AptosOASIS(
                                OASISDNA.OASIS.StorageProviders.AptosOASIS.RpcEndpoint ?? "https://api.mainnet.aptoslabs.com/v1",
                                OASISDNA.OASIS.StorageProviders.AptosOASIS.Network ?? "mainnet",
                                OASISDNA.OASIS.StorageProviders.AptosOASIS.PrivateKey,
                                OASISDNA.OASIS.StorageProviders.AptosOASIS.ContractAddress ?? "0x1");
                            aptosProvider.OnStorageProviderError += AptosOASIS_StorageProviderError;
                            result.Result = aptosProvider;
                        }
                        break;

                        case ProviderType.TRONOASIS:
                        {
                            var settings = OASISDNA.OASIS.StorageProviders.TRONOASIS
                                ?? throw new InvalidOperationException("TRON storage settings are required.");
                            var rpcEndpoint = settings.RpcEndpoint ?? "https://api.trongrid.io";
                            if (overrideConnectionString != null &&
                                !string.Equals(overrideConnectionString, rpcEndpoint, StringComparison.Ordinal))
                                throw new ArgumentException("TRON registration requires the configured RPC endpoint and its matching gRPC settings.",
                                    nameof(overrideConnectionString));

                            var tronProvider = new TRONOASIS(
                                 rpcEndpoint,
                                 settings.Network ?? "mainnet",
                                 settings.ChainId ?? "728126428",
                                 fullNodeGrpcEndpoint: settings.FullNodeGrpcEndpoint,
                                 solidityNodeGrpcEndpoint: settings.SolidityNodeGrpcEndpoint,
                                 genesisBlockId: settings.GenesisBlockId,
                                 signingKeyEnvironmentVariable: settings.SigningKeyEnvironmentVariable,
                                 apiKeyEnvironmentVariable: settings.ApiKeyEnvironmentVariable,
                                 escrowContractAddress: settings.EscrowContractAddress,
                                 contractAddress: settings.ContractAddress,
                                 bridgePoolWalletAddress: settings.BridgePoolWalletAddress,
                                 storageContractAddress: settings.StorageContractAddress,
                                 storageOwnerAddress: settings.StorageOwnerAddress,
                                 storageSigningKeyEnvironmentVariable: settings.StorageSigningKeyEnvironmentVariable,
                                 storageEncryptionKeyEnvironmentVariable: settings.StorageEncryptionKeyEnvironmentVariable,
                                 contractFeeLimitSun: settings.ContractFeeLimitSun,
                                 idBoundEscrow: TronEscrowConfiguration.Create(settings.IdBoundTokenEscrow));
                            tronProvider.OnStorageProviderError += TRONOASIS_StorageProviderError;
                            result.Result = tronProvider;
                            break;
                        }

                        case ProviderType.HashgraphOASIS:
                        {
                            var settings = OASISDNA.OASIS.StorageProviders.HashgraphOASIS;
                            var signingKeyEnvironmentVariable = settings.StorageSigningKeyEnvironmentVariable;
                            var encryptionKeyEnvironmentVariable = settings.StorageEncryptionKeyEnvironmentVariable;
                            var storage = new HederaStorageConfiguration {
                                ContractId = settings.StorageContractId,
                                OperatorAccountId = settings.StorageOperatorAccountId,
                                SigningKeyType = settings.StorageSigningKeyType,
                                GasLimit = settings.StorageGasLimit,
                                MaxFeeTinybars = settings.StorageMaxFeeTinybars,
                                QueryPreparation = HederaQueryPreparationConfiguration.Create(settings.StorageQueryPreparation),
                                SigningKeyResolver = () => Environment.GetEnvironmentVariable(signingKeyEnvironmentVariable),
                                EncryptionKeyResolver = () => {
                                    var encoded = Environment.GetEnvironmentVariable(encryptionKeyEnvironmentVariable);
                                    if (string.IsNullOrWhiteSpace(encoded))
                                        throw new InvalidOperationException("Hedera storage encryption key environment variable is missing.");
                                    try { return Convert.FromBase64String(encoded); }
                                    catch (FormatException) {
                                        throw new InvalidOperationException("Hedera storage encryption key must be a base64-encoded 32-byte key.");
                                    }
                                }
                            };
                            var hashgraphProvider = new HashgraphOASIS(
                                OASISDNA.OASIS.StorageProviders.HashgraphOASIS.RpcEndpoint ?? "https://mainnet-public.mirrornode.hedera.com",
                                OASISDNA.OASIS.StorageProviders.HashgraphOASIS.Network ?? "mainnet",
                                OASISDNA.OASIS.StorageProviders.HashgraphOASIS.ChainId ?? "295",
                                consensusNodes: settings.ConsensusNodes, storageConfiguration: storage,
                                bridgePoolAccountId: settings.BridgePoolAccountId,
                                rawTransferAccountId: settings.RawTransferAccountId,
                                rawTransferSigningKey: () => string.IsNullOrWhiteSpace(settings.RawTransferSigningKeyEnvironmentVariable)
                                    ? null : Environment.GetEnvironmentVariable(settings.RawTransferSigningKeyEnvironmentVariable),
                                bridgePoolSigningKey: () => string.IsNullOrWhiteSpace(settings.BridgePoolSigningKeyEnvironmentVariable)
                                    ? null : Environment.GetEnvironmentVariable(settings.BridgePoolSigningKeyEnvironmentVariable),
                                nftEscrowContractId: settings.NftEscrowContractId,
                                nftEscrowRuntimeCodeHash: settings.NftEscrowRuntimeCodeHash,
                                nftEscrowGasLimit: settings.NftEscrowGasLimit,
                                nftEscrowMaxFeeTinybars: settings.NftEscrowMaxFeeTinybars,
                                tokenEscrowConfiguration: HederaEscrowConfiguration.Create(settings));
                            hashgraphProvider.OnStorageProviderError += HashgraphOASIS_StorageProviderError;
                            result.Result = hashgraphProvider;
                        }
                        break;

                        case ProviderType.AvalancheOASIS:
                        {
                            var avalancheProvider = EvmProviderFactory.CreateAvalanche(
                                OASISDNA.OASIS.StorageProviders.AvalancheOASIS,overrideConnectionString);
                            avalancheProvider.OnStorageProviderError += AvalancheOASIS_StorageProviderError;
                            result.Result = avalancheProvider;
                        }
                        break;

                        case ProviderType.CosmosBlockChainOASIS:
                        {
                            var cosmosProvider = CosmosProviderConfiguration.Create(OASISDNA.OASIS.StorageProviders.CosmosBlockChainOASIS);
                            cosmosProvider.OnStorageProviderError += CosmosBlockChainOASIS_StorageProviderError;
                            result.Result = cosmosProvider;
                        }
                        break;

                        case ProviderType.NEAROASIS:
                        {
                            var nearProvider = new NEAROASIS(
                                OASISDNA.OASIS.StorageProviders.NEAROASIS.RpcEndpoint ?? "https://rpc.mainnet.near.org",
                                OASISDNA.OASIS.StorageProviders.NEAROASIS.Network ?? "mainnet",
                                OASISDNA.OASIS.StorageProviders.NEAROASIS.ChainId ?? "mainnet",
                                OASISDNA.OASIS.StorageProviders.NEAROASIS.ContractAddress ?? "oasis.near",
                                OASISDNA.OASIS.StorageProviders.NEAROASIS.AccountId ?? "",
                                OASISDNA.OASIS.StorageProviders.NEAROASIS.PrivateKey ?? "");
                            nearProvider.OnStorageProviderError += NEAROASIS_StorageProviderError;
                            result.Result = nearProvider;
                            break;
                        }

                        case ProviderType.BaseOASIS:
                        {
                            var chainIdHex = OASISDNA.OASIS.StorageProviders.BaseOASIS.ChainId ?? "0x2105";
                            var chainId = chainIdHex.StartsWith("0x") 
                                ? BigInteger.Parse(chainIdHex.Substring(2), System.Globalization.NumberStyles.HexNumber)
                                : BigInteger.Parse(chainIdHex);
                            var baseProvider = new BaseOASIS(
                                OASISDNA.OASIS.StorageProviders.BaseOASIS.RpcEndpoint ?? "https://mainnet.base.org",
                                OASISDNA.OASIS.StorageProviders.BaseOASIS.ChainPrivateKey ?? "",
                                chainId,
                                OASISDNA.OASIS.StorageProviders.BaseOASIS.ContractAddress ?? "");
                            baseProvider.OnStorageProviderError += BaseOASIS_StorageProviderError;
                            result.Result = baseProvider;
                        }
                        break;

                        case ProviderType.SuiOASIS:
                        {
                            var suiProvider = SuiProviderConfiguration.Create(OASISDNA.OASIS.StorageProviders.SuiOASIS);
                            suiProvider.OnStorageProviderError += SuiOASIS_StorageProviderError;
                            result.Result = suiProvider;
                        }
                        break;

                        //case ProviderType.TelosOASIS:
                        //    {
                        //        TelosOASIS telosOASIS = new TelosOASIS(
                        //            OASISDNA.OASIS.StorageProviders.TelosOASIS.RpcEndpoint,
                        //            OASISDNA.OASIS.StorageProviders.TelosOASIS.Network,
                        //            OASISDNA.OASIS.StorageProviders.TelosOASIS.ChainId,
                        //            "");
                        //        result.Result = telosOASIS;
                        //    }
                        //    break;

                        case ProviderType.GoogleCloudOASIS:
                            {
                                var googleCloudOASIS = CloudProviderFactory.CreateGoogle(OASISDNA.OASIS.StorageProviders.GoogleCloudOASIS);
                                result.Result = googleCloudOASIS;
                            }
                            break;
                    }

                    if (result.Result != null)
                        ProviderManager.Instance.RegisterProvider(result.Result);
                }
                else
                    result.Result = (IOASISStorageProvider)ProviderManager.Instance.GetProvider(providerType);
            }
            catch (Exception e)
            {
                OASISErrorHandling.HandleError(ref result, $"Unknown Error Occured In OASISBootLoader In Method RegisterProviderInternal. Reason: {e}", e);
            }

            return result;
        }
    }
}
