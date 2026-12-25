using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Objects.NFT.Request;
using NextGenSoftware.OASIS.API.Core.Objects.NFT.Requests;
using NextGenSoftware.OASIS.API.Providers.SOLANAOASIS.Entities.DTOs.Requests;
using NextGenSoftware.OASIS.API.Providers.SOLANAOASIS.Entities.DTOs.Responses;
using NextGenSoftware.OASIS.API.Providers.SOLANAOASIS.Infrastructure.Services.Solana;
using NextGenSoftware.OASIS.Common;
using Solnet.Metaplex;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class SolanaController : OASISControllerBase
    {
        private readonly ISolanaService _solanaService;

        public SolanaController(ISolanaService solanaService)
        {
            _solanaService = solanaService;
        }

        /// <summary>
        /// Mint NFT (non-fungible token)
        /// </summary>
        /// <param name="request">Mint Public Key Account, and Mint Decimals for Mint NFT</param>
        /// <returns>Mint NFT Transaction Hash</returns>
        [HttpPost]
        [Route("Mint")]
        [NextGenSoftware.OASIS.API.ONODE.WebAPI.Security.NftMint]
        public async Task<OASISResult<MintNftResult>> MintNft([FromBody] MintWeb3NFTRequest request)
        {
            if (request == null)
                return new OASISResult<MintNftResult> { IsError = true, Message = "The request body is required. Please provide a valid Mint Web3 NFT request (e.g. Mint Public Key, Mint Decimals)." };
            string refusal = await NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription.NftMintPermission
                .RefuseSolanaMintAsync(AvatarId, request.CollectionPublicKey);
            if (refusal != null)
                return new OASISResult<MintNftResult> { IsError = true, Message = refusal };
            return await new NextGenSoftware.OASIS.API.ONODE.Core.Managers.NFTManager(AvatarId).CountDirectMintAsync(() => _solanaService.MintNftAsync(request));
        }

        /// <summary>
        /// Handles a transaction between accounts with a specific Lampposts size
        /// </summary>
        /// <param name="request">FromAccount(Public Key) and ToAccount(Public Key)
        /// between which the transaction will be carried out</param>
        /// <returns>Send Transaction Hash</returns>
        [HttpPost]
        [Route("Send")]
        [NextGenSoftware.OASIS.API.ONODE.WebAPI.Security.ServerPaidChainWrite(Refusal = "Sending from this server's wallet needs a Wizard account.")]
        public async Task<OASISResult<SendTransactionResult>> SendTransaction([FromBody] SendTransactionRequest request)
        {
            if (request == null)
                return new OASISResult<SendTransactionResult> { IsError = true, Message = "The request body is required. Please provide a valid request with FromAccount and ToAccount (public keys)." };
            return await _solanaService.SendTransaction(request);
        }
    }
}