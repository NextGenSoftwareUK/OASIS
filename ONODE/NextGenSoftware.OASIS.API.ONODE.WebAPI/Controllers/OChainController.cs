using System;
using System.Collections.Generic;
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
        /// that does not. Consistent means that everything stored agrees with itself; notProven then says what that cannot show. Verified is
        /// only answered when knownRoot, or knownCommitment for a holon checked alone, is still the current one. Others: Broken, Suspect (a stamp was lost), Conflict (providers differ), Partial, Unprotected or Unavailable.
        /// includeReplicas also compares the copies on the other providers; it reports a conflict and never repairs one.
        /// includeAnchors also looks for each version's stamp in the anchor of its hour and asks the chain for it.
        /// knownCommitment is a commitment you saw earlier (64 hexadecimal characters): the answer is Broken when the history does not
        /// lead back to it, which is how a holon that was put back to an older version is found. knownRoot is a root you saw earlier;
        /// it sets rootChanged, because ordinary saves change the root too.
        /// Only callers who may read the holon can ask; holons below it that they cannot see are checked but not counted or named.
        /// </summary>
        [Authorize]
        [HttpGet("verify/{holonId}")]
        public async Task<OASISHttpResponseMessage<OChainVerification>> Verify(Guid holonId, [FromQuery] bool includeSubtree = true, [FromQuery] bool includeHistory = true, [FromQuery] bool includeReplicas = false, [FromQuery] bool includeAnchors = false, [FromQuery] string knownCommitment = null, [FromQuery] string knownRoot = null)
        {
            if (holonId == Guid.Empty) return OChainFailure<OChainVerification>(OChainException.RequestCode, "A holon id is required.");
            var manager = await ManagerAsync();
            if (manager == null) return OChainFailure<OChainVerification>("OCHAIN_UNAVAILABLE", null);
            var result = IsOChainWizard
                ? await manager.VerifyOChainAsync(holonId, includeSubtree, includeHistory, includeReplicas: includeReplicas, includeAnchors: includeAnchors, knownCommitment: knownCommitment, knownRoot: knownRoot)
                : await manager.VerifyOChainForAvatarAsync(holonId, AvatarId, includeSubtree, includeHistory, includeReplicas: includeReplicas, includeAnchors: includeAnchors, knownCommitment: knownCommitment, knownRoot: knownRoot);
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
            if (holonId == Guid.Empty || version < 0) return OChainFailure<OChainProof>(OChainException.RequestCode, "A holon id and a version of 0 or more are required.");
            var root = rootHolonId ?? Guid.Empty;
            var manager = await ManagerAsync();
            if (manager == null) return OChainFailure<OChainProof>("OCHAIN_UNAVAILABLE", null);
            var result = IsOChainWizard
                ? await manager.GetHolonProofAsync(holonId, version, root, includeContent)
                : await manager.GetHolonProofForAvatarAsync(holonId, AvatarId, version, root, includeContent);
            return result.IsError ? OChainFailure<OChainProof>(result.ErrorCode, result.Message) : HttpResponseHelper.FormatResponse(result, HttpStatusCode.OK, false);
        }

        /// <summary>
        /// Lists the anchors of one UTC hour (yyyyMMddHH): the batch root, how many holon versions it covers, and the transaction on
        /// each chain. An anchor names no holon and no avatar. The list is empty when the hour has no anchor.
        /// </summary>
        [Authorize]
        [HttpGet("anchors/{window}")]
        public async Task<OASISHttpResponseMessage<IReadOnlyList<OChainAnchor>>> GetAnchors(string window)
        {
            var manager = await ManagerAsync();
            return manager == null ? OChainFailure<IReadOnlyList<OChainAnchor>>("OCHAIN_UNAVAILABLE", null) : Answer(await manager.GetOChainAnchorsAsync(window));
        }

        /// <summary>Returns one anchor. checkChains also reads its transaction from the chain and compares the root.</summary>
        [Authorize]
        [HttpGet("anchor/{anchorId}")]
        public async Task<OASISHttpResponseMessage<OChainAnchor>> GetAnchor(Guid anchorId, [FromQuery] bool checkChains = false)
        {
            var manager = await ManagerAsync();
            return manager == null ? OChainFailure<OChainAnchor>("OCHAIN_UNAVAILABLE", null) : Answer(await manager.GetOChainAnchorAsync(anchorId, checkChains, HttpContext.RequestAborted));
        }

        /// <summary>
        /// Proves one saved version of a holon up to a root that is on a chain, and returns that anchor. Version 0 is the current
        /// version. Without anchorId the first hourly anchor that covers the version is used. With anchorId of an on-demand
        /// anchor, rootHolonId is the holon that was anchored (default: the holon itself).
        /// </summary>
        [Authorize]
        [HttpGet("anchor-proof/{holonId}/{version}")]
        public async Task<OASISHttpResponseMessage<OChainAnchorProof>> GetAnchorProof(Guid holonId, int version, [FromQuery] Guid? anchorId = null, [FromQuery] Guid? rootHolonId = null)
        {
            if (holonId == Guid.Empty || version < 0) return OChainFailure<OChainAnchorProof>(OChainException.RequestCode, "A holon id and a version of 0 or more are required.");
            var manager = await ManagerAsync();
            return manager == null ? OChainFailure<OChainAnchorProof>("OCHAIN_UNAVAILABLE", null)
                : Answer(await manager.GetHolonAnchorProofAsync(holonId, version, anchorId ?? Guid.Empty, rootHolonId ?? Guid.Empty, IsOChainWizard ? (Guid?)null : AvatarId));
        }

        /// <summary>
        /// Anchors a holon and everything below it on every configured chain now. Each chain charges a fee, so only a Wizard can
        /// ask. The answer waits until a block has it, which can take a minute. On EVM chains the status is Sent until that block is
        /// final, which can take 15 minutes or more; the retry route looks it up again.
        /// </summary>
        [Authorize(AvatarType.Wizard)]
        [HttpPost("anchor/{holonId}")]
        public async Task<OASISHttpResponseMessage<OChainAnchor>> AnchorNow(Guid holonId)
        {
            if (holonId == Guid.Empty) return OChainFailure<OChainAnchor>(OChainException.RequestCode, "A holon id is required.");
            var manager = await ManagerAsync();
            return manager == null ? OChainFailure<OChainAnchor>("OCHAIN_UNAVAILABLE", null) : Answer(await manager.AnchorHolonAsync(holonId, AvatarId));
        }

        /// <summary>
        /// Tries an anchor that is not final yet again. A sent transaction is looked up first and is sent again, for another fee, only
        /// when the chain does not have it ten minutes after the last send. Only a Wizard can ask, and the daily limit applies.
        /// </summary>
        [Authorize(AvatarType.Wizard)]
        [HttpPost("anchor/{anchorId}/retry")]
        public async Task<OASISHttpResponseMessage<OChainAnchor>> RetryAnchor(Guid anchorId)
        {
            if (anchorId == Guid.Empty) return OChainFailure<OChainAnchor>(OChainException.RequestCode, "An anchor id is required.");
            var manager = await ManagerAsync();
            return manager == null ? OChainFailure<OChainAnchor>("OCHAIN_UNAVAILABLE", null) : Answer(await manager.RetryOChainAnchorAsync(anchorId, AvatarId));
        }

        private OASISHttpResponseMessage<T> Answer<T>(OASISResult<T> result)
            => result.IsError ? OChainFailure<T>(result.ErrorCode, result.Message) : HttpResponseHelper.FormatResponse(result, HttpStatusCode.OK, false);

        private OASISHttpResponseMessage<T> OChainFailure<T>(string code, string message)
        {
            var status = code switch
            {
                OChainException.RequestCode => HttpStatusCode.BadRequest,
                OChainException.ForbiddenCode => HttpStatusCode.Forbidden,
                OASISResultErrorCodes.RecordNotFound or OChainException.HistoryCode or OChainException.NotInTreeCode or OChainException.NotAnchoredCode => HttpStatusCode.NotFound,
                OChainException.NotProtectedCode or OChainException.BrokenCode or OChainException.CycleCode or OChainException.AnchoringOffCode or OChainException.MainnetCode or OChainException.OffCode => HttpStatusCode.Conflict,
                OChainException.LimitCode => HttpStatusCode.TooManyRequests,
                OChainException.TooLargeCode => HttpStatusCode.RequestEntityTooLarge,
                _ => HttpStatusCode.ServiceUnavailable
            };
            Response.StatusCode = (int)status; // The status in the body alone would still go out as 200.
            // Provider errors can hold connection details, so an unexpected failure is not repeated to the caller.
            return HttpResponseHelper.FormatResponse(new OASISResult<T> { IsError = true, ErrorCount = 1, ErrorCode = code,
                Message = status == HttpStatusCode.ServiceUnavailable ? "OCHAIN could not read the holon from its storage provider. Try again shortly." : message }, status, false);
        }
    }
}
