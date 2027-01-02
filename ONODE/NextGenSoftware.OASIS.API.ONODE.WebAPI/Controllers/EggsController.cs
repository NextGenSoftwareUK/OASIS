using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Helpers;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Controllers
{
    [ApiController]
    [Route("api/eggs")]
    public class EggsController : OASISControllerBase
    {
        [Authorize]
        [HttpGet("get-all-eggs")]
        public Task<OASISResult<List<Egg>>> GetAllEggs() =>
            ReadList(() => EggsManager.Instance.GetAllEggsAsync(AvatarId), "discovered eggs");

        [Authorize]
        [HttpGet("get-current-egg-quests")]
        public Task<OASISResult<List<EggQuest>>> GetCurrentEggQuests() =>
            ReadList(() => EggsManager.Instance.GetCurrentEggQuestsAsync(AvatarId), "current egg quests");

        [Authorize]
        [HttpGet("get-current-egg-quest-leader-board")]
        public Task<OASISResult<List<EggQuestLeaderboard>>> GetCurrentEggQuestLeaderBoard() =>
            ReadList(() => EggsManager.Instance.GetCurrentEggQuestLeaderboardAsync(AvatarId), "egg quest leaderboard");

        [Authorize]
        [HttpGet("my-eggs")]
        public Task<OASISResult<List<Egg>>> GetMyEggs() =>
            ReadList(() => EggsManager.Instance.GetAllEggsAsync(AvatarId), "my eggs");

        [Authorize]
        [HttpPost("discover")]
        public Task<OASISResult<Egg>> DiscoverEgg([FromBody] EggType eggType, string name, Guid locationId, string locationName,
            [FromQuery] EggDiscoveryMethod discoveryMethod = EggDiscoveryMethod.Exploration) =>
            EggsManager.Instance.DiscoverEggAsync(AvatarId, eggType, name, locationId, locationName, discoveryMethod);

        [Authorize]
        [HttpPost("hatch/{eggId}")]
        public Task<OASISResult<Egg>> HatchEgg(Guid eggId) =>
            EggsManager.Instance.HatchEggAsync(AvatarId, eggId);

        [Authorize]
        [HttpPost("cleanup/{visitId:guid}")]
        public Task<OASISResult<int>> Cleanup(Guid visitId) =>
            EggsManager.Instance.CleanupAsync(AvatarId,visitId);

        [Authorize]
        [HttpPost("cleanup/{visitId:guid}/observed/{unixMilliseconds:long}")]
        public Task<OASISResult<int>> CleanupObserved(Guid visitId, long unixMilliseconds)
        {
            if (unixMilliseconds <= 0 || unixMilliseconds > 253402300799999L)
                return Task.FromResult(new OASISResult<int> { IsError=true, Message="Invalid pickup time." });
            return EggsManager.Instance.CleanupObservedAsync(AvatarId, visitId,
                DateTimeOffset.FromUnixTimeMilliseconds(unixMilliseconds));
        }

        [Authorize]
        [HttpPost("incubate/{eggId:guid}")]
        public Task<OASISResult<Egg>> Incubate(Guid eggId) =>
            EggsManager.Instance.IncubateAsync(AvatarId,eggId);

        [Authorize]
        [HttpPost("~/api/pets/care")]
        public Task<OASISResult<Pet>> Care([FromBody] SanctuaryCommand command) =>
            EggsManager.Instance.CareAsync(AvatarId,command);

        [Authorize]
        [HttpPost("~/api/pets/arena")]
        public Task<OASISResult<ArenaView>> Arena([FromBody] ArenaCommand command) =>
            HarmonyArenaManager.PlayAsync(AvatarId,command);

        private static async Task<OASISResult<List<T>>> ReadList<T>(Func<Task<OASISResult<List<T>>>> read, string label)
        {
            try
            {
                var result = await read();
                if (result == null || (!result.IsError && result.Result == null))
                    return new OASISResult<List<T>>
                    {
                        IsError = true, ErrorCount = 1, ErrorCode = "EGGS_READ_NO_RESULT",
                        Message = $"The native provider returned no result for {label}."
                    };
                return result;
            }
            catch (Exception ex)
            {
                return new OASISResult<List<T>>
                {
                    IsError = true, ErrorCount = 1, ErrorCode = "EGGS_READ_FAILED",
                    Message = $"Error retrieving {label}: {ex.Message}", Exception = ex
                };
            }
        }
    }
}
