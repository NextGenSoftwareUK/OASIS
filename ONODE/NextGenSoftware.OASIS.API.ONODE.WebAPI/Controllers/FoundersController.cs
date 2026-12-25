using System;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Helpers;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Founders;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Controllers
{
    public sealed record FounderSaleRequest(string OrderId, string MintAddress, string Tier, string Network);
    public sealed record FounderWalletProofRequest(string Address, string Signature);
    public sealed record FounderClaimRequest(string MintAddress);

    /// <summary>Founders holdings. Every operation is refused while MintLimits.Founders.Enabled is off.</summary>
    [Route("api/founders")]
    [ApiController]
    public class FoundersController : OASISControllerBase
    {
        private readonly FounderHoldings holdings;

        public FoundersController(FounderHoldings holdings) => this.holdings = holdings;

        private static FounderGrantsConfig Settings =>
            OASISBootLoader.OASISBootLoader.OASISDNA?.OASIS?.SubscriptionConfig?.MintLimits?.Founders;

        /// <summary>The Founders shop records an NFT it sold. Server to server only, with the shop's key.</summary>
        [HttpPost("sales")]
        public async Task<OASISResult<bool>> RecordSale([FromBody] FounderSaleRequest request)
        {
            var settings = Settings;
            string configured = settings?.ShopKey;
            string given = Request.Headers["X-OASIS-Shop-Key"].ToString();
            // Hashes are compared in fixed time, so neither the key's length nor a matching prefix shows.
            if (settings?.Enabled != true || string.IsNullOrEmpty(configured) || Encoding.UTF8.GetByteCount(configured) < 32
                || !CryptographicOperations.FixedTimeEquals(SHA256.HashData(Encoding.UTF8.GetBytes(given)), SHA256.HashData(Encoding.UTF8.GetBytes(configured))))
                return Refused<bool>(StatusCodes.Status401Unauthorized, "The Founders shop credential is required.");

            if (request == null || TierOf(request.Tier) is not { } tier)
                return Refused<bool>(StatusCodes.Status400BadRequest, "orderId, mintAddress, tier (genesis, core or supporter) and network are required.");

            var recorded = await holdings.RecordSaleAsync(request.OrderId, request.MintAddress, tier, request.Network);
            // 400 tells the shop this sale is wrong; 503 that our storage failed and it should send it again.
            if (recorded.IsError && Response != null)
                Response.StatusCode = recorded.ErrorCode == FounderHoldings.SaleRefusedCode
                    ? StatusCodes.Status400BadRequest : StatusCodes.Status503ServiceUnavailable;
            return recorded;
        }

        /// <summary>The Founders shop's tier keys.</summary>
        private static FounderTier? TierOf(string key) => key switch
        {
            "genesis" => FounderTier.Genesis, "core" => FounderTier.CoreBuilder, "supporter" => FounderTier.EarlySupporter, _ => null
        };

        /// <summary>A message for the wallet to sign.</summary>
        [Authorize]
        [HttpPost("wallet-challenge")]
        public async Task<OASISResult<string>> Challenge() =>
            Settings?.Enabled == true ? Answer(await holdings.ChallengeAsync(AvatarId)) : Off<string>();

        /// <summary>The wallet's signature (base64) of the challenge.</summary>
        [Authorize]
        [HttpPost("wallet-proof")]
        public async Task<OASISResult<bool>> ProveWallet([FromBody] FounderWalletProofRequest request) =>
            Settings?.Enabled == true ? Answer(await holdings.ProveWalletAsync(AvatarId, request?.Address, request?.Signature)) : Off<bool>();

        /// <summary>Claim a Founders NFT that a proven wallet owns.</summary>
        [Authorize]
        [HttpPost("claim")]
        public async Task<OASISResult<string>> Claim([FromBody] FounderClaimRequest request)
        {
            if (Settings?.Enabled != true)
                return Off<string>();
            var claimed = await holdings.ClaimAsync(AvatarId, request?.MintAddress);
            return claimed.IsError
                ? Refused<string>(StatusCodes.Status403Forbidden, claimed.Message)
                : new OASISResult<string>(claimed.Result.ToString());
        }

        private OASISResult<T> Off<T>() => Refused<T>(StatusCodes.Status503ServiceUnavailable, "Founders allowances are switched off on this server.");

        private OASISResult<T> Answer<T>(OASISResult<T> result)
        {
            if (result.IsError && Response != null)
                Response.StatusCode = StatusCodes.Status400BadRequest;
            return result;
        }

        private OASISResult<T> Refused<T>(int status, string message)
        {
            if (Response != null)
                Response.StatusCode = status;
            return new OASISResult<T> { IsError = true, ErrorCount = 1, Message = message };
        }
    }
}
