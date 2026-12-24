using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using NextGenSoftware.OASIS.API.Core.Configuration;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Controllers
{
    /// <summary>
    /// WEB4 sandbox controls, on nodes that enable them (OASIS_SANDBOX=true); answers 404 everywhere else. Every
    /// control is scoped to the calling avatar, so the sandbox can run on a shared node without affecting other users.
    /// </summary>
    [Route("api/sandbox")]
    [ApiController]
    public class SandboxController : OASISControllerBase
    {
        private readonly Services.Sandbox.SandboxSubscriptionLifecycle subscriptions;

        public SandboxController(Services.Sandbox.SandboxSubscriptionLifecycle subscriptions) => this.subscriptions = subscriptions;
        /// <summary>The providers a demo avatar routes across (DNA OASIS.Sandbox.Providers), in the comma-separated form HyperDrive settings use.</summary>
        private static string SandboxProviders() => string.Join(", ", SandboxOptions.Providers());

        private static readonly Lazy<SandboxSessionLimiter> SessionLimiter = new Lazy<SandboxSessionLimiter>(SandboxOptions.CreateSessionLimiter);

        /// <summary>
        /// Creates a fresh, verified demo avatar for this visitor and signs it in. Sandbox avatars live only in the
        /// sandbox's own databases, so visitors can try everything without an OASIS account.
        /// </summary>
        [HttpPost("session")]
        public async Task<ActionResult<OASISResult<IAvatar>>> StartSession()
        {
            if (!ProviderFaultGate.IsEnabled)
                return NotFound();

            // The demo button is public, so cap how many avatars one address and the whole sandbox can create.
            if (!SessionLimiter.Value.TryAcquire(NextGenSoftware.OASIS.API.Core.Services.Hosting.ClientAddress.Of(HttpContext), out var limit))
                return StatusCode(429, new OASISResult<IAvatar> { IsError = true, Message = limit });

            string suffix = Convert.ToHexString(RandomNumberGenerator.GetBytes(4)).ToLowerInvariant();
            string username = $"{SandboxOptions.Current.DemoAvatarUsernamePrefix}{suffix}";
            string password = Convert.ToBase64String(RandomNumberGenerator.GetBytes(24));

            OASISResult<IAvatar> registerResult = await Program.AvatarManager.RegisterAsync("Explorer", "Sandbox", suffix,
                $"{username}@{SandboxOptions.Current.DemoAvatarEmailDomain}", password, username, AvatarType.User, OASISType.OASISAPIREST, suppressVerificationEmail: true);

            if (registerResult.IsError || registerResult.Result == null)
                return BadRequest(new OASISResult<IAvatar> { IsError = true, Message = $"Could not create a sandbox avatar: {registerResult.Message}" });

            IAvatar avatar = registerResult.Result;
            // The issued routing cohort is also returned to the demo page, so it can show exactly these stores.
            var sandboxProviders = SandboxProviders();
            OASISResult<Dictionary<string, object>> routing = AvatarHyperDriveSettings.Normalize(new Dictionary<string, object>
            {
                [AvatarHyperDriveSettings.AutoFailoverEnabled] = true,
                [AvatarHyperDriveSettings.AutoReplicationEnabled] = true,
                [AvatarHyperDriveSettings.AutoLoadBalancingEnabled] = true,
                [AvatarHyperDriveSettings.AutoFailoverProviders] = sandboxProviders,
                [AvatarHyperDriveSettings.AutoReplicationProviders] = sandboxProviders,
                [AvatarHyperDriveSettings.LoadBalancingProviders] = sandboxProviders
            }, provider => ProviderManager.Instance.GetStorageProvider(provider) != null);
            if (routing.IsError)
                return BadRequest(new OASISResult<IAvatar> { IsError = true, Message = $"This node cannot host the sandbox: {routing.Message}" });
            avatar.MetaData ??= new Dictionary<string, object>();
            avatar.MetaData[AvatarHyperDriveSettings.PreferencesKey] = new Dictionary<string, object> { [AvatarHyperDriveSettings.Category] = routing.Result };
            avatar.Verified = DateTime.UtcNow;
            avatar.VerificationToken = null;
            avatar.IsActive = true;
            OASISResult<IAvatar> saveResult = await Program.AvatarManager.SaveAvatarAsync(avatar);

            if (saveResult.IsError)
                return BadRequest(new OASISResult<IAvatar> { IsError = true, Message = $"Could not verify the sandbox avatar: {saveResult.Message}" });

            // Do not release a demo bearer before its configured CQL entitlement is durably recorded.
            // A failed issuance leaves the temporary avatar for the existing expiry sweep, with no token published.
            await subscriptions.ProvisionAsync(avatar, HttpContext.RequestAborted);

            OASISResult<IAvatar> authResult = await Program.AvatarManager.AuthenticateAsync(username, password, NextGenSoftware.OASIS.API.Core.Services.Hosting.ClientAddress.Of(HttpContext));

            if (authResult?.IsError == false)
            {
                authResult.MetaData ??= new Dictionary<string, string>();
                authResult.MetaData["sandboxRoutingProviders"] = sandboxProviders;
            }
            return CompleteSession(HttpContext, authResult);
        }

        // Publish neither bearer nor cookie until the same avatar has a complete
        // authenticated session. A later renewal must retain this identity.
        internal static ActionResult<OASISResult<IAvatar>> CompleteSession(
            Microsoft.AspNetCore.Http.HttpContext context, OASISResult<IAvatar> authenticated)
        {
            if (authenticated == null || authenticated.IsError || authenticated.Result == null)
                return new BadRequestObjectResult(new OASISResult<IAvatar> { IsError = true,
                    Message = $"Could not sign in the sandbox avatar: {authenticated?.Message}" });
            if (string.IsNullOrWhiteSpace(authenticated.Result.JwtToken) ||
                string.IsNullOrWhiteSpace(authenticated.Result.RefreshToken))
                return new ObjectResult(new OASISResult<IAvatar> { IsError = true,
                    ErrorCode = "AUTH_SESSION_INCOMPLETE", Message = "The demo session has no complete authentication credentials." })
                    { StatusCode = 503 };
            Helpers.AvatarSessionCookie.Append(context, authenticated.Result.RefreshToken);
            return new OkObjectResult(authenticated);
        }

        /// <summary>What deleting a demo session leaves behind on purpose.</summary>
        private static readonly string[] RetainedAfterDelete =
        {
            "Subscription record (retired by the sandbox expiry sweep)",
            "Subscription usage, billing and audit rows",
            "Access log events, where access logging is on",
            "Replication operation receipts and outbox history"
        };

        /// <summary>
        /// Deletes the calling demo avatar and every holon it created, from every sandbox database, without waiting for
        /// the expiry sweep. Only a sandbox demo avatar can be removed, and only by itself. Safe to call again after a
        /// part-way failure.
        /// </summary>
        [Authorize]
        [HttpDelete("session")]
        public async Task<ActionResult<OASISResult<SandboxSessionDeletion>>> DeleteSession()
        {
            if (!ProviderFaultGate.IsEnabled)
                return NotFound();

            foreach (var faulted in ProviderFaultGate.GetFaulted(AvatarId).Keys.ToList())
                ProviderFaultGate.Restore(AvatarId, faulted);
            var report = await Services.Sandbox.SandboxCleanupHostedService.CreateCleanup().RemoveNowAsync(AvatarId, HttpContext.RequestAborted);
            var deletion = new SandboxSessionDeletion
            {
                AvatarId = AvatarId,
                AvatarRemoved = report.AvatarsRemoved == 1,
                HolonsRemoved = report.HolonsRemoved,
                Failures = report.Failures,
                ProvidersSkipped = report.ProvidersSkipped.Select(provider => provider.ToString()).ToList(),
                Retained = RetainedAfterDelete
            };
            if (report.AvatarsRemoved + report.AvatarsKept == 0 && report.Failures.Count == 0)
                return NotFound(new OASISResult<SandboxSessionDeletion> { IsError = true, Result = deletion, Message = "No sandbox demo avatar matches this session." });
            if (!deletion.AvatarRemoved || report.Failures.Count > 0)
                return StatusCode(503, new OASISResult<SandboxSessionDeletion> { IsError = true, Result = deletion, Message = "The demo session was only partly deleted; call again to finish." });
            Helpers.AvatarSessionCookie.Clear(HttpContext);
            return Ok(new OASISResult<SandboxSessionDeletion>(deletion) { Message = "The demo avatar and its data were deleted." });
        }

        public sealed class SandboxSessionDeletion
        {
            public Guid AvatarId { get; set; }
            public bool AvatarRemoved { get; set; }
            public int HolonsRemoved { get; set; }
            public IReadOnlyList<string> Failures { get; set; }
            public IReadOnlyList<string> ProvidersSkipped { get; set; }
            public IReadOnlyList<string> Retained { get; set; }
        }

        /// <summary>Lists providers this avatar has taken offline and when each comes back.</summary>
        [Authorize]
        [HttpGet("faults")]
        public ActionResult<OASISResult<Dictionary<string, DateTime>>> GetFaults()
        {
            if (!ProviderFaultGate.IsEnabled)
                return NotFound();

            return Ok(new OASISResult<Dictionary<string, DateTime>>
            {
                Result = ProviderFaultGate.GetFaulted(AvatarId).ToDictionary(x => x.Key.ToString(), x => x.Value),
                Message = "Sandbox provider faults retrieved."
            });
        }

        /// <summary>Counts of this avatar's requests each offline provider has refused.</summary>
        [Authorize]
        [HttpGet("refusals")]
        public ActionResult<OASISResult<Dictionary<string, long>>> GetRefusals()
        {
            if (!ProviderFaultGate.IsEnabled)
                return NotFound();

            return Ok(new OASISResult<Dictionary<string, long>>
            {
                Result = ProviderFaultGate.GetRefusals(AvatarId).ToDictionary(x => x.Key.ToString(), x => x.Value),
                Message = "Sandbox provider refusals retrieved."
            });
        }

        /// <summary>Takes a provider offline for up to two minutes so HyperDrive must fail over.</summary>
        [Authorize]
        [HttpPost("providers/{providerType}/offline")]
        public ActionResult<OASISResult<DateTime>> TakeOffline(ProviderType providerType, [FromQuery] int? seconds = null)
        {
            if (!ProviderFaultGate.IsEnabled)
                return NotFound();

            if (!ProviderManager.Instance.GetAllRegisteredProviders().Any(x => x.ProviderType.Value == providerType))
                return BadRequest(new OASISResult<DateTime> { IsError = true, Message = $"{providerType} is not registered on the sandbox." });

            var sandbox = SandboxOptions.Current;
            TimeSpan duration = TimeSpan.FromSeconds(Math.Clamp(seconds ?? sandbox.ProviderOfflineDefaultSeconds,
                SandboxOptions.AtLeastOne(sandbox.ProviderOfflineMinimumSeconds, nameof(sandbox.ProviderOfflineMinimumSeconds)),
                SandboxOptions.AtLeastOne(sandbox.ProviderOfflineMaximumSeconds, nameof(sandbox.ProviderOfflineMaximumSeconds))));
            ProviderFaultGate.Fault(AvatarId, providerType, duration);

            return Ok(new OASISResult<DateTime>
            {
                Result = DateTime.UtcNow.Add(duration),
                Message = $"{providerType} is offline for your requests for {duration.TotalSeconds:0} seconds. Nobody else is affected."
            });
        }

        /// <summary>Brings a provider back online immediately.</summary>
        [Authorize]
        [HttpPost("providers/{providerType}/online")]
        public ActionResult<OASISResult<bool>> BringOnline(ProviderType providerType)
        {
            if (!ProviderFaultGate.IsEnabled)
                return NotFound();

            ProviderFaultGate.Restore(AvatarId, providerType);
            return Ok(new OASISResult<bool> { Result = true, Message = $"{providerType} is back online." });
        }
        /// <summary>Creates or loads the calling avatar's private teaching source.</summary>
        [Authorize]
        [HttpPost("native-demo")]
        public async Task<ActionResult<OASISResult<Dictionary<string, long>>>> SeedNativeDemo()
        {
            if (!ProviderFaultGate.IsEnabled)
                return NotFound();

            var shop = new Services.Sandbox.SandboxNativeDemoCatalogue(
                HolonManager.Instance, AvatarId, ProviderType.MongoDBOASIS);
            var result = await shop.SeedAsync(HttpContext.RequestAborted);
            return result.IsError ? BadRequest(result) : Ok(result);
        }
    }
}
