using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.ONODE.Core.Managers;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Web7.Core.Models;

namespace NextGenSoftware.OASIS.Web7.Core.Managers
{
    /// <summary>
    /// Manages collective consciousness spaces - shared intention fields where multiple consenting symbiosis
    /// sessions co-create. Only the aggregate (mean) intention state across participants is ever exposed; no
    /// individual's raw signal or per-person state is shared with the group, preserving sovereignty within unity.
    /// </summary>
    public class CollectiveConsciousnessManager : OASISManager
    {
        private readonly SymbiosisSessionManager _sessionManager;

        public CollectiveConsciousnessManager(Guid avatarId, OASISDNA OASISDNA = null) : base(avatarId, OASISDNA)
        {
            _sessionManager = new SymbiosisSessionManager(avatarId, OASISDNA);
        }

        public CollectiveConsciousnessManager(IOASISStorageProvider OASISStorageProvider, Guid avatarId, OASISDNA OASISDNA = null)
            : base(OASISStorageProvider, avatarId, OASISDNA)
        {
            _sessionManager = new SymbiosisSessionManager(OASISStorageProvider, avatarId, OASISDNA);
        }

        /// <summary>The longest space name accepted.</summary>
        public const int MaxNameLength = 200;
        /// <summary>The most sessions one space may hold; the aggregate reads every one of them.</summary>
        public const int MaxParticipants = 500;
        /// <summary>The one reply for a space that does not exist, is not a space, or that the caller has not created or joined.</summary>
        public const string SpaceNotFoundCode = "SPACE_NOT_FOUND";

        /// <summary>Creates a space owned by this manager's avatar (the signed-in caller).</summary>
        public async Task<OASISResult<CollectiveConsciousnessSpace>> CreateSpaceAsync(string name)
        {
            OASISResult<CollectiveConsciousnessSpace> result = new OASISResult<CollectiveConsciousnessSpace>();

            if (AvatarId == Guid.Empty)
            {
                OASISErrorHandling.HandleError(ref result, "A signed-in avatar is required to create a collective consciousness space.");
                return result;
            }

            name = name?.Trim();
            if (string.IsNullOrEmpty(name) || name.Length > MaxNameLength)
            {
                OASISErrorHandling.HandleError(ref result, $"A space name of 1 to {MaxNameLength} characters is required.");
                return result;
            }

            CollectiveConsciousnessSpace space = new CollectiveConsciousnessSpace { Name = name, CreatorAvatarId = AvatarId };
            Holon holon = new Holon(HolonType.CollectiveConsciousnessSpace) { Name = name, Description = "WEB7 collective consciousness space." };
            WriteSpaceToMetaData(holon, space);

            OASISResult<IHolon> saveResult = await Data.SaveHolonAsync(holon, AvatarId, false);

            if (saveResult.IsError || saveResult.Result == null)
            {
                OASISErrorHandling.HandleError($"WEB7 space save failed: {saveResult.Message}");
                OASISErrorHandling.HandleError(ref result, "The collective consciousness space could not be saved.");
                return result;
            }

            space.Id = saveResult.Result.Id;
            result.Result = ProjectForCaller(space);
            return result;
        }

        /// <summary>
        /// Joins one of the caller's own consenting sessions to a space. The caller becomes a member and may read the space's
        /// aggregate; another avatar's session cannot be joined.
        /// </summary>
        public async Task<OASISResult<bool>> JoinSpaceAsync(Guid spaceId, Guid sessionId)
        {
            OASISResult<bool> result = new OASISResult<bool>();
            OASISResult<SymbiosisSession> sessionResult = await _sessionManager.GetSessionAsync(sessionId);

            if (sessionResult.IsError || sessionResult.Result == null || !sessionResult.Result.ConsentGranted)
            {
                OASISErrorHandling.HandleError(ref result, "Only your own sessions with explicit consent already granted may join a collective consciousness space.");
                return result;
            }

            OASISResult<IHolon> loadResult = await LoadSpaceHolonAsync(spaceId);

            if (loadResult.IsError)
            {
                OASISErrorHandling.HandleError(ref result, loadResult.Message);
                result.ErrorCode = loadResult.ErrorCode;
                return result;
            }

            CollectiveConsciousnessSpace space = ReadSpaceFromMetaData(loadResult.Result);

            if (!space.ParticipantSessionIds.Contains(sessionId))
            {
                if (space.ParticipantSessionIds.Count >= MaxParticipants)
                {
                    OASISErrorHandling.HandleError(ref result, $"This space already has the most participants allowed ({MaxParticipants}).");
                    return result;
                }

                space.ParticipantSessionIds.Add(sessionId);
            }

            if (!space.MemberAvatarIds.Contains(AvatarId))
                space.MemberAvatarIds.Add(AvatarId);

            WriteSpaceToMetaData(loadResult.Result, space);
            OASISResult<IHolon> saveResult = await Data.SaveHolonAsync(loadResult.Result, AvatarId, false);

            if (saveResult.IsError)
            {
                OASISErrorHandling.HandleError($"WEB7 space save failed: {saveResult.Message}");
                OASISErrorHandling.HandleError(ref result, "The collective consciousness space could not be saved.");
                return result;
            }

            result.Result = true;
            return result;
        }

