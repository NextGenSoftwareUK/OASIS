using System;
using Microsoft.Extensions.Logging;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services
{
    /// <summary>
    /// Registers the chains WEB4 mints NFTs on, without activating them. Under HyperDrive V2 the only providers boot
    /// registers are the storage ones named in OASISHyperDriveConfig, and a chain must not be a storage target for
    /// account data, so it is registered here instead. The NFT managers activate it on first use.
    /// </summary>
    public static class NftChainProviderRegistration
    {
        public static void Register(OASISDNA dna, ILogger logger)
        {
            var solana = dna?.OASIS?.StorageProviders?.SolanaOASIS;

            if (solana != null && !string.IsNullOrWhiteSpace(solana.ConnectionString)
                && !string.IsNullOrWhiteSpace(solana.PrivateKey) && !string.IsNullOrWhiteSpace(solana.PublicKey))
                Register(ProviderType.SolanaOASIS, logger);
        }

        private static void Register(ProviderType type, ILogger logger)
        {
            if (ProviderManager.Instance.IsProviderRegistered(type))
            {
                logger.LogInformation("{Provider} was already registered at start-up.", type);
                return;
            }

            bool registered;
            try
            {
                var result = OASISBootLoader.OASISBootLoader.RegisterProvider(type, activateProviderIfOASISProviderBootTypeIsHot: false);
                registered = result != null && !result.IsError && result.Result != null;
            }
            catch (Exception)
            {
                registered = false;
            }

            // The reason is left out on purpose: it can repeat what is configured for the provider.
            if (registered)
                logger.LogInformation("{Provider} registered at start-up.", type);
            else
                logger.LogError("{Provider} could not be registered, so minting on it will be refused. Check its settings on this server.", type);
        }
    }
}
