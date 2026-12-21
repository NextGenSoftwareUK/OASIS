using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.OASISBootLoader;

namespace NextGenSoftware.OASIS.API.Providers.EthereumOASIS.IntegrationTests;

internal static class EvmCqlDemoProviders
{
    // Compile/link the actual BootLoader factory so acceptance proves the V2
    // shipping selection, rather than a separately constructed legacy provider.
    internal static OASISStorageProviderBase CreateArbitrum(string rpc, string key, string contract)
    {
        var provider = EvmProviderFactory.CreateArbitrum(new ArbitrumOASISProviderSettings
        {
            ConnectionString = rpc,
            ChainPrivateKey = key,
            ContractAddress = contract,
            ChainId = 31338,
            IsVersionControlEnabled = false
        }, HyperDriveModes.V2, null!);
        Assert.IsInstanceOfType(provider, typeof(NextGenSoftware.OASIS.API.Providers.ArbitrumOASIS.ArbitrumOASIS_Web3Core));
        return (OASISStorageProviderBase)provider;
    }

    internal static OASISStorageProviderBase CreateAvalanche(string rpc, string key, string contract)
    {
        var provider = EvmProviderFactory.CreateAvalanche(new AvalancheOASISProviderSettings
        {
            RpcEndpoint = rpc, ChainPrivateKey = key, ContractAddress = contract, ChainId = "31338"
        }, null!);
        Assert.IsInstanceOfType(provider, typeof(NextGenSoftware.OASIS.API.Providers.AvalancheOASIS.AvalancheOASIS));
        return (OASISStorageProviderBase)provider;
    }

    internal static OASISStorageProviderBase CreateRootstock(string rpc, string key, string contract)
    {
        var provider = EvmProviderFactory.CreateRootstock(new RootstockOASISProviderSettings
        {
            ConnectionString = rpc, ChainPrivateKey = key, ContractAddress = contract, ChainId = 31338
        }, null!);
        Assert.IsInstanceOfType(provider, typeof(NextGenSoftware.OASIS.API.Providers.RootstockOASIS.RootstockOASIS));
        return (OASISStorageProviderBase)provider;
    }

    // Same constructor call the BootLoader registration uses for BaseOASIS.
    internal static OASISStorageProviderBase CreateBase(string rpc, string key, string contract)
        => new NextGenSoftware.OASIS.API.Providers.BaseOASIS.BaseOASIS(rpc, key, new System.Numerics.BigInteger(31338), contract);
}
