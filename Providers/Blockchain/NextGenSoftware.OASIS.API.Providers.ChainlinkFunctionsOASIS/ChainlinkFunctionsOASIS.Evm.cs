using System;
using System.Numerics;
using NextGenSoftware.OASIS.API.Providers.Web3CoreOASIS;

namespace NextGenSoftware.OASIS.API.Providers.ChainlinkFunctionsOASIS
{
    public partial class ChainlinkFunctionsOASIS
    {
        private Web3CoreOASISBaseProvider _evm;

        // Callers (and the provider manager) read this instance's flag, so it must follow the shared EVM client.
        private async System.Threading.Tasks.Task<NextGenSoftware.OASIS.Common.OASISResult<bool>> EvmLifecycleAsync(System.Threading.Tasks.Task<NextGenSoftware.OASIS.Common.OASISResult<bool>> operation)
        {
            var result = await operation;
            IsProviderActivated = _evm.IsProviderActivated;
            return result;
        }

        /// <summary>
        /// Stores OASIS records on an EVM chain reached through this service's JSON-RPC endpoint, using the shared Web3Core
        /// implementation and the OASIS storage contract (signed transactions), as Base, Ronin and the other EVM providers do.
        /// Call before ActivateProviderAsync. Without it the provider keeps its read-only behaviour.
        /// </summary>
        public ChainlinkFunctionsOASIS ConfigureEvm(string rpcUrl, string chainPrivateKey, string storageContractAddress, BigInteger chainId)
        {
            if (string.IsNullOrWhiteSpace(rpcUrl) || string.IsNullOrWhiteSpace(chainPrivateKey) || string.IsNullOrWhiteSpace(storageContractAddress) || chainId <= 0)
                throw new ArgumentException("An RPC URL, signing key, storage contract address and chain id are required.");
            _evm = new Web3CoreOASISBaseProvider(rpcUrl, chainPrivateKey, storageContractAddress, chainId) { ProviderName = ProviderName, ProviderType = ProviderType };
            return this;
        }
    }
}
