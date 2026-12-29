using Microsoft.AspNetCore.Cors;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;
using NextGenSoftware.OASIS.API.Core.Interfaces.Avatar;
using NextGenSoftware.OASIS.API.Core.Managers;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Helpers;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Controllers
{
    /// <summary>
    /// Karma management endpoints for tracking and managing user karma points, achievements, and spiritual growth.
    /// Supports karma weighting, positive/negative karma tracking, and spiritual development metrics.
    /// </summary>
    [Route("api/karma")]
    [ApiController]
    [EnableCors()]
    public class KarmaController : OASISControllerBase
    {
        /// <summary>
        /// Returns the authoritative minimum karma required for every avatar level.
        /// Key: level, value: minimum total karma required.
        /// </summary>
        [Authorize]
        [HttpGet("get-level-thresholds")]
        [ProducesResponseType(typeof(OASISResult<Dictionary<int, long>>), StatusCodes.Status200OK)]
        public OASISResult<Dictionary<int, long>> GetLevelThresholds()
        {
            return new OASISResult<Dictionary<int, long>>
            {
                Result = new Dictionary<int, long>(LevelManager.LevelLookup),
                Message = "Karma level thresholds retrieved successfully."
            };
        }

        /// <summary>Lists the configured karma rewards and penalties for named actions.</summary>
        [Authorize]
        [HttpGet("weightings")]
        public OASISResult<Dictionary<string, int>> GetWeightings()
        {
            var weightings = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var type in Enum.GetValues<KarmaTypePositive>())
            {
                int weight = KarmaManager.GetKarmaForType(type);
                if (type != KarmaTypePositive.Other && weight > 0)
                    weightings[type.ToString()] = weight;
            }

            foreach (var type in Enum.GetValues<KarmaTypeNegative>())
            {
                int weight = KarmaManager.GetKarmaForType(type);
                if (type != KarmaTypeNegative.Other && weight > 0)
                    weightings[type.ToString()] = -weight;
            }

            return new(weightings);
        }

        /// <summary>
        /// Get karma weighting for a given positive karma category.
        /// </summary>
        /// <param name="karmaType">The positive karma type to get weighting for.</param>
        /// <returns>OASIS result containing the karma weighting value.</returns>
        /// <response code="200">Karma weighting retrieved successfully</response>
        /// <response code="400">Invalid karma type provided</response>
        [HttpGet("get-positive-karma-weighting/{karmaType}")]
        [ProducesResponseType(typeof(OASISResult<int>), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(OASISResult<string>), StatusCodes.Status400BadRequest)]
        public OASISResult<int> GetPositiveKarmaWeighting(KarmaTypePositive karmaType) =>
            new(KarmaManager.GetKarmaForType(karmaType));

        /// <summary>
        /// Get karma weighting for a given positive karma category with specific provider.
        /// </summary>
        /// <param name="karmaType">The positive karma type to get weighting for.</param>
        /// <param name="providerType">The OASIS provider type to use for the operation.</param>
        /// <param name="setGlobally">Whether to set this provider globally for all future requests.</param>
        /// <returns>OASIS result containing the karma weighting value.</returns>
        /// <response code="200">Karma weighting retrieved successfully</response>
        /// <response code="400">Invalid karma type or provider type provided</response>
        [HttpGet("get-positive-karma-weighting/{karmaType}/{providerType}/{setGlobally}")]
        [ProducesResponseType(typeof(OASISResult<int>), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(OASISResult<string>), StatusCodes.Status400BadRequest)]
        public OASISResult<int> GetPositiveKarmaWeighting(KarmaTypePositive karmaType, ProviderType providerType, bool setGlobally = false)
        {
            GetAndActivateProvider(providerType, setGlobally);
            return GetPositiveKarmaWeighting(karmaType);
        }

        /// <summary>
        /// Get karma weighting for a given negative karma category.
        /// </summary>
        /// <param name="karmaType">The negative karma type to get weighting for.</param>
        /// <returns>OASIS result containing the karma weighting value.</returns>
        /// <response code="200">Karma weighting retrieved successfully</response>
        /// <response code="400">Invalid karma type provided</response>
        [HttpGet("get-negative-karma-weighting/{karmaType}")]
        [ProducesResponseType(typeof(OASISResult<int>), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(OASISResult<string>), StatusCodes.Status400BadRequest)]
        public OASISResult<int> GetNegativeKarmaWeighting(KarmaTypeNegative karmaType) =>
            new(KarmaManager.GetKarmaForType(karmaType));

        /// <summary>
        /// Get karma weighting for a given negative karma cateogey.
        /// </summary>
        /// <param name="karmaType"></param>
        /// <param name="providerType">Pass in the provider you wish to use.</param>
        /// <param name="setGlobally"> Set this to false for this provider to be used only for this request or true for it to be used for all future requests too.</param>
        /// <returns></returns>
        [HttpGet("get-negative-karma-weighting/{karmaType}/{providerType}/{setGlobally}")]
        public OASISResult<int> GetNegativeKarmaWeighting(KarmaTypeNegative karmaType, ProviderType providerType, bool setGlobally = false)
        {
            GetAndActivateProvider(providerType, setGlobally);
            return GetNegativeKarmaWeighting(karmaType);
        }

        /// <summary>
        /// Get's the karma for a given avatar.
        /// </summary>
        /// <param name="avatarId"></param>
        /// <param name="providerType">Pass in the provider you wish to use.</param>
        /// <param name="setGlobally"> Set this to false for this provider to be used only for this request or true for it to be used for all future requests too.</param>
        /// <returns></returns>
        [Authorize]
        [HttpGet("get-karma-for-avatar/{avatarId}")]
        public async Task<OASISResult<long>> GetKarmaForAvatar(Guid avatarId)
        {
            if (await KarmaRequestRules.IsHiddenFromAsync(avatarId, AvatarId, Avatar?.AvatarType?.Value == AvatarType.Wizard, Program.SettingsManager.GetPrivacySettingsAsync))
                return new OASISResult<long> { IsError = true, Message = "This avatar keeps their karma private." };
            try
            {
                OASISResult<long> result = null;
                try
                {
                    result = await KarmaManager.Instance.GetKarmaAsync(avatarId);
                }
                catch
                {
                    // If real data unavailable, use test data
                }

                // Return test data if setting is enabled and result is null, has error, or result is 0
                if (UseTestDataWhenLiveDataNotAvailable && (result == null || result.IsError))
                {
                    return new OASISResult<long>
                    {
                        Result = 1000,
                        IsError = false,
                        Message = "Karma retrieved successfully (using test data)"
                    };
                }

                return result;
            }
            catch (Exception ex)
            {
                // Return test data if setting is enabled, otherwise return error
                if (UseTestDataWhenLiveDataNotAvailable)
                {
                    return new OASISResult<long>
                    {
                        Result = 1000,
                        IsError = false,
                        Message = "Karma retrieved successfully (using test data)"
                    };
                }
                return new OASISResult<long>
                {
                    IsError = true,
                    Message = $"Error retrieving karma: {ex.Message}",
                    Exception = ex
                };
            }
        }

        /// <summary>
        /// Get's the karma for a given avatar. Pass in the provider you wish to use. Set the setglobally flag to false for this provider to be used only for this request or true for it to be used for all future requests too.
        /// </summary>
        /// <param name="avatarId"></param>
        /// <param name="providerType">Pass in the provider you wish to use.</param>
        /// <param name="setGlobally"> Set this to false for this provider to be used only for this request or true for it to be used for all future requests too.</param>
        /// <returns></returns>
        [HttpGet("get-karma-for-avatar/{avatarId}/{providerType}/{setGlobally}")]
        public async Task<OASISResult<long>> GetKarmaForAvatar(Guid avatarId, ProviderType providerType, bool setGlobally = false)
        {
            GetAndActivateProvider(providerType, setGlobally);
            return await GetKarmaForAvatar(avatarId);
        }

        /// <summary>
        /// Get's the karma akashic records for a given avatar.
        /// </summary>
        /// <param name="avatarId"></param>
        /// <returns></returns>
        [Authorize]
        [HttpGet("get-karma-akashic-records-for-avatar/{avatarId}")]
        public OASISResult<IEnumerable<IKarmaAkashicRecord>> GetKarmaAkashicRecordsForAvatar(Guid avatarId, int? limit = null, int offset = 0)
        {
            if (avatarId != AvatarId && Avatar?.AvatarType?.Value != AvatarType.Wizard)
                return new OASISResult<IEnumerable<IKarmaAkashicRecord>>() { IsError = true, Message = "Unauthorized. You can only access your own karma records." };
            OASISResult<IAvatarDetail> avatarResult = Program.AvatarManager.LoadAvatarDetail(avatarId);

            if (!avatarResult.IsError && avatarResult.Result != null)
                return new OASISResult<IEnumerable<IKarmaAkashicRecord>>(KarmaRequestRules.Page(avatarResult.Result.KarmaAkashicRecords, limit, offset));
            else
                return new OASISResult<IEnumerable<IKarmaAkashicRecord>>() { IsError = true, Message = $"Error loading avatar detail. Reason: {avatarResult.Message}" };
        }

        /// <summary>
        /// Get's the karma akashic records for a given avatar. Pass in the provider you wish to use. Set the setglobally flag to false for this provider to be used only for this request or true for it to be used for all future requests too.
        /// </summary>
        /// <param name="avatarId"></param>
        /// <param name="providerType">Pass in the provider you wish to use.</param>
        /// <param name="setGlobally"> Set this to false for this provider to be used only for this request or true for it to be used for all future requests too.</param>
        /// <returns></returns>+
        [HttpGet("get-karma-akashic-records-for-avatar/{avatarId}/{providerType}/{setGlobally}")]
        public OASISResult<IEnumerable<IKarmaAkashicRecord>> GetKarmaAkashicRecordsForAvatar(Guid avatarId, ProviderType providerType, bool setGlobally = false, int? limit = null, int offset = 0)
        {
            GetAndActivateProvider(providerType, setGlobally);
            return GetKarmaAkashicRecordsForAvatar(avatarId, limit, offset);
        }

        /// <summary>
        /// Get's a paged activity feed for an avatar, newest first.
        /// </summary>
        /// <remarks>
        /// The feed is projected from the avatar's Karma Akashic Records, which already
        /// serve as the OASIS activity log -- there is no separate event store to read.
        /// Each record is flattened into an <see cref="ActivityFeedEntry"/> so clients do
        /// not have to unpack the <c>EnumValue&lt;T&gt;</c> wrappers on the raw record.
        /// A balance transaction whose record is missing is included, so the feed is complete.
        /// </remarks>
        /// <param name="avatarId">Avatar to load the feed for. Defaults to the signed-in avatar.</param>
        /// <param name="limit">Maximum entries to return. Clamped to 1-200.</param>
        /// <param name="offset">Number of entries to skip, for paging.</param>
        /// <returns>OASIS result containing the activity feed entries, newest first.</returns>
        /// <response code="200">Activity feed retrieved successfully</response>
        /// <response code="400">Error loading the avatar or its records</response>
        [Authorize]
        [HttpGet("activity")]
        public async Task<OASISResult<IEnumerable<ActivityFeedEntry>>> GetActivityFeed([FromQuery] Guid? avatarId = null, [FromQuery] int limit = 50, [FromQuery] int offset = 0)
        {
            // Clamp paging so a caller cannot ask for the whole history in one go.
            if (limit < 1) limit = 1;
            if (limit > 200) limit = 200;
            if (offset < 0) offset = 0;

            Guid targetAvatarId = avatarId ?? AvatarId;

            if (targetAvatarId != AvatarId && Avatar?.AvatarType?.Value != AvatarType.Wizard)
                return new OASISResult<IEnumerable<ActivityFeedEntry>> { IsError = true, Message = "Unauthorized. You can only access your own activity feed." };

            if (targetAvatarId == Guid.Empty)
                return new OASISResult<IEnumerable<ActivityFeedEntry>>
                {
                    IsError = true,
                    Message = "No avatar to load a feed for. Pass ?avatarId= or call this as a signed-in avatar."
                };

            OASISResult<List<KarmaActivity>> activity = await KarmaManager.Instance.GetKarmaActivityAsync(targetAvatarId, limit, offset);

            if (activity.IsError || activity.Result == null)
                return new OASISResult<IEnumerable<ActivityFeedEntry>> { IsError = true, Message = activity.Message };

            return new OASISResult<IEnumerable<ActivityFeedEntry>>(activity.Result.Select(ToActivityFeedEntry).ToList())
            {
                IsWarning = activity.IsWarning,
                Message = activity.Message
            };
        }

        /// <summary>
        /// Flattens a Karma Akashic Record into a feed entry, unwrapping its EnumValue fields.
        /// </summary>
        private static ActivityFeedEntry ToActivityFeedEntry(KarmaActivity activity)
        {
            IKarmaAkashicRecord record = activity.Record;
            bool isPositive = record.KarmaEarntOrLost?.Value == KarmaEarntOrLost.Earnt;

            // A record carries either a positive or a negative karma type, never both.
            string activityType = isPositive
                ? record.KarmaTypePositive?.Name
                : record.KarmaTypeNegative?.Name;

            return new ActivityFeedEntry
            {
                AvatarId = record.AvatarId,
                Date = record.Date,
                ActivityType = activityType,
                SourceTitle = record.KarmaSourceTitle,
                SourceDescription = record.KarmaSourceDesc,
                SourceType = record.KarmaSource?.Name,
                Karma = record.Karma,
                TotalKarma = record.TotalKarma,
                IsPositive = isPositive,
                Provider = record.Provider?.Name,
                WebLink = record.WebLink,
                TransactionId = activity.TransactionId,
                RelatedEntityId = activity.RelatedEntityId
            };
        }

        /// <summary>
        /// Allows people to vote what they feel should be the weighting for a given positive karma category.
        /// </summary>
        /// <param name="karmaType"></param>
        /// <param name="weighting"></param>
        /// <returns></returns>
        [Authorize]
        [HttpPost("vote-for-positive-karma-weighting/{karmaType}/{weighting}")]
        public OASISResult<bool> VoteForPositiveKarmaWeighting(KarmaTypePositive karmaType, int weighting)
        {
            return KarmaWeightingGovernanceUnavailable();
        }

        /// <summary>
        /// Allows people to vote what they feel should be the weighting for a given positive karma category. Pass in the provider you wish to use. Set the setglobally flag to false for this provider to be used only for this request or true for it to be used for all future requests too.
        /// </summary>
        /// <param name="karmaType"></param>
        /// <param name="weighting"></param>
        /// <param name="providerType"></param>
        /// <param name="setGlobally"></param>
        /// <returns></returns>
        [Authorize]
        [HttpPost("vote-for-positive-karma-weighting/{karmaType}/{weighting}/{providerType}/{setGlobally}")]
        public OASISResult<bool> VoteForPositiveKarmaWeighting(KarmaTypePositive karmaType, int weighting, ProviderType providerType, bool setGlobally = false)
        {
            GetAndActivateProvider(providerType, setGlobally);
            return VoteForPositiveKarmaWeighting(karmaType, weighting);
        }

        /// <summary>
        /// Allows people to vote what they feel should be the weighting for a given negative karma category.
        /// </summary>
        /// <param name="karmaType"></param>
        /// <param name="weighting"></param>
        /// <returns></returns>
        [Authorize]
        [HttpPost("vote-for-negative-karma-weighting/{karmaType}/{weighting}")]
        public OASISResult<bool> VoteForNegativeKarmaWeighting(KarmaTypeNegative karmaType, int weighting)
        {
            return KarmaWeightingGovernanceUnavailable();
        }

        /// <summary>
        /// Allows people to vote what they feel should be the weighting for a given negative karma category. Pass in the provider you wish to use. Set the setglobally flag to false for this provider to be used only for this request or true for it to be used for all future requests too.
        /// </summary>
        /// <param name="karmaType"></param>
        /// <param name="weighting"></param>
        /// <param name="providerType"></param>
        /// <param name="setGlobally"></param>
        /// <returns></returns>
        [Authorize]
        [HttpPost("vote-for-negative-karma-weighting/{karmaType}/{weighting}/{providerType}/{setGlobally}")]
        public OASISResult<bool> VoteForNegativeKarmaWeighting(KarmaTypeNegative karmaType, int weighting, ProviderType providerType, bool setGlobally = false)
        {
            GetAndActivateProvider(providerType, setGlobally);
            return VoteForNegativeKarmaWeighting(karmaType, weighting);
        }

        /// <summary>
        /// Set's the weighting for a given positive karma category.
        /// </summary>
        /// <param name="karmaType"></param>
        /// <param name="weighting"></param>
        /// <returns></returns>
        [Authorize(AvatarType.Wizard)]
        [HttpPost("set-positive-karma-weighting/{karmaType}/{weighting}")]
        public OASISResult<bool> SetPositiveKarmaWeighting(KarmaTypePositive karmaType, int weighting)
        {
            return KarmaWeightingGovernanceUnavailable();
        }

        /// <summary>
        /// Set's the weighting for a given positive karma category. Pass in the provider you wish to use. Set the setglobally flag to false for this provider to be used only for this request or true for it to be used for all future requests too.
        /// </summary>
        /// <param name="karmaType"></param>
        /// <param name="weighting"></param>
        /// <param name="providerType"></param>
        /// <param name="setGlobally"></param>
        /// <returns></returns>
        [Authorize(AvatarType.Wizard)]
        [HttpPost("set-positive-karma-weighting/{karmaType}/{weighting}/{providerType}/{setGlobally}")]
        public OASISResult<bool> SetPositiveKarmaWeighting(KarmaTypePositive karmaType, int weighting, ProviderType providerType, bool setGlobally = false)
        {
            GetAndActivateProvider(providerType, setGlobally);
            return SetPositiveKarmaWeighting(karmaType, weighting);
        }

        /// <summary>
        /// Set's the weighting for a given negative karma category.
        /// </summary>
        /// <param name="karmaType"></param>
        /// <param name="weighting"></param>
        /// <returns></returns>
        [Authorize(AvatarType.Wizard)]
        [HttpPost("set-negative-karma-weighting/{karmaType}/{weighting}")]
        public OASISResult<bool> SetNegativeKarmaWeighting(KarmaTypeNegative karmaType, int weighting)
        {
            return KarmaWeightingGovernanceUnavailable();
        }

        /// <summary>
        /// Set's the weighting for a given positive karma category. Pass in the provider you wish to use. Set the setglobally flag to false for this provider to be used only for this request or true for it to be used for all future requests too.
        /// </summary>
        /// <param name="karmaType"></param>
        /// <param name="weighting"></param>
        /// <param name="providerType"></param>
        /// <param name="setGlobally"></param>
        /// <returns></returns>
        [Authorize(AvatarType.Wizard)]
        [HttpPost("set-negative-karma-weighting/{karmaType}/{weighting}/{providerType}/{setGlobally}")]
        public OASISResult<bool> SetNegativeKarmaWeighting(KarmaTypeNegative karmaType, int weighting, ProviderType providerType, bool setGlobally = false)
        {
            GetAndActivateProvider(providerType, setGlobally);
            return SetNegativeKarmaWeighting(karmaType, weighting);
        }

        private static OASISResult<bool> KarmaWeightingGovernanceUnavailable() => new()
        {
            IsError = true,
            ErrorCode = "KARMA_WEIGHTING_GOVERNANCE_NOT_AVAILABLE",
            Result = false,
            Message = "Karma weighting changes require a versioned hosted governance policy and are not available in this runtime."
        };

        /// <summary>Claim a walking batch or nature interval for the signed-in avatar. Reuse the operation ID on retries.</summary>
        [Authorize]
        [HttpPost("outdoor-activity/{activity}/{operationId}")]
        public async Task<OASISResult<KarmaAkashicRecord>> CreditOutdoorActivity(string activity, Guid operationId)
        {
            if (operationId == Guid.Empty || (activity != nameof(KarmaTypePositive.Walking100Steps) &&
                activity != nameof(KarmaTypePositive.SpendingTimeInNature)))
                return new() { IsError = true, Message = "Invalid outdoor activity." };
            var actor = Avatar.Id;
            var gardens = (Services.Gardens.GardenService)HttpContext.RequestServices.GetService(typeof(Services.Gardens.GardenService));
            return await gardens.WithOutdoorCreditLease(actor, HttpContext.RequestAborted,
                () => new OASISResult<KarmaAkashicRecord> { IsError = true, Message = "Another reward is being saved. Retry this activity." },
                () => KarmaManager.Instance.CreditOutdoorActivityAsync(actor, operationId, Enum.Parse<KarmaTypePositive>(activity)));
        }

        /// <summary>
        /// Add positive karma to the given avatar. karmaType = The type of positive karma, karmaSourceType = Where the karma was earnt (App, dApp, hApp, Website, Game, karmaSourceTitle/karamSourceDesc = The name/desc of the app/website/game where the karma was earnt. They must be logged in &amp; authenticated for this method to work. 
        /// </summary>
        /// <param name="avatarId">The avatar ID to add the karma to.</param>
        /// <param name="karmaType">The type of positive karma.</param>
        /// <param name="karmaSourceType">Where the karma was earnt (App, dApp, hApp, Website, Game.</param>
        /// <param name="karmaSourceTitle">The name of the app/website/game where the karma was earnt.</param>
        /// <param name="karmaSourceDesc">The description of the app/website/game where the karma was earnt.</param>
        /// <returns></returns>
        [Authorize]
        [HttpPost("add-karma-to-avatar/{avatarId}")]
        public async Task<OASISResult<KarmaAkashicRecord>> AddKarmaToAvatar(Guid avatarId, AddRemoveKarmaToAvatarRequest addKarmaToAvatarRequest)
        {
            if (avatarId != Avatar.Id && Avatar.AvatarType.Value != AvatarType.Wizard)
                return new() { IsError = true, Message = "Unauthorized" };

            string tooLong = KarmaRequestRules.Check(addKarmaToAvatarRequest);
            if (tooLong != null) return new() { IsError = true, Message = tooLong };
            object karmaTypePositiveObject = null;
            object karmaSourceTypeObject = null;

            if (!Enum.TryParse(typeof(KarmaTypePositive), addKarmaToAvatarRequest.KarmaType, out karmaTypePositiveObject))
                return new() { Message = string.Concat("ERROR: KarmaType needs to be one of the values found in KarmaTypePositive enumeration. Possible value can be:\n\n", EnumHelper.GetEnumValues(typeof(KarmaTypePositive))), IsError = true };
            if (!Enum.TryParse(typeof(KarmaSourceType), addKarmaToAvatarRequest.karmaSourceType, out karmaSourceTypeObject))
                return new() { Message = string.Concat("ERROR: KarmaSourceType needs to be one of the values found in KarmaSourceType enumeration. Possible value can be:\n\n", EnumHelper.GetEnumValues(typeof(KarmaSourceType))), IsError = true };
            return await KarmaManager.Instance.AddKarmaToAvatarAsync(avatarId, (KarmaTypePositive)karmaTypePositiveObject, (KarmaSourceType)karmaSourceTypeObject, addKarmaToAvatarRequest.KaramSourceTitle, addKarmaToAvatarRequest.KarmaSourceDesc);
        }

        /// <summary>
        /// Add positive karma to the given avatar. karmaType = The type of positive karma, karmaSourceType = Where the karma was earnt (App, dApp, hApp, Website, Game, karmaSourceTitle/karamSourceDesc = The name/desc of the app/website/game where the karma was earnt. They must be logged in &amp; authenticated for this method to work. 
        /// </summary>
        /// <param name="avatarId">The avatar ID to add the karma to.</param>
        /// <param name="karmaType">The type of positive karma.</param>
        /// <param name="karmaSourceType">Where the karma was earnt (App, dApp, hApp, Website, Game.</param>
        /// <param name="karmaSourceTitle">The name of the app/website/game where the karma was earnt.</param>
        /// <param name="karmaSourceDesc">The description of the app/website/game where the karma was earnt.</param>
        /// <param name="providerType">Pass in the provider you wish to use.</param>
        /// <param name="setGlobally"> Set this to false for this provider to be used only for this request or true for it to be used for all future requests too.</param>
        /// <returns></returns>
        [Authorize]
        [HttpPost("add-karma-to-avatar/{avatarId}/{providerType}/{setGlobally}")]
        public async Task<OASISResult<KarmaAkashicRecord>> AddKarmaToAvatar(AddRemoveKarmaToAvatarRequest addKarmaToAvatarRequest, Guid avatarId, ProviderType providerType, bool setGlobally = false)
        {
            GetAndActivateProvider(providerType, setGlobally);
            return await AddKarmaToAvatar(avatarId, addKarmaToAvatarRequest);
        }

        /// <summary>
        /// Remove karma from the given avatar. They must be logged in &amp; authenticated for this method to work. karmaType = The type of negative karma, karmaSourceType = Where the karma was lost (App, dApp, hApp, Website, Game, karmaSourceTitle/karamSourceDesc = The name/desc of the app/website/game where the karma was lost.
        /// </summary>
        /// <param name="avatarId">The avatar ID to remove the karma from.</param>
        /// <param name="karmaType">The type of negative karma.</param>
        /// <param name="karmaSourceType">Where the karma was lost (App, dApp, hApp, Website, Game.</param>
        /// <param name="karmaSourceTitle">The name of the app/website/game where the karma was lost.</param>
        /// <param name="karmaSourceDesc">The description of the app/website/game where the karma was lost.</param>
        /// <returns></returns>
        [Authorize]
        [HttpPost("remove-karma-from-avatar/{avatarId}")]
        public async Task<OASISResult<KarmaAkashicRecord>> RemoveKarmaFromAvatar(Guid avatarId, AddRemoveKarmaToAvatarRequest addKarmaToAvatarRequest)
        {
            if (avatarId != Avatar.Id && Avatar.AvatarType.Value != AvatarType.Wizard)
                return new() { IsError = true, Message = "Unauthorized" };

            string tooLong = KarmaRequestRules.Check(addKarmaToAvatarRequest);
            if (tooLong != null) return new() { IsError = true, Message = tooLong };
            object karmaTypeNegativeObject = null;
            object karmaSourceTypeObject = null;

            if (!Enum.TryParse(typeof(KarmaTypeNegative), addKarmaToAvatarRequest.KarmaType, out karmaTypeNegativeObject))
                return new() { IsError = true, Message = string.Concat("ERROR: KarmaType needs to be one of the values found in KarmaTypeNegative enumeration. Possible value can be:\n\n", EnumHelper.GetEnumValues(typeof(KarmaTypeNegative))) };
            if (!Enum.TryParse(typeof(KarmaSourceType), addKarmaToAvatarRequest.karmaSourceType, out karmaSourceTypeObject))
                return new() { IsError = true, Message = string.Concat("ERROR: KarmaSourceType needs to be one of the values found in KarmaSourceType enumeration. Possible value can be:\n\n", EnumHelper.GetEnumValues(typeof(KarmaSourceType))) };
            return await KarmaManager.Instance.RemoveKarmaFromAvatarAsync(avatarId, (KarmaTypeNegative)karmaTypeNegativeObject, (KarmaSourceType)karmaSourceTypeObject, addKarmaToAvatarRequest.KaramSourceTitle, addKarmaToAvatarRequest.KarmaSourceDesc);
        }

        /// <summary>
        /// Remove karma from the given avatar. They must be logged in &amp; authenticated for this method to work. karmaType = The type of negative karma, karmaSourceType = Where the karma was lost (App, dApp, hApp, Website, Game, karmaSourceTitle/karamSourceDesc = The name/desc of the app/website/game where the karma was lost. Pass in the provider you wish to use. Set the setglobally flag to false for this provider to be used only for this request or true for it to be used for all future requests too.
        /// </summary>
        /// <param name="avatarId">The avatar ID to remove the karma from.</param>
        /// <param name="karmaType">The type of negative karma.</param>
        /// <param name="karmaSourceType">Where the karma was lost (App, dApp, hApp, Website, Game.</param>
        /// <param name="karmaSourceTitle">The name of the app/website/game where the karma was lost.</param>
        /// <param name="karmaSourceDesc">The description of the app/website/game where the karma was lost.</param>
        /// <param name="providerType">Pass in the provider you wish to use.</param>
        /// <param name="setGlobally"> Set this to false for this provider to be used only for this request or true for it to be used for all future requests too.</param>
        /// <returns></returns>
        [Authorize]
        [HttpPost("remove-karma-from-avatar/{avatarId}/{providerType}/{setGlobally}")]
        public async Task<OASISResult<KarmaAkashicRecord>> RemoveKarmaFromAvatar(AddRemoveKarmaToAvatarRequest addKarmaToAvatarRequest, Guid avatarId, ProviderType providerType, bool setGlobally = false)
        {
            GetAndActivateProvider(providerType, setGlobally);
            return await RemoveKarmaFromAvatar(avatarId, addKarmaToAvatarRequest);
        }

        /// <summary>
        /// Gets karma statistics (totals, distributions, recent activity) for a given avatar.
        /// </summary>
        [HttpGet("get-karma-stats/{avatarId}")]
        public async Task<OASISResult<Dictionary<string, object>>> GetKarmaStats(Guid avatarId)
        {
            if (avatarId != AvatarId && Avatar?.AvatarType?.Value != AvatarType.Wizard)
                return new OASISResult<Dictionary<string, object>>() { IsError = true, Message = "Unauthorized. You can only access your own karma stats." };
            return await KarmaManager.Instance.GetKarmaStatsAsync(avatarId);
        }

        /// <summary>
        /// Gets karma statistics for a given avatar with provider activation.
        /// </summary>
        [HttpGet("get-karma-stats/{avatarId}/{providerType}/{setGlobally}")]
        public async Task<OASISResult<Dictionary<string, object>>> GetKarmaStats(Guid avatarId, ProviderType providerType, bool setGlobally = false)
        {
            GetAndActivateProvider(providerType, setGlobally);
            return await GetKarmaStats(avatarId);
        }

        /// <summary>
        /// Gets karma history (paged) for a given avatar.
        /// </summary>
        [HttpGet("get-karma-history/{avatarId}")]
        public async Task<OASISResult<List<KarmaTransaction>>> GetKarmaHistory(Guid avatarId, int limit = 50, int offset = 0)
        {
            if (avatarId != AvatarId && Avatar?.AvatarType?.Value != AvatarType.Wizard)
                return new OASISResult<List<KarmaTransaction>>() { IsError = true, Message = "Unauthorized. You can only access your own karma history." };
            return await KarmaManager.Instance.GetKarmaHistoryAsync(avatarId, limit, offset);
        }

        /// <summary>
        /// Gets karma history (paged) for a given avatar with provider activation.
        /// </summary>
        [HttpGet("get-karma-history/{avatarId}/{providerType}/{setGlobally}")]
        public async Task<OASISResult<List<KarmaTransaction>>> GetKarmaHistory(Guid avatarId, ProviderType providerType, bool setGlobally = false, int limit = 50, int offset = 0)
        {
            GetAndActivateProvider(providerType, setGlobally);
            return await GetKarmaHistory(avatarId, limit, offset);
        }

        // NOTE: Karma cannot be transferred; endpoint intentionally commented out per product rules
        // [Authorize]
        // [HttpPost("transfer-karma")]
        // public async Task<OASISResult<bool>> TransferKarma([FromBody] TransferKarmaRequest request)
        // {
        //     return await KarmaManager.Instance.TransferKarmaAsync(request.FromAvatarId, request.ToAvatarId, request.Amount, request.Description);
        // }
    }
}