        /// <summary>
        /// Recomputes the aggregate (mean) intention field across every participating session's last known state. Only the
        /// space's creator and members may read it, and only the creator sees the participating session ids.
        /// </summary>
        public async Task<OASISResult<CollectiveConsciousnessSpace>> GetAggregateFieldAsync(Guid spaceId)
        {
            OASISResult<CollectiveConsciousnessSpace> result = new OASISResult<CollectiveConsciousnessSpace>();
            OASISResult<IHolon> loadResult = await LoadSpaceHolonAsync(spaceId);

            if (loadResult.IsError)
            {
                OASISErrorHandling.HandleError(ref result, loadResult.Message);
                result.ErrorCode = loadResult.ErrorCode;
                return result;
            }

            CollectiveConsciousnessSpace space = ReadSpaceFromMetaData(loadResult.Result);

            if (AvatarId == Guid.Empty || (space.CreatorAvatarId != AvatarId && !space.MemberAvatarIds.Contains(AvatarId)))
            {
                SpaceNotFound(result);
                return result;
            }

            List<IntentionState> states = new List<IntentionState>();

            foreach (Guid sessionId in space.ParticipantSessionIds)
            {
                OASISResult<SymbiosisSession> sessionResult = await _sessionManager.LoadStoredSessionAsync(sessionId);

                if (!sessionResult.IsError && sessionResult.Result?.LastIntentionState != null)
                    states.Add(sessionResult.Result.LastIntentionState);
            }

            if (states.Count > 0)
            {
                space.AggregateState = new IntentionState
                {
                    Focus = states.Average(s => s.Focus),
                    Arousal = states.Average(s => s.Arousal),
                    EmotionalValence = states.Average(s => s.EmotionalValence),
                    CognitiveLoad = states.Average(s => s.CognitiveLoad)
                };
            }

            result.Result = ProjectForCaller(space);
            return result;
        }

        /// <summary>Participant session ids and member ids go only to the creator; everyone else sees the count.</summary>
        private CollectiveConsciousnessSpace ProjectForCaller(CollectiveConsciousnessSpace space)
        {
            space.ParticipantCount = space.ParticipantSessionIds.Count;

            if (space.CreatorAvatarId != AvatarId)
            {
                space.ParticipantSessionIds = new List<Guid>();
                space.MemberAvatarIds = new List<Guid>();
            }

            return space;
        }

        private async Task<OASISResult<IHolon>> LoadSpaceHolonAsync(Guid spaceId)
        {
            var result = new OASISResult<IHolon>();
            OASISResult<IHolon> loadResult = spaceId == Guid.Empty ? null : await Data.LoadHolonAsync(spaceId, false);

            if (loadResult == null || loadResult.IsError || loadResult.Result == null
                || loadResult.Result.Id != spaceId || loadResult.Result.HolonType != HolonType.CollectiveConsciousnessSpace)
            {
                SpaceNotFound(result);
                return result;
            }

            result.Result = loadResult.Result;
            return result;
        }

        private static void SpaceNotFound<T>(OASISResult<T> result)
        {
            OASISErrorHandling.HandleError(ref result, "Space not found.");
            result.ErrorCode = SpaceNotFoundCode;
        }

        private static void WriteSpaceToMetaData(IHolon holon, CollectiveConsciousnessSpace space)
        {
            holon.MetaData["Name"] = space.Name;
            holon.MetaData["CreatorAvatarId"] = space.CreatorAvatarId.ToString();
            holon.MetaData["MemberAvatarIds"] = JsonSerializer.Serialize(space.MemberAvatarIds);
            holon.MetaData["ParticipantSessionIds"] = JsonSerializer.Serialize(space.ParticipantSessionIds);
            holon.MetaData["CreatedUtc"] = space.CreatedUtc.ToString("o");
        }

        private static CollectiveConsciousnessSpace ReadSpaceFromMetaData(IHolon holon)
        {
            CollectiveConsciousnessSpace space = new CollectiveConsciousnessSpace
            {
                Id = holon.Id,
                Name = holon.MetaData.TryGetValue("Name", out object n) ? n?.ToString() : holon.Name,
                CreatedUtc = holon.MetaData.TryGetValue("CreatedUtc", out object c) && c != null && DateTime.TryParse(c.ToString(), null, System.Globalization.DateTimeStyles.RoundtripKind, out DateTime dt) ? dt : DateTime.UtcNow
            };

            if (holon.MetaData.TryGetValue("ParticipantSessionIds", out object p) && p != null)
                space.ParticipantSessionIds = JsonSerializer.Deserialize<List<Guid>>(p.ToString()) ?? new List<Guid>();

            // A space stored before creators were recorded has no creator: nobody sees its participant ids.
            if (holon.MetaData.TryGetValue("CreatorAvatarId", out object creator) && Guid.TryParse(creator?.ToString(), out Guid creatorId))
                space.CreatorAvatarId = creatorId;

            if (holon.MetaData.TryGetValue("MemberAvatarIds", out object members) && members != null)
                space.MemberAvatarIds = JsonSerializer.Deserialize<List<Guid>>(members.ToString()) ?? new List<Guid>();

            return space;
        }
    }
}
