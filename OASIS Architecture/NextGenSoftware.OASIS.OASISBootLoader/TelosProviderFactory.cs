using System;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.Providers.SEEDSOASIS;
using NextGenSoftware.OASIS.API.Providers.TelosOASIS;

namespace NextGenSoftware.OASIS.OASISBootLoader;

/// <summary>
/// Builds the Telos provider, and SEEDS (which runs on Telos), from the Telos DNA block only. Telos is a separate
/// chain from EOSIO, with its own endpoint, chain id and account, so nothing here reads the EOSIO block.
/// Constructor and configuration only: nothing is activated and no node is contacted.
/// </summary>
internal static class TelosProviderFactory
{
    internal static TelosOASIS CreateTelos(TelosOASISProviderSettings settings, string overrideConnectionString = null)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return new TelosOASIS(HostOf(settings, overrideConnectionString), settings.AccountName, settings.ChainId, settings.AccountPrivateKey);
    }

    internal static SEEDSOASIS CreateSeeds(TelosOASISProviderSettings telosSettings, string overrideConnectionString = null) =>
        new SEEDSOASIS(CreateTelos(telosSettings, overrideConnectionString));

    /// <summary>The node to use: an explicit override, else the Telos RPC endpoint, else the block's connection string.</summary>
    internal static string HostOf(TelosOASISProviderSettings settings, string overrideConnectionString)
    {
        if (!string.IsNullOrWhiteSpace(overrideConnectionString))
            return overrideConnectionString;

        return string.IsNullOrWhiteSpace(settings.RpcEndpoint) ? settings.ConnectionString : settings.RpcEndpoint;
    }
}
