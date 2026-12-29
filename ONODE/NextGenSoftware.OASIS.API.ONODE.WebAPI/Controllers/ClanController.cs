using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Interfaces.Avatar;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Helpers;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Models.Clan;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Controllers
{
    /// <summary>
    /// Clan management: create, update, load, list, delete, add/remove members, get members.
    /// Send item to clan is available at POST api/avatar/inventory/send-to-clan (Target = clan name).
    /// </summary>
    [Route("api/[controller]")]
    [ApiController]
    public class ClanController : OASISControllerBase
    {
        private static ClanManager ClanManager => ClanManager.Instance;

        private const int RosterPageSize = 32;

        [NonAction]
        public static ((Guid Id, bool Owner)[] Contacts, Guid? Next) RosterPage(IEnumerable<IClan> clans, Guid me, Guid? after)
        {
            if (me == Guid.Empty) return (Array.Empty<(Guid, bool)>(), null);
            var contacts = clans
                .Where(c => c.OwnerAvatarId == me || c.MemberIds?.Contains(me) == true)
                .SelectMany(c => (c.MemberIds ?? Array.Empty<Guid>()).Append(c.OwnerAvatarId)
                    .Select(id => new { id, owner = id == c.OwnerAvatarId }))
                .Where(m => m.id != Guid.Empty && (!after.HasValue || m.id.CompareTo(after.Value) > 0))
                .GroupBy(m => m.id).OrderBy(g => g.Key).Take(RosterPageSize + 1)
                .Select(g => (Id: g.Key, Owner: g.Any(m => m.owner))).ToArray();
            Guid? next = contacts.Length > RosterPageSize ? contacts[RosterPageSize - 1].Id : (Guid?)null;
            return (contacts.Take(RosterPageSize).ToArray(), next);
        }


        /// <summary>Contacts from the signed-in avatar's own clans. No full avatar records leave this endpoint.</summary>
        [HttpGet("my-roster")]
        [Authorize]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public async Task<IActionResult> MyRoster([FromQuery] Guid? after = null)
        {
            var me = AvatarId;
            if (me == Guid.Empty) return Unauthorized();
            var clans = await ClanManager.ListClansAsync();
            if (clans.IsError || clans.Result == null) return StatusCode(StatusCodes.Status503ServiceUnavailable);
            var (contacts, next) = RosterPage(clans.Result, me, after);
            var members = new List<object>();
            foreach (var contact in contacts)
            {
                HttpContext.RequestAborted.ThrowIfCancellationRequested();
                var profile = await Program.AvatarManager.LoadAvatarAsync(contact.Id, false, true);
                if (profile.IsError || profile.Result == null || profile.Result.Id != contact.Id) continue;
                members.Add(new { id = contact.Id, username = profile.Result.Username,
                    isOnline = profile.Result.IsBeamedIn, clanRole = contact.Owner ? "Owner" : "Member" });
            }
            return Ok(new { members, next });
        }

        /// <summary>Create a new clan. The authenticated avatar becomes the owner and first member.</summary>
        [HttpPost]
        [Authorize]
        [ProducesResponseType(typeof(OASISHttpResponseMessage<IClan>), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(OASISHttpResponseMessage<string>), StatusCodes.Status400BadRequest)]
        public async Task<OASISHttpResponseMessage<IClan>> Create([FromBody] CreateClanRequest request)
        {
            try
            {
                if (AvatarId == Guid.Empty)
                {
                    return HttpResponseHelper.FormatResponse(new OASISResult<IClan>
                    {
                        IsError = true,
                        Message = "AvatarId is required. Please authenticate or provide X-Avatar-Id header."
                    }, HttpStatusCode.BadRequest);
                }
                if (request == null || string.IsNullOrWhiteSpace(request.Name))
                {
                    return HttpResponseHelper.FormatResponse(new OASISResult<IClan>
                    {
                        IsError = true,
                        Message = "Clan name is required."
                    }, HttpStatusCode.BadRequest);
                }
                var result = await ClanManager.CreateClanAsync(AvatarId, request.Name.Trim(), request.Description?.Trim(), actingAvatarId: Helpers.AuthenticatedRequestAvatar.RequireId(HttpContext));
                return HttpResponseHelper.FormatResponse(result);
            }
            catch (Exception ex)
            {
                return HttpResponseHelper.FormatResponse(new OASISResult<IClan>
                {
                    IsError = true,
                    Message = $"Error creating clan: {ex.Message}",
                    Exception = ex
                }, HttpStatusCode.InternalServerError);
            }
        }

        /// <summary>Update clan name/description. Caller should be owner (enforcement can be added).</summary>
        [HttpPut("{clanId:guid}")]
        [Authorize]
        [ProducesResponseType(typeof(OASISHttpResponseMessage<IClan>), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(OASISHttpResponseMessage<string>), StatusCodes.Status400BadRequest)]
        public async Task<OASISHttpResponseMessage<IClan>> Update(Guid clanId, [FromBody] UpdateClanRequest request)
        {
            try
            {
                if (request == null || string.IsNullOrWhiteSpace(request.Name))
                {
                    return HttpResponseHelper.FormatResponse(new OASISResult<IClan>
                    {
                        IsError = true,
                        Message = "Clan name is required."
                    }, HttpStatusCode.BadRequest);
                }
                var loadResult = await ClanManager.LoadClanAsync(clanId);
                if (loadResult.IsError || loadResult.Result == null)
                {
                    return HttpResponseHelper.FormatResponse(new OASISResult<IClan>
                    {
                        IsError = true,
                        Message = loadResult.Message ?? "Clan not found."
                    }, HttpStatusCode.NotFound);
                }
                var clan = loadResult.Result;
                if (clan.OwnerAvatarId != AvatarId && Avatar?.AvatarType?.Value != AvatarType.Wizard)
                    return HttpResponseHelper.FormatResponse(new OASISResult<IClan> { IsError = true, Message = "Unauthorized. Only the clan owner can update it." }, HttpStatusCode.Unauthorized);
                clan.Name = request.Name.Trim();
                clan.Description = request.Description?.Trim() ?? "";
                var result = await ClanManager.UpdateClanAsync(clan, actingAvatarId: Helpers.AuthenticatedRequestAvatar.RequireId(HttpContext));
                return HttpResponseHelper.FormatResponse(result);
            }
            catch (Exception ex)
            {
                return HttpResponseHelper.FormatResponse(new OASISResult<IClan>
                {
                    IsError = true,
                    Message = $"Error updating clan: {ex.Message}",
                    Exception = ex
                }, HttpStatusCode.InternalServerError);
            }
        }

        /// <summary>Load a clan by Id.</summary>
        [HttpGet("{clanId:guid}")]
        [ProducesResponseType(typeof(OASISHttpResponseMessage<IClan>), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(OASISHttpResponseMessage<string>), StatusCodes.Status404NotFound)]
        public async Task<OASISHttpResponseMessage<IClan>> Load(Guid clanId, [FromQuery] ProviderType? providerType = null)
        {
            try
            {
                var result = await ClanManager.LoadClanAsync(clanId, providerType ?? ProviderType.Default);
                if (result.IsError && result.Result == null)
                    return HttpResponseHelper.FormatResponse(result, HttpStatusCode.NotFound);
                return HttpResponseHelper.FormatResponse(result);
            }
            catch (Exception ex)
            {
                return HttpResponseHelper.FormatResponse(new OASISResult<IClan>
                {
                    IsError = true,
                    Message = $"Error loading clan: {ex.Message}",
                    Exception = ex
                }, HttpStatusCode.InternalServerError);
            }
        }

        /// <summary>Load a clan by name (case-insensitive).</summary>
        [HttpGet("by-name")]
        [ProducesResponseType(typeof(OASISHttpResponseMessage<IClan>), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(OASISHttpResponseMessage<string>), StatusCodes.Status404NotFound)]
        public async Task<OASISHttpResponseMessage<IClan>> LoadByName([FromQuery] string name, [FromQuery] ProviderType? providerType = null)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(name))
                {
                    return HttpResponseHelper.FormatResponse(new OASISResult<IClan>
                    {
                        IsError = true,
                        Message = "Clan name (query 'name') is required."
                    }, HttpStatusCode.BadRequest);
                }
                var result = await ClanManager.LoadClanByNameAsync(name.Trim(), providerType ?? ProviderType.Default);
                if (result.IsError && result.Result == null)
                    return HttpResponseHelper.FormatResponse(result, HttpStatusCode.NotFound);
                return HttpResponseHelper.FormatResponse(result);
            }
            catch (Exception ex)
            {
                return HttpResponseHelper.FormatResponse(new OASISResult<IClan>
                {
                    IsError = true,
                    Message = $"Error loading clan: {ex.Message}",
                    Exception = ex
                }, HttpStatusCode.InternalServerError);
            }
        }

        /// <summary>List all clans, optionally filtered by owner avatar Id.</summary>
        [HttpGet]
        [ProducesResponseType(typeof(OASISHttpResponseMessage<IEnumerable<IClan>>), StatusCodes.Status200OK)]
        public async Task<OASISHttpResponseMessage<IEnumerable<IClan>>> List([FromQuery] Guid? ownerAvatarId = null, [FromQuery] ProviderType? providerType = null)
        {
            try
            {
                var result = await ClanManager.ListClansAsync(ownerAvatarId, providerType ?? ProviderType.Default);
                return HttpResponseHelper.FormatResponse(result);
            }
            catch (Exception ex)
            {
                return HttpResponseHelper.FormatResponse(new OASISResult<IEnumerable<IClan>>
                {
                    IsError = true,
                    Message = $"Error listing clans: {ex.Message}",
                    Exception = ex
                }, HttpStatusCode.InternalServerError);
            }
        }

        /// <summary>Delete a clan as its owner or a Wizard.</summary>
        [HttpDelete("{clanId:guid}")]
        [Authorize]
        [ProducesResponseType(typeof(OASISHttpResponseMessage<bool>), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(OASISHttpResponseMessage<string>), StatusCodes.Status404NotFound)]
        public async Task<OASISHttpResponseMessage<bool>> Delete(Guid clanId, [FromQuery] ProviderType? providerType = null)
        {
            try
            {
                var storageProvider = providerType ?? ProviderType.Default;
                var refusal = await RefuseUnauthorizedClanMutationAsync(clanId, storageProvider);
                if (refusal != null)
                    return refusal;
                var result = await ClanManager.DeleteClanAsync(clanId, storageProvider, actingAvatarId: Helpers.AuthenticatedRequestAvatar.RequireId(HttpContext));
                if (result.IsError && !result.Result)
                    return HttpResponseHelper.FormatResponse(result, HttpStatusCode.NotFound);
                return HttpResponseHelper.FormatResponse(result);
            }
            catch (Exception ex)
            {
                return HttpResponseHelper.FormatResponse(new OASISResult<bool>
                {
                    IsError = true,
                    Message = $"Error deleting clan: {ex.Message}",
                    Exception = ex
                }, HttpStatusCode.InternalServerError);
            }
        }

        /// <summary>Add an avatar to a clan as a member.</summary>
        [HttpPost("{clanId:guid}/members/{avatarId:guid}")]
        [Authorize]
        [ProducesResponseType(typeof(OASISHttpResponseMessage<bool>), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(OASISHttpResponseMessage<string>), StatusCodes.Status400BadRequest)]
        public async Task<OASISHttpResponseMessage<bool>> AddAvatarToClan(Guid clanId, Guid avatarId, [FromQuery] ProviderType? providerType = null)
        {
            try
            {
                var storageProvider = providerType ?? ProviderType.Default;
                var refusal = await RefuseUnauthorizedClanMutationAsync(clanId, storageProvider);
                if (refusal != null)
                    return refusal;
                var result = await ClanManager.AddAvatarToClanAsync(clanId, avatarId, storageProvider, actingAvatarId: Helpers.AuthenticatedRequestAvatar.RequireId(HttpContext));
                return HttpResponseHelper.FormatResponse(result);
            }
            catch (Exception ex)
            {
                return HttpResponseHelper.FormatResponse(new OASISResult<bool>
                {
                    IsError = true,
                    Message = $"Error adding avatar to clan: {ex.Message}",
                    Exception = ex
                }, HttpStatusCode.InternalServerError);
            }
        }

        /// <summary>Remove an avatar from a clan. Owner cannot be removed.</summary>
        [HttpDelete("{clanId:guid}/members/{avatarId:guid}")]
        [Authorize]
        [ProducesResponseType(typeof(OASISHttpResponseMessage<bool>), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(OASISHttpResponseMessage<string>), StatusCodes.Status400BadRequest)]
        public async Task<OASISHttpResponseMessage<bool>> RemoveAvatarFromClan(Guid clanId, Guid avatarId, [FromQuery] ProviderType? providerType = null)
        {
            try
            {
                var storageProvider = providerType ?? ProviderType.Default;
                var refusal = await RefuseUnauthorizedClanMutationAsync(clanId, storageProvider, avatarId);
                if (refusal != null)
                    return refusal;
                var result = await ClanManager.RemoveAvatarFromClanAsync(clanId, avatarId, storageProvider, actingAvatarId: Helpers.AuthenticatedRequestAvatar.RequireId(HttpContext));
                return HttpResponseHelper.FormatResponse(result);
            }
            catch (Exception ex)
            {
                return HttpResponseHelper.FormatResponse(new OASISResult<bool>
                {
                    IsError = true,
                    Message = $"Error removing avatar from clan: {ex.Message}",
                    Exception = ex
                }, HttpStatusCode.InternalServerError);
            }
        }

        private async Task<OASISHttpResponseMessage<bool>> RefuseUnauthorizedClanMutationAsync(Guid clanId,
            ProviderType storageProvider, Guid? leavingAvatarId = null)
        {
            var clan = await ClanManager.LoadClanAsync(clanId, storageProvider);
            return GetClanMutationRefusal(clan, AvatarId, Avatar?.AvatarType?.Value == AvatarType.Wizard, leavingAvatarId);
        }

        internal static OASISHttpResponseMessage<bool> GetClanMutationRefusal(OASISResult<IClan> clan,
            Guid callerId, bool isWizard, Guid? leavingAvatarId = null)
        {
            if (clan.IsError || clan.Result == null)
                return HttpResponseHelper.FormatResponse(new OASISResult<bool>
                {
                    IsError = true,
                    ErrorCode = clan.ErrorCode,
                    Message = clan.Message ?? "Could not verify clan ownership."
                }, clan.ErrorCode == OASISResultErrorCodes.RecordNotFound ? HttpStatusCode.NotFound : HttpStatusCode.ServiceUnavailable);

            if (callerId != Guid.Empty && (clan.Result.OwnerAvatarId == callerId || leavingAvatarId == callerId || isWizard))
                return null;

            return HttpResponseHelper.FormatResponse(new OASISResult<bool>
            {
                IsError = true,
                Message = "This avatar is not authorized to change the clan."
            }, HttpStatusCode.Unauthorized);
        }

        /// <summary>Get clan member avatar Ids.</summary>
        [HttpGet("{clanId:guid}/members")]
        [ProducesResponseType(typeof(OASISHttpResponseMessage<IEnumerable<Guid>>), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(OASISHttpResponseMessage<string>), StatusCodes.Status404NotFound)]
        public async Task<OASISHttpResponseMessage<IEnumerable<Guid>>> GetMembers(Guid clanId, [FromQuery] ProviderType? providerType = null)
        {
            try
            {
                var result = await ClanManager.GetClanMembersAsync(clanId, providerType ?? ProviderType.Default);
                if (result.IsError && result.Result == null)
                    return HttpResponseHelper.FormatResponse(result, HttpStatusCode.NotFound);
                return HttpResponseHelper.FormatResponse(result);
            }
            catch (Exception ex)
            {
                return HttpResponseHelper.FormatResponse(new OASISResult<IEnumerable<Guid>>
                {
                    IsError = true,
                    Message = $"Error loading clan members: {ex.Message}",
                    Exception = ex
                }, HttpStatusCode.InternalServerError);
            }
        }

        /// <summary>Get clan treasury (inventory).</summary>
        [HttpGet("{clanId:guid}/inventory")]
        [ProducesResponseType(typeof(OASISHttpResponseMessage<IEnumerable<IInventoryItem>>), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(OASISHttpResponseMessage<string>), StatusCodes.Status404NotFound)]
        public async Task<OASISHttpResponseMessage<IEnumerable<IInventoryItem>>> GetClanInventory(Guid clanId, [FromQuery] ProviderType? providerType = null)
        {
            try
            {
                var loadResult = await ClanManager.LoadClanAsync(clanId, providerType ?? ProviderType.Default);
                if (loadResult.IsError || loadResult.Result == null)
                {
                    return HttpResponseHelper.FormatResponse(new OASISResult<IEnumerable<IInventoryItem>>
                    {
                        IsError = true,
                        Message = loadResult.Message ?? "Clan not found."
                    }, HttpStatusCode.NotFound);
                }
                var list = loadResult.Result.Inventory ?? new List<IInventoryItem>();
                return HttpResponseHelper.FormatResponse(new OASISResult<IEnumerable<IInventoryItem>>
                {
                    Result = list,
                    Message = $"Clan inventory: {list.Count} items."
                });
            }
            catch (Exception ex)
            {
                return HttpResponseHelper.FormatResponse(new OASISResult<IEnumerable<IInventoryItem>>
                {
                    IsError = true,
                    Message = $"Error loading clan inventory: {ex.Message}",
                    Exception = ex
                }, HttpStatusCode.InternalServerError);
            }
        }
    }
}
