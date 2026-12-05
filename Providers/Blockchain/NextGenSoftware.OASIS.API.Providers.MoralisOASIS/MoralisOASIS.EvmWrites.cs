using System;
using System.Numerics;
using System.Threading.Tasks;
using Nethereum.ABI.FunctionEncoding.Attributes;
using Nethereum.Contracts;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Requests;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Responses;
using NextGenSoftware.OASIS.API.Core.Objects.Wallets.Response;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.MoralisOASIS
{
    /// <summary>
    /// Moralis is an indexer (read API); NFT writes go to the EVM chain it indexes, through the RPC endpoint in <see cref="RpcUrl"/>
    /// (for example a Moralis RPC node URL), signed locally with the owner's key.
    /// </summary>
    public partial class MoralisOASIS
    {
        /// <summary>EVM JSON-RPC endpoint for NFT writes (Moralis RPC node or any node of the indexed chain).</summary>
        public string RpcUrl { get; set; }

        [Function("safeTransferFrom")]
        private sealed class SafeTransferFromFunction : FunctionMessage
        {
            [Parameter("address", "from", 1)] public string From { get; set; }
            [Parameter("address", "to", 2)] public string To { get; set; }
            [Parameter("uint256", "tokenId", 3)] public BigInteger TokenId { get; set; }
        }

        [Function("burn")]
        private sealed class BurnFunction : FunctionMessage
        {
            [Parameter("uint256", "tokenId", 1)] public BigInteger TokenId { get; set; }
        }

        private async Task<OASISResult<IWeb3NFTTransactionResponse>> SendErc721Async(ISendWeb3NFTRequest request)
        {
            var result = new OASISResult<IWeb3NFTTransactionResponse>();
            try
            {
                string contract = string.IsNullOrWhiteSpace(request?.TokenAddress) ? request?.FromNFTTokenAddress : request.TokenAddress;
                if (request == null || string.IsNullOrWhiteSpace(contract) || string.IsNullOrWhiteSpace(request.ToWalletAddress) || !BigInteger.TryParse(request.TokenId, out var tokenId))
                { OASISErrorHandling.HandleError(ref result, "TokenAddress, ToWalletAddress and a numeric TokenId are required."); return result; }
                var (web3, from, error) = await SignerAsync(request.OwnerPrivateKey, request.FromWalletAddress);
                if (error != null) { OASISErrorHandling.HandleError(ref result, error); return result; }
                var receipt = await web3.Eth.GetContractTransactionHandler<SafeTransferFromFunction>()
                    .SendRequestAndWaitForReceiptAsync(contract, new SafeTransferFromFunction { From = from, To = request.ToWalletAddress, TokenId = tokenId });
                return Mined(result, receipt);
            }
            catch (Exception ex) { OASISErrorHandling.HandleError(ref result, $"Error sending NFT: {ex.Message}", ex); return result; }
        }

        private async Task<OASISResult<IWeb3NFTTransactionResponse>> BurnErc721Async(IBurnWeb3NFTRequest request)
        {
            var result = new OASISResult<IWeb3NFTTransactionResponse>();
            try
            {
                if (request == null || string.IsNullOrWhiteSpace(request.NFTTokenAddress) || !BigInteger.TryParse(request.TokenId, out var tokenId))
                { OASISErrorHandling.HandleError(ref result, "NFTTokenAddress and a numeric TokenId are required."); return result; }
                var (web3, _, error) = await SignerAsync(request.OwnerPrivateKey, null);
                if (error != null) { OASISErrorHandling.HandleError(ref result, error); return result; }
                var receipt = await web3.Eth.GetContractTransactionHandler<BurnFunction>()
                    .SendRequestAndWaitForReceiptAsync(request.NFTTokenAddress, new BurnFunction { TokenId = tokenId });
                return Mined(result, receipt);
            }
            catch (Exception ex) { OASISErrorHandling.HandleError(ref result, $"Error burning NFT: {ex.Message}", ex); return result; }
        }

        private async Task<(Nethereum.Web3.Web3 web3, string from, string error)> SignerAsync(string privateKey, string expectedFrom)
        {
            if (string.IsNullOrWhiteSpace(RpcUrl)) return (null, null, "Set MoralisOASIS.RpcUrl to the EVM RPC endpoint for NFT writes.");
            if (string.IsNullOrWhiteSpace(privateKey)) return (null, null, "OwnerPrivateKey is required.");
            var chainId = (await new Nethereum.Web3.Web3(RpcUrl).Eth.ChainId.SendRequestAsync()).Value;
            var account = new Nethereum.Web3.Accounts.Account(privateKey, chainId);
            if (!string.IsNullOrWhiteSpace(expectedFrom) && !string.Equals(expectedFrom, account.Address, StringComparison.OrdinalIgnoreCase))
                return (null, null, "FromWalletAddress does not match OwnerPrivateKey.");
            return (new Nethereum.Web3.Web3(account, RpcUrl), account.Address, null);
        }

        private static OASISResult<IWeb3NFTTransactionResponse> Mined(OASISResult<IWeb3NFTTransactionResponse> result, Nethereum.RPC.Eth.DTOs.TransactionReceipt receipt)
        {
            if (receipt.Status?.Value != 1) { OASISErrorHandling.HandleError(ref result, $"Transaction {receipt.TransactionHash} reverted."); return result; }
            result.Result = new Web3NFTTransactionResponse { TransactionResult = receipt.TransactionHash, SendNFTTransactionResult = receipt.TransactionHash };
            result.Message = $"Mined in block {receipt.BlockNumber.Value}.";
            return result;
        }
    }
}
