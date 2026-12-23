using System;
using System.Net;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Holons.OChain;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Helpers;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Models;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Controllers
{
    /// <summary>
    /// OCHAIN, the OASIS holon chain: checks that saved holons were not changed outside OASIS and proves what they contained.
    /// </summary>
    [ApiController]
    [Route("api/ochain")]
    public class OChainController : OASISControllerBase
    {
        private HolonManager _holonManager;

        public OChainController() { }

        internal OChainController(HolonManager manager) => _holonManager = manager ?? throw new ArgumentNullException(nameof(manager));

        // The same manager DataController reads holons with, so OCHAIN checks the records the API serves.
        private async Task<HolonManager> ManagerAsync()
        {
            if (_holonManager != null) return _holonManager;
            if (AdmittedStorageManagerAcquisition.TryCreate(() => OASISBootLoader.OASISBootLoader.OASISDNA, () => ProviderManager.Instance.CurrentStorageProvider,
                (provider, dna) => new HolonManager(null, dna, ProviderManager.Instance), out HolonManager admitted, admissionOnly: false))
                return _holonManager = admitted;
            var activated = await OASISBootLoader.OASISBootLoader.GetAndActivateDefaultStorageProviderAsync();
            return activated.IsError || activated.Result == null ? null : _holonManager = new HolonManager(activated.Result);
        }

        private bool IsOChainWizard => Avatar?.AvatarType?.Value == AvatarType.Wizard;

        /// <summary>
        /// Checks that a holon, everything below it and its saved versions still match their OCHAIN stamps, and names the first one
        /// that does not: Verified, Broken, Suspect (a stamp was lost), Conflict (providers differ), Partial, Unprotected or Unavailable.
        /// includeReplicas also compares the copies on the other providers; it reports a conflict and never repairs one.
        /// Only callers who may read the holon can ask; a holon below it that they cannot see is counted but not named.
        /// </summary>
        [Authorize]
        [HttpGet("verify/{holonId}")]
        public async Task<OASISHttpResponseMessage<OChainVerification>> Verify(Guid holonId, [FromQuery] bool includeSubtree = true, [FromQuery] bool includeHistory = true, [FromQuery] bool includeReplicas = false)
        {
            if (holonId == Guid.Empty) return OChainFailure<OChainVerification>("OCHAIN_REQUEST_INVALID", "A holon id is required.");
            var manager = await ManagerAsync();
            if (manager == null) return OChainFailure<OChainVerification>("OCHAIN_UNAVAILABLE", null);
            var result = IsOChainWizard
                ? await manager.VerifyOChainAsync(holonId, includeSubtree, includeHistory, includeReplicas: includeReplicas)
                : await manager.VerifyOChainForAvatarAsync(holonId, AvatarId, includeSubtree, includeHistory, includeReplicas: includeReplicas);
            return result.IsError ? OChainFailure<OChainVerification>(result.ErrorCode, result.Message) : HttpResponseHelper.FormatResponse(result, HttpStatusCode.OK, false);
        }

        /// <summary>
        /// Returns a proof that one saved version of a holon belongs to a subtree root. It can be checked without OASIS.
        /// Version 0 is the current version. rootHolonId is a holon above it (default: the holon itself).
        /// includeContent adds the hashed content, author and salt, and needs permission to read the whole holon.
        /// </summary>
        [Authorize]
        [HttpGet("proof/{holonId}/{version}")]
        public async Task<OASISHttpResponseMessage<OChainProof>> GetProof(Guid holonId, int version, [FromQuery] Guid? rootHolonId = null, [FromQuery] bool includeContent = false)
        {
            if (holonId == Guid.Empty || version < 0) return OChainFailure<OChainProof>("OCHAIN_REQUEST_INVALID", "A holon id and a version of 0 or more are required.");
            var root = rootHolonId ?? Guid.Empty;
            var manager = await ManagerAsync();
            if (manager == null) return OChainFailure<OChainProof>("OCHAIN_UNAVAILABLE", null);
            var result = IsOChainWizard
                ? await manager.GetHolonProofAsync(holonId, version, root, includeContent)
                : await manager.GetHolonProofForAvatarAsync(holonId, AvatarId, version, root, includeContent);
            return result.IsError ? OChainFailure<OChainProof>(result.ErrorCode, result.Message) : HttpResponseHelper.FormatResponse(result, HttpStatusCode.OK, false);
        }

        private static OASISHttpResponseMessage<T> OChainFailure<T>(string code, string message)
        {
            var status = code switch
            {
                "OCHAIN_REQUEST_INVALID" => HttpStatusCode.BadRequest,
                OChainException.ForbiddenCode => HttpStatusCode.Forbidden,
                OASISResultErrorCodes.RecordNotFound or OChainException.HistoryCode or OChainException.NotInTreeCode => HttpStatusCode.NotFound,
                OChainException.NotProtectedCode or OChainException.BrokenCode or OChainException.CycleCode => HttpStatusCode.Conflict,
                OChainException.TooLargeCode => HttpStatusCode.RequestEntityTooLarge,
                _ => HttpStatusCode.ServiceUnavailable
            };
            // Provider errors can hold connection details, so an unexpected failure is not repeated to the caller.
            return HttpResponseHelper.FormatResponse(new OASISResult<T> { IsError = true, ErrorCount = 1, ErrorCode = code,
                Message = status == HttpStatusCode.ServiceUnavailable ? "OCHAIN could not read the holon from its storage provider. Try again shortly." : message }, status, false);
        }
    }
}
