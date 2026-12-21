using System;
using System.Numerics;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Providers.Web3CoreOASIS;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.BittensorOASIS
{
    public partial class BittensorOASIS
    {
        private Web3CoreOASISBaseProvider _evm;

        // Callers (and the provider manager) read this instance's flag, so it must follow the shared EVM client.
        private async Task<OASISResult<bool>> EvmLifecycleAsync(Task<OASISResult<bool>> operation)
        {
            var result = await operation;
            IsProviderActivated = _evm.IsProviderActivated;
            return result;
        }

        /// <summary>
        /// Stores OASIS records on an EVM chain (including the Subtensor EVM), using the shared Web3Core implementation and the OASIS storage contract
        /// (signed transactions), as Base, Ronin and the other EVM providers do. This service holds no records of its own,
        /// so without this call the storage members return an error. Call before ActivateProviderAsync.
        /// </summary>
        public BittensorOASIS ConfigureEvm(string rpcUrl, string chainPrivateKey, string storageContractAddress, BigInteger chainId)
        {
            if (string.IsNullOrWhiteSpace(rpcUrl) || string.IsNullOrWhiteSpace(chainPrivateKey) || string.IsNullOrWhiteSpace(storageContractAddress) || chainId <= 0)
                throw new ArgumentException("An RPC URL, signing key, storage contract address and chain id are required.");
            _evm = new Web3CoreOASISBaseProvider(rpcUrl, chainPrivateKey, storageContractAddress, chainId) { ProviderName = ProviderName, ProviderType = ProviderType };
            return this;
        }
    }
}
