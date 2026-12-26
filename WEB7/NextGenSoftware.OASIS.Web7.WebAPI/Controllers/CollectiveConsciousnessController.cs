using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Web7.Core.Managers;
using NextGenSoftware.OASIS.Web7.Core.Models;

namespace NextGenSoftware.OASIS.Web7.WebAPI.Controllers
{
    /// <summary>
    /// Shared intention fields where multiple consenting symbiosis sessions co-create. Only the aggregate state is ever exposed,
    /// only to the space's creator and members, and only the creator sees the participating session ids.
    /// </summary>
    [ApiController]
    [Route("v1/collective-consciousness")]
    public class CollectiveConsciousnessController : Web7ControllerBase
    {
        /// <summary>Creates a space owned by the signed-in avatar. The name is 1 to 200 characters.</summary>
        [HttpPost("spaces")]
        [ProducesResponseType(typeof(CollectiveConsciousnessSpace), StatusCodes.Status200OK)]
        public async Task<IActionResult> CreateSpace([FromQuery] string name)
        {
            CollectiveConsciousnessManager manager = new CollectiveConsciousnessManager(AvatarId);
            return Reply(await manager.CreateSpaceAsync(name));
        }

        /// <summary>Joins one of the signed-in avatar's own consenting sessions to a space.</summary>
        [HttpPost("spaces/{spaceId}/join/{sessionId}")]
        [ProducesResponseType(typeof(bool), StatusCodes.Status200OK)]
        public async Task<IActionResult> JoinSpace(Guid spaceId, Guid sessionId)
        {
            CollectiveConsciousnessManager manager = new CollectiveConsciousnessManager(AvatarId);
            return Reply(await manager.JoinSpaceAsync(spaceId, sessionId));
        }

        /// <summary>Returns a space's aggregate intention field to its creator or a member.</summary>
        [HttpGet("spaces/{spaceId}/field")]
        [ProducesResponseType(typeof(CollectiveConsciousnessSpace), StatusCodes.Status200OK)]
        public async Task<IActionResult> GetAggregateField(Guid spaceId)
        {
            CollectiveConsciousnessManager manager = new CollectiveConsciousnessManager(AvatarId);
            return Reply(await manager.GetAggregateFieldAsync(spaceId));
        }

        private IActionResult Reply<T>(OASISResult<T> result) =>
            !result.IsError ? Ok(result)
            : result.ErrorCode == CollectiveConsciousnessManager.SpaceNotFoundCode ? NotFound(result)
            : BadRequest(result);
    }
}
