using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Helpers;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Controllers;

/// <summary>Private service-to-service state transitions for paid Founders activation.</summary>
[ApiController, Authorize, Route("api/founders/activation")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class FoundersActivationController : OASISControllerBase
{
    private readonly IConfiguration _configuration;

    public FoundersActivationController(IConfiguration configuration) => _configuration = configuration;

    public sealed class ActivationRequest
    {
        public string Email { get; set; }
        public string OrderId { get; set; }
        public Guid BuyerAvatarId { get; set; }
        public string Username { get; set; }
        public string Key { get; set; }
        public Guid ClaimId { get; set; }
        public bool ConfirmMinted { get; set; }
        public bool? Activated { get; set; }
    }

    private async Task<ActionResult<OASISResult<T>>> Execute<T>(Func<FoundersActivationManager, Task<OASISResult<T>>> action)
    {
        // Even a Wizard is refused unless it is the specifically configured service avatar. The operator
        // may bind a different service account in each environment. Absence of configuration fails closed.
        if (!Guid.TryParse(_configuration["FoundersActivation:ServiceAvatarId"], out var serviceAvatarId) ||
            serviceAvatarId == Guid.Empty || AvatarId != serviceAvatarId || Avatar?.AvatarType.Value != AvatarType.Wizard)
            return StatusCode(403, new OASISResult<T> { IsError = true, Message = "Founders service authorization required." });

        if (!Enum.TryParse<ProviderType>(_configuration["FoundersActivation:Authority"], true, out var authority) ||
            authority == ProviderType.Default || !Enum.IsDefined(typeof(ProviderType), authority) ||
            !AdmittedStorageManagerAcquisition.TryCreate(
                () => OASISBootLoader.OASISBootLoader.OASISDNA,
                () => ProviderManager.Instance.CurrentStorageProvider,
                (provider, dna) => new HolonManager(null, dna, ProviderManager.Instance),
                out HolonManager holons, admissionOnly: false))
            return StatusCode(503, new OASISResult<T> { IsError = true, Message = "Founders activation write authority is unavailable." });

        var result = await action(new FoundersActivationManager(holons, authority));
        if (result.IsError && result.ErrorCode == OASISResultErrorCodes.RecordNotFound)
            return NotFound(result);
        return result.IsError ? BadRequest(result) : Ok(result);
    }

    [HttpPost("register")]
    public Task<ActionResult<OASISResult<FoundersActivationStatus>>> Register(ActivationRequest request) =>
        Execute(manager => manager.RegisterAsync(AvatarId, request.Email, request.OrderId, request.BuyerAvatarId, request.Username));

    [HttpPost("read")]
    public Task<ActionResult<OASISResult<FoundersActivationStatus>>> Read(ActivationRequest request) =>
        Execute(manager => manager.ReadAsync(AvatarId, request.Email));

    [HttpPost("issue")]
    public Task<ActionResult<OASISResult<string>>> Issue(ActivationRequest request) =>
        Execute(manager => manager.IssueAsync(AvatarId, request.Email, request.OrderId, request.ConfirmMinted));

    [HttpPost("claim")]
    public Task<ActionResult<OASISResult<FoundersActivationStatus>>> Claim(ActivationRequest request) =>
        Execute(manager => manager.ClaimAsync(AvatarId, request.Email, request.Key, request.ClaimId));

    [HttpPost("finish")]
    public Task<ActionResult<OASISResult<FoundersActivationStatus>>> Finish(ActivationRequest request) =>
        Execute(manager => request.Activated.HasValue
            ? manager.FinishAsync(AvatarId, request.Email, request.ClaimId, request.Activated.Value)
            : Task.FromResult(new OASISResult<FoundersActivationStatus> { IsError = true, Message = "An explicit activation outcome is required." }));
}
