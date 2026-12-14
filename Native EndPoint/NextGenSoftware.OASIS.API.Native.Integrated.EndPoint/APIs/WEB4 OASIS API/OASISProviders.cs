using System.Threading.Tasks;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Providers.ActivityPubOASIS;
using NextGenSoftware.OASIS.API.Providers.EOSIOOASIS;
using NextGenSoftware.OASIS.API.Providers.ThreeFoldOASIS;
using NextGenSoftware.OASIS.API.Providers.EthereumOASIS;
using NextGenSoftware.OASIS.API.Providers.HoloOASIS;
using NextGenSoftware.OASIS.API.Providers.IPFSOASIS;
using NextGenSoftware.OASIS.API.Providers.MongoDBOASIS;
using NextGenSoftware.OASIS.API.Providers.SEEDSOASIS;
using NextGenSoftware.OASIS.API.Providers.TelosOASIS;
using NextGenSoftware.OASIS.API.Providers.SOLANAOASIS;
using NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS;
using NextGenSoftware.OASIS.API.Providers.Neo4jOASIS;
using NextGenSoftware.OASIS.API.Core.Exceptions;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Providers.ArbitrumOASIS;
using NextGenSoftware.OASIS.API.Providers.RootstockOASIS;
using NextGenSoftware.OASIS.API.Providers.PolygonOASIS;

namespace NextGenSoftware.OASIS.API.Native.EndPoint
{
    public class OASISProviders
    {
        EthereumOASIS _ethereum;
        ArbitrumOASIS _arbitrum;
        RootstockOASIS _rootstock;
        PolygonOASIS _polygon;
        SolanaOASIS _solana;
        EOSIOOASIS _EOSIO;
        TelosOASIS _telos;
        SEEDSOASIS _SEEDS;
        IPFSOASIS _IPFS;
        HoloOASIS _holochain;
        MongoDBOASIS _mongoDB;
        Neo4jOASIS _neo4j;
        SQLLiteDBOASIS _sqlLiteDb;
        ThreeFoldOASIS _threeFold;
        ActivityPubOASIS _activityPub;
        OASISDNA _OASISDNA;

        public SEEDSOASIS SEEDS
        {
            get
            {
                if (_SEEDS == null)
                {
                    if (ProviderManager.Instance.IsProviderRegistered(ProviderType.SEEDSOASIS))
                        _SEEDS = (SEEDSOASIS)ProviderManager.Instance.GetStorageProvider(ProviderType.SEEDSOASIS);
                    else
                    {
                        // We could re-use the TelosOASIS Provider but it could have a different connection string to SEEDSOASIS so they need to be seperate.
                        // TODO: The only other way is to share it and have to keep disconnecting and re-connecting with the different connections (SEEDS or EOSIO may even work with any EOSIO node end point? NEED TO TEST... if so then we can use the commented out line below).
                        //_SEEDS = new SEEDSOASIS(Telos); 
                        _SEEDS = new SEEDSOASIS(new TelosOASIS(
                            _OASISDNA.OASIS.StorageProviders.EOSIOOASIS.ConnectionString,
                            _OASISDNA.OASIS.StorageProviders.EOSIOOASIS.AccountName,
                            _OASISDNA.OASIS.StorageProviders.EOSIOOASIS.ChainId,
                            _OASISDNA.OASIS.StorageProviders.EOSIOOASIS.AccountPrivateKey
                            ));
                        ProviderManager.Instance.RegisterProvider(_SEEDS);
                    }
                }

                return _SEEDS;
            }
        }

        public IPFSOASIS IPFS
        {
            get
            {
                return Resolve(ref _IPFS, ProviderType.IPFSOASIS);
            }
        }

        public EOSIOOASIS EOSIO
        {
            get
            {
                return Resolve(ref _EOSIO, ProviderType.EOSIOOASIS);
            }
        }

        public SolanaOASIS Solana
        {
            get
            {
                return Resolve(ref _solana, ProviderType.SolanaOASIS);
            }
        }

        public EthereumOASIS Ethereum
        {
            get
            {
                return Resolve(ref _ethereum, ProviderType.EthereumOASIS);
            }
        }

        public ArbitrumOASIS Arbitrum
        {
            get
            {
                return Resolve(ref _arbitrum, ProviderType.ArbitrumOASIS);
            }
        }

        public PolygonOASIS Polygon
        {
            get
            {
                return Resolve(ref _polygon, ProviderType.PolygonOASIS);
            }
        }

        public RootstockOASIS Rootstock
        {
            get
            {
                return Resolve(ref _rootstock, ProviderType.RootstockOASIS);
            }
        }

        public TelosOASIS Telos
        {
            get
            {
                return Resolve(ref _telos, ProviderType.TelosOASIS);
            }
        }

        public HoloOASIS Holochain
        {
            get
            {
                return Resolve(ref _holochain, ProviderType.HoloOASIS);
            }
        }

        public MongoDBOASIS MongoDB
        {
            get
            {
                return Resolve(ref _mongoDB, ProviderType.MongoDBOASIS);
            }
        }

        public Neo4jOASIS Neo4j
        {
            get
            {
                return Resolve(ref _neo4j, ProviderType.Neo4jOASIS);
            }
        }

        public SQLLiteDBOASIS SQLLiteDB
        {
            get
            {
                return Resolve(ref _sqlLiteDb, ProviderType.SQLLiteDBOASIS);
            }
        }

        public ThreeFoldOASIS ThreeFold
        {
            get
            {
                return Resolve(ref _threeFold, ProviderType.ThreeFoldOASIS);
            }
        }

        public ActivityPubOASIS ActivityPub
        {
            get
            {
                return Resolve(ref _activityPub, ProviderType.ActivityPubOASIS);
            }
        }

        /// <summary>
        /// Returns the typed provider, registering it with the boot loader the first time it is read. The result is
        /// available on that first read; a provider that cannot be registered is an error the caller sees, never a null.
        /// </summary>
        private static T Resolve<T>(ref T field, ProviderType providerType) where T : class, IOASISStorageProvider
        {
            if (field != null)
                return field;

            IOASISStorageProvider provider = ProviderManager.Instance.IsProviderRegistered(providerType)
                ? ProviderManager.Instance.GetStorageProvider(providerType)
                : null;

            if (provider == null)
            {
                OASISResult<IOASISStorageProvider> registered = OASISBootLoader.OASISBootLoader.RegisterProvider(providerType);

                if (registered == null || registered.IsError || registered.Result == null)
                    throw new OASISException($"Error Occured In OASISProviders registering {providerType}. Reason: {registered?.Message}");

                provider = registered.Result;
            }

            field = provider as T ?? throw new OASISException($"The registered {providerType} provider is a {provider.GetType().Name}, not a {typeof(T).Name}.");
            return field;
        }

        public OASISProviders(OASISDNA OASISDNA)
        {
            _OASISDNA = OASISDNA;
        }
    }
}