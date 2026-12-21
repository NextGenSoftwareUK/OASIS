using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Newtonsoft.Json.Linq;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Helpers;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Controllers
{
    [ApiController]
    [Route("api/gifts")]
    public class GiftsController : OASISControllerBase
    {
        public GiftsController()
        {
        }

        /// <summary>
        /// Get all gifts for the current avatar
        /// </summary>
        /// <returns>List of gifts</returns>
        [Authorize]
        [HttpGet("my-gifts")]
        public Task<OASISResult<List<Gift>>> GetMyGifts() =>
            GiftsManager.Instance.GetAllGiftsAsync(AvatarId);

        /// <summary>Get the total and unopened gifts for the current avatar.</summary>
        [Authorize]
        [HttpGet("my-gifts/summary")]
        public Task<OASISResult<GiftSummary>> GetMyGiftSummary() =>
            GiftsManager.Instance.GetGiftSummaryAsync(AvatarId);

        /// <summary>
        /// Send a gift to another avatar
        /// </summary>
        /// <param name="toAvatarId">Recipient avatar ID</param>
        /// <param name="giftType">Type of gift</param>
        /// <param name="message">Optional message</param>
        /// <param name="metadata">Optional metadata</param>
        /// <returns>Sent gift details</returns>
        [Authorize]
        [HttpPost("send-gift/{toAvatarId}")]
        //public async Task<OASISResult<Gift>> SendGift(Guid toAvatarId, [FromBody] GiftType giftType, [FromBody] string message = null, [FromBody] Dictionary<string, object> metadata = null)
        public async Task<OASISResult<Gift>> SendGift(Guid toAvatarId, GiftType giftType, string message = null, Dictionary<string, object> metadata = null)
        {
            // Gifts are persisted with Newtonsoft.Json. Preserve values bound by the MVC input formatter.
            var normalizedMetadata = metadata?.ToDictionary(pair => pair.Key,
                pair => pair.Value is JsonElement element ? JToken.Parse(element.GetRawText()) : pair.Value);
            return await GiftsManager.Instance.SendGiftAsync(Avatar.Id, toAvatarId, giftType, message, normalizedMetadata);
        }

        /// <summary>
        /// Receive a gift
        /// </summary>
        /// <param name="giftId">Gift ID</param>
        /// <returns>Success status</returns>
        [Authorize]
        [HttpPost("receive-gift/{giftId}")]
        public async Task<OASISResult<bool>> ReceiveGift(Guid giftId)
        {
            return await GiftsManager.Instance.ReceiveGiftAsync(Avatar.Id, giftId);
        }

        /// <summary>
        /// Open a received gift
        /// </summary>
        /// <param name="giftId">Gift ID</param>
        /// <returns>Success status</returns>
        [Authorize]
        [HttpPost("open-gift/{giftId}")]
        public async Task<OASISResult<bool>> OpenGift(Guid giftId)
        {
            return await GiftsManager.Instance.OpenGiftAsync(Avatar.Id, giftId);
        }

        /// <summary>
        /// Get gift history for the current avatar
        /// </summary>
        /// <param name="limit">Number of transactions to return</param>
        /// <param name="offset">Number of transactions to skip</param>
        /// <returns>Gift transaction history</returns>
        [Authorize]
        [HttpGet("history")]
        public Task<OASISResult<List<GiftTransaction>>> GetGiftHistory([FromQuery] int limit = 50, [FromQuery] int offset = 0) =>
            GiftsManager.Instance.GetGiftHistoryAsync(AvatarId, limit, offset);

        /// <summary>Get gift statistics for the current avatar.</summary>
        [Authorize]
        [HttpGet("stats")]
        public Task<OASISResult<Dictionary<string, object>>> GetGiftStats() =>
            GiftsManager.Instance.GetGiftStatsAsync(AvatarId);
    }
}
