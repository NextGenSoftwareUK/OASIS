using System.Reflection;
using System.Security.Cryptography;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.Providers.SEEDSOASIS;
using NextGenSoftware.OASIS.API.Providers.TelosOASIS;
using Xunit;

namespace NextGenSoftware.OASIS.OASISBootLoader.UnitTests;

/// <summary>Telos and SEEDS (which runs on Telos) are built from the Telos DNA block, never from the EOSIO block.
/// Registration only constructs the providers, so nothing here contacts a node.</summary>
[Collection("BootLoader registration state")]
public sealed class TelosRegistrationTests
{
    private const string EosioHost = "http://127.0.0.1:9/eosio-fixture";
    private const string EosioChain = "eosio-fixture-chain";
    private const string EosioAccount = "eosiofixture";
    private const string TelosRpc = "http://127.0.0.1:9/telos-rpc-fixture";
    private const string TelosConnection = "http://127.0.0.1:9/telos-connection-fixture";
    private const string TelosChain = "telos-fixture-chain";
    private const string TelosAccount = "telosfixture";

    [Fact]
    public void TelosIsBuiltFromTheTelosBlock()
    {
        var eosioKey = ThrowawayKey();
        var telosKey = ThrowawayKey();

        var telos = Register<TelosOASIS>(ProviderType.TelosOASIS, Dna(eosioKey, telosKey, TelosRpc));

        var client = telos.EOSIOOASIS;
        Assert.Equal(TelosRpc, client.HostURI);
        Assert.Equal(TelosChain, client.EOSChainId);
        Assert.Equal(TelosAccount, client.EOSAccountName);
        Assert.True(client.EOSAccountPk == telosKey, "Telos must sign with the Telos account key from its own block.");
        Assert.False(client.EOSAccountPk == eosioKey, "Telos must never hold the EOSIO signing key.");
    }

    [Fact]
    public void TelosUsesItsConnectionStringWhenNoRpcEndpointIsSet()
    {
        var telos = Register<TelosOASIS>(ProviderType.TelosOASIS, Dna(ThrowawayKey(), ThrowawayKey(), rpcEndpoint: ""));

        Assert.Equal(TelosConnection, telos.EOSIOOASIS.HostURI);
        Assert.Equal(TelosChain, telos.EOSIOOASIS.EOSChainId);
    }

    [Fact]
    public void TelosWithNoAccountHoldsNoServerKey()
    {
        // Every shipped DNA leaves the Telos account and key empty: user operations sign with the sender's key.
        var dna = Dna(ThrowawayKey(), telosKey: null, TelosRpc);
        dna.OASIS.StorageProviders.TelosOASIS.AccountName = null;

        var telos = Register<TelosOASIS>(ProviderType.TelosOASIS, dna);

        Assert.True(string.IsNullOrEmpty(telos.EOSIOOASIS.EOSAccountPk), "Telos must not pick up a key from another block.");
        Assert.True(string.IsNullOrEmpty(telos.EOSIOOASIS.EOSAccountName));
        Assert.Equal(TelosRpc, telos.EOSIOOASIS.HostURI);
    }

    [Fact]
    public void SeedsIsBuiltFromTheTelosBlock()
    {
        var eosioKey = ThrowawayKey();
        var telosKey = ThrowawayKey();

        var seeds = Register<SEEDSOASIS>(ProviderType.SEEDSOASIS, Dna(eosioKey, telosKey, TelosRpc));

        var telos = SeedsTelos(seeds);
        Assert.Equal(TelosRpc, telos.EOSIOOASIS.HostURI);
        Assert.Equal(TelosChain, telos.EOSIOOASIS.EOSChainId);
        Assert.Equal(TelosAccount, telos.EOSIOOASIS.EOSAccountName);
        Assert.False(telos.EOSIOOASIS.EOSAccountPk == eosioKey, "SEEDS must never hold the EOSIO signing key.");
    }

    [Fact]
    public void SeedsUsesTheTelosConnectionStringWhenNoRpcEndpointIsSet()
    {
        var seeds = Register<SEEDSOASIS>(ProviderType.SEEDSOASIS, Dna(ThrowawayKey(), ThrowawayKey(), rpcEndpoint: ""));

        var telos = SeedsTelos(seeds);
        Assert.Equal(TelosConnection, telos.EOSIOOASIS.HostURI);
        Assert.Equal(TelosChain, telos.EOSIOOASIS.EOSChainId);
    }

    private static T Register<T>(ProviderType providerType, OASISDNA dna) where T : class
    {
        var previous = OASISBootLoader.OASISDNA;
        try
        {
            OASISBootLoader.OASISDNA = dna;
            var result = OASISBootLoader.RegisterProviderInternal(providerType, forceRegister: true);
            Assert.False(result.IsError, result.Message);
            return Assert.IsType<T>(result.Result);
        }
        finally
        {
            if (ProviderManager.Instance.IsProviderRegistered(providerType))
                ProviderManager.Instance.UnRegisterProvider(providerType);
            OASISBootLoader.OASISDNA = previous;
        }
    }

    private static TelosOASIS SeedsTelos(SEEDSOASIS seeds)
    {
        var property = typeof(SEEDSOASIS).GetProperty("TelosOASIS", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        Assert.NotNull(property);
        return Assert.IsType<TelosOASIS>(property!.GetValue(seeds));
    }

    private static OASISDNA Dna(string eosioKey, string? telosKey, string rpcEndpoint) => new()
    {
        OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS
        {
            StorageProviders = new StorageProviderSettings
            {
                EOSIOOASIS = new EOSIOASISProviderSettings
                {
                    ConnectionString = EosioHost, ChainId = EosioChain, AccountName = EosioAccount, AccountPrivateKey = eosioKey
                },
                TelosOASIS = new TelosOASISProviderSettings
                {
                    RpcEndpoint = rpcEndpoint, ConnectionString = TelosConnection, ChainId = TelosChain,
                    AccountName = TelosAccount, AccountPrivateKey = telosKey
                },
                SEEDSOASIS = new SEEDSOASISProviderSettings { ConnectionString = TelosConnection }
            }
        }
    };

    /// <summary>A random value standing in for a signing key; it is compared, never printed.</summary>
    private static string ThrowawayKey() => Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
}
