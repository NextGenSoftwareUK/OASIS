using System;
using NextGenSoftware.OASIS.API.Core.Services.Subscriptions;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Helpers;
using NextGenSoftware.OASIS.Common;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json;
using Stripe;
using OASISSub = NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class SubscriptionController : ControllerBase
    {
        private readonly IConfiguration _configuration;
        private readonly OASISSub.ISubscriptionService _subscriptionService;
        private readonly OASISSub.ISubscriptionUsageRepository _usageRepository;
        private readonly OASISSub.ISubscriptionBillingRepository _billingRepository;

        private readonly OASISSub.SubscriptionPlanCatalogue _planCatalogue;
        private readonly OASISSub.ISubscriptionBillingPortal _billingPortal;
        private readonly OASISSub.ISubscriptionCheckoutJournal _checkoutJournal;
        private readonly OASISSub.IPaidOverageStatementStore _overages;
        private readonly OASISSub.IPaidOverageGateway _overageGateway;
        private readonly OASISSub.PaidOverageBillingService _overageBilling;
        private readonly ILogger<SubscriptionController> _logger;
        private static System.Collections.Generic.IReadOnlyList<OASISSub.SubscriptionPlanDefinition> Plans => OASISSub.SubscriptionPlanCatalogue.Definitions;

        public SubscriptionController(IConfiguration configuration, OASISSub.ISubscriptionService subscriptionService, OASISSub.ISubscriptionUsageRepository usageRepository = null, OASISSub.ISubscriptionBillingRepository billingRepository = null, OASISSub.SubscriptionPlanCatalogue planCatalogue = null, OASISSub.ISubscriptionBillingPortal billingPortal = null, OASISSub.IPaidOverageStatementStore overages=null,OASISSub.IPaidOverageGateway overageGateway=null,OASISSub.PaidOverageBillingService overageBilling=null, ILogger<SubscriptionController> logger = null)
        {
            _logger = logger;
            _configuration = configuration;
            _subscriptionService = subscriptionService;
            _usageRepository = usageRepository;
            _billingRepository = billingRepository;
            _checkoutJournal = billingRepository as OASISSub.ISubscriptionCheckoutJournal;
            _planCatalogue = planCatalogue ?? new OASISSub.SubscriptionPlanCatalogue(new OASISSub.StripeSubscriptionPlanPriceReader(configuration));
            _billingPortal = billingPortal ?? new OASISSub.StripeSubscriptionBillingPortal(configuration);
            _overages=overages;_overageGateway=overageGateway;_overageBilling=overageBilling;
        }

        // ── Plans ────────────────────────────────────────────────────────────

        [HttpGet("plans")]
        public async Task<ActionResult> GetPlans()
        {
            try
            {
                var plans = await _planCatalogue.GetAllAsync(HttpContext?.RequestAborted ?? default);
                return Ok(new { Result = plans, IsError = false, Message = "Plans loaded successfully" });
            }
            catch (Exception ex) when (ex is StripeException || ex is InvalidOperationException)
            {
                // The provider's own text can name internal price ids and account state; it goes to the log, never the reply.
                _logger?.LogWarning(ex, "Subscription prices could not be read from the payment provider.");
                return StatusCode(503, new { IsError = true, ErrorCode = "SUBSCRIPTION_PRICES_UNAVAILABLE", Message = "Subscription prices are temporarily unavailable." });
            }
        }

        /// <summary>The retired counter route never authorizes or records usage.</summary>
        [HttpPost("authorize-request")]
        public ActionResult AuthorizeRequest([FromBody] AuthorizeSubscriptionRequest request) =>
            StatusCode(410, new { IsError = true, Code = "USAGE_PROTOCOL_REQUIRED", Message = "Use usage/authorize, usage/start and usage/settle with the shared WEB4 usage SDK." });

        /// <summary>Reserve against the authenticated avatar and independently authenticated consuming service.</summary>
        [Microsoft.AspNetCore.Authorization.Authorize]
        [HttpPost("usage/authorize")]
        public async Task<ActionResult> AuthorizeUsage([FromBody] UsageAuthorizationRequest request, [FromServices] OASISSub.IAppAccountRepository appAccounts = null)
        {
            var userId = GetCurrentUserId();
            if (string.IsNullOrEmpty(userId)) return Unauthorized(new { IsError = true, Message = "User not authenticated." });
            try
            {
                if (request == null) return BadRequest(new { IsError = true, Code = "INVALID_USAGE_AUTHORIZATION" });
                if (request.GrantId != null) return BadRequest(new { IsError = true, Code = "INVALID_USAGE_AUTHORIZATION", Message = "Delegated grants are only accepted on usage/authorize-delegated." });
                OASISSub.SubscriptionServiceIdentity.RequireService(HttpContext, _configuration, request.ConsumingService);
                // Optional app credentials (forwarded by the consuming service): the app's plan applies if it beats the user's own.
                var (app, appError) = await ResolveAppAsync(appAccounts);
                if (appError != null) return appError;
                var karma = await GetCurrentKarmaAsync(userId);
                var decision = app == null
                    ? await _subscriptionService.AuthorizeUsageAsync(userId, karma, request, HttpContext.RequestAborted)
                    : await _subscriptionService.AuthorizeUsageAsync(userId, karma, request, app, HttpContext.RequestAborted);
                return StatusCode(decision.StatusCode, decision);
            }
            catch (UnauthorizedAccessException ex) { return Unauthorized(new { IsError = true, Code = "SERVICE_IDENTITY_REQUIRED", ex.Message }); }
            catch (ArgumentException ex) { return BadRequest(new { IsError = true, Code = "INVALID_USAGE_AUTHORIZATION", ex.Message }); }
        }

        /// <summary>
        /// Reserve on behalf of the avatar that issued a delegated grant. Only the consuming service named on the grant may
        /// call this, authenticated by service identity; the avatar is resolved from the grant, never from the caller.
        /// </summary>
        [HttpPost("usage/authorize-delegated")]
        public async Task<ActionResult> AuthorizeDelegatedUsage([FromBody] UsageAuthorizationRequest request, [FromServices] OASISSub.IDelegatedUsageGrantRepository grants)
        {
            try
            {
                if (request == null || !Guid.TryParseExact(request.GrantId, "D", out _))
                    return BadRequest(new { IsError = true, StatusCode = 400, Code = "INVALID_USAGE_AUTHORIZATION", Message = "A canonical GrantId is required." });
                OASISSub.SubscriptionServiceIdentity.RequireService(HttpContext, _configuration, request.ConsumingService);
                var grant = await grants.GetGrantAsync(request.GrantId, HttpContext.RequestAborted);
                var decision = await _subscriptionService.AuthorizeUsageAsync(grant.UserId, await GetCurrentKarmaAsync(grant.UserId, HttpContext.RequestAborted), request, HttpContext.RequestAborted);
                return StatusCode(decision.StatusCode, decision);
            }
            catch (UnauthorizedAccessException ex) { return Unauthorized(new { IsError = true, StatusCode = 401, Code = "SERVICE_IDENTITY_REQUIRED", ex.Message }); }
            catch (ArgumentException ex) { return BadRequest(new { IsError = true, StatusCode = 400, Code = "INVALID_USAGE_AUTHORIZATION", ex.Message }); }
            catch (KeyNotFoundException ex) { return StatusCode(403, new { IsError = true, StatusCode = 403, Code = "GRANT_NOT_FOUND", ex.Message }); }
        }

        public sealed class DelegatedAllowanceRequest
        {
            public string GrantId { get; set; }
            public string ConsumingService { get; set; }
        }

        public sealed class DelegatedAllowanceResult
        {
            public string PlanId { get; set; }
            /// <summary>The most one reservation under this grant can still take this month; null when nothing limits it.</summary>
            public decimal? RemainingBudgetUsd { get; set; }
        }

        /// <summary>
        /// Internal, service identity only: the plan and remaining budget of the avatar behind an active delegated grant, so the
        /// consuming service can size a reservation before authorize-delegated. Nothing is reserved, and neither the avatar,
        /// the plan nor the budget is taken from the caller.
        /// </summary>
        [HttpPost("usage/allowance-delegated")]
        public async Task<ActionResult> GetDelegatedAllowance([FromBody] DelegatedAllowanceRequest request, [FromServices] OASISSub.IDelegatedUsageGrantRepository grants)
        {
            try
            {
                if (request == null || !Guid.TryParseExact(request.GrantId, "D", out _) || string.IsNullOrWhiteSpace(request.ConsumingService))
                    return BadRequest(new { IsError = true, StatusCode = 400, Code = "INVALID_USAGE_AUTHORIZATION", Message = "A canonical GrantId and ConsumingService are required." });
                string service = OASISSub.SubscriptionServiceIdentity.RequireService(HttpContext, _configuration, request.ConsumingService);
                var grant = await grants.GetGrantAsync(request.GrantId, HttpContext.RequestAborted);
                if (grant.ConsumingService != service || grant.RevokedAtUtc != null || grant.ExpiresAtUtc <= DateTime.UtcNow)
                    return StatusCode(403, new { IsError = true, StatusCode = 403, Code = "GRANT_NOT_ACTIVE", Message = "No active delegated grant for this service." });
                // Karma only raises the daily call limit, so it does not affect the plan or the budget returned here.
                var usage = await _subscriptionService.GetUsageSummaryAsync(grant.UserId, 0, HttpContext.RequestAborted);
                decimal remaining = Math.Min(grant.MaxOperationCostUsd, grant.MonthlyBudgetUsd - grant.MonthReservedCostUsd - grant.MonthSettledCostUsd);
                if (usage.MonthlyBudgetUsd > 0) remaining = Math.Min(remaining, usage.MonthlyBudgetRemainingUsd);
                return Ok(new DelegatedAllowanceResult { PlanId = usage.PlanId, RemainingBudgetUsd = Math.Max(0m, remaining) });
            }
            catch (UnauthorizedAccessException ex) { return Unauthorized(new { IsError = true, StatusCode = 401, Code = "SERVICE_IDENTITY_REQUIRED", ex.Message }); }
            catch (KeyNotFoundException ex) { return StatusCode(403, new { IsError = true, StatusCode = 403, Code = "GRANT_NOT_FOUND", ex.Message }); }
        }

        /// <summary>Issue a revocable, budget-capped delegated grant for one consuming service and an explicit endpoint list.</summary>
        [Microsoft.AspNetCore.Authorization.Authorize]
        [HttpPost("usage/grants")]
        public async Task<ActionResult> CreateUsageGrant([FromBody] CreateDelegatedUsageGrantRequest request, [FromServices] OASISSub.IDelegatedUsageGrantRepository grants)
        {
            var userId = GetCurrentUserId();
            if (string.IsNullOrEmpty(userId)) return Unauthorized(new { IsError = true, Message = "User not authenticated." });
            try { return Ok(await grants.CreateGrantAsync(userId, request, HttpContext.RequestAborted)); }
            catch (ArgumentException ex) { return BadRequest(new { IsError = true, Code = "INVALID_USAGE_GRANT", ex.Message }); }
            catch (OASISSub.SubscriptionUsageLimitException ex) { return StatusCode(ex.StatusCode, new { IsError = true, ex.Code, ex.Message }); }
        }

        [Microsoft.AspNetCore.Authorization.Authorize]
        [HttpGet("usage/grants")]
        public async Task<ActionResult> ListUsageGrants([FromServices] OASISSub.IDelegatedUsageGrantRepository grants)
        {
            var userId = GetCurrentUserId();
            if (string.IsNullOrEmpty(userId)) return Unauthorized(new { IsError = true, Message = "User not authenticated." });
            return Ok(await grants.ListGrantsAsync(userId, HttpContext.RequestAborted));
        }

        /// <summary>Stops new reservations immediately; reservations already executing still settle.</summary>
        [Microsoft.AspNetCore.Authorization.Authorize]
        [HttpPost("usage/grants/{grantId}/revoke")]
        public async Task<ActionResult> RevokeUsageGrant(string grantId, [FromServices] OASISSub.IDelegatedUsageGrantRepository grants)
        {
            var userId = GetCurrentUserId();
            if (string.IsNullOrEmpty(userId)) return Unauthorized(new { IsError = true, Message = "User not authenticated." });
            try { return Ok(await grants.RevokeGrantAsync(userId, grantId, HttpContext.RequestAborted)); }
            catch (KeyNotFoundException ex) { return NotFound(new { IsError = true, Code = "GRANT_NOT_FOUND", ex.Message }); }
        }

        /// <summary>Marks the durable execution boundary; a provider must never execute without this acknowledgement.</summary>
        [HttpPost("usage/start")]
        public async Task<ActionResult> StartUsage([FromBody] UsageStartRequest request)
        {
            try
            {
                if (request == null) return BadRequest(new { IsError = true, Code = "INVALID_USAGE_START" });
                OASISSub.SubscriptionServiceIdentity.RequireService(HttpContext, _configuration, request.ConsumingService);
                return Ok(await _usageRepository.StartAsync(request, HttpContext.RequestAborted));
            }
            catch (UnauthorizedAccessException ex) { return Unauthorized(new { IsError = true, Code = "SERVICE_IDENTITY_REQUIRED", ex.Message }); }
            catch (ArgumentException ex) { return BadRequest(new { IsError = true, Code = "INVALID_USAGE_START", ex.Message }); }
            catch (KeyNotFoundException ex) { return NotFound(new { IsError = true, Code = "USAGE_OPERATION_NOT_FOUND", ex.Message }); }
            catch (OASISSub.SubscriptionUsageConflictException ex) { return Conflict(new { IsError = true, Code = "OPERATION_ID_CONFLICT", ex.Message }); }
        }

        /// <summary>Service credentials authorize durable outbox delivery after the original avatar JWT expires.</summary>
        [HttpPost("usage/settle")]
        public Task<ActionResult> SettleUsage([FromBody] UsageSettlementRequest request)=>SettleUsageCore(request,false);

        /// <summary>Versioned native accounting contract. Older authorities must reject rather than ignore signed evidence.</summary>
        [HttpPost("usage/settle-native-v1")]
        public Task<ActionResult> SettleNativeUsage([FromBody] UsageSettlementRequest request)=>SettleUsageCore(request,true);

        private async Task<ActionResult> SettleUsageCore(UsageSettlementRequest request,bool nativeProtocol)
        {
            try
            {
                if (request == null) return BadRequest(new { IsError = true, Code = "INVALID_USAGE_SETTLEMENT" });
                OASISSub.SubscriptionServiceIdentity.RequireService(HttpContext, _configuration, request.ConsumingService);
                UsageSettlementProtocol.RequireMode(request,nativeProtocol);
                return Ok(await _subscriptionService.SettleUsageAsync(request.UserId, request, HttpContext.RequestAborted));
            }
            catch (UnauthorizedAccessException ex) { return Unauthorized(new { IsError = true, Code = "SERVICE_IDENTITY_REQUIRED", ex.Message }); }
            catch (ArgumentException ex) { return BadRequest(new { IsError = true, Code = "INVALID_USAGE_SETTLEMENT", ex.Message }); }
            catch (KeyNotFoundException ex) { return NotFound(new { IsError = true, Code = "USAGE_OPERATION_NOT_FOUND", ex.Message }); }
            catch (OASISSub.SubscriptionUsageConflictException ex) { return Conflict(new { IsError = true, Code = "OPERATION_ID_CONFLICT", ex.Message }); }
        }

        [Microsoft.AspNetCore.Authorization.Authorize]
        [HttpPost("usage/admin/corrections")]
        public async Task<ActionResult> CorrectUsage([FromBody] OASISSub.UsageCorrectionRequest request)
        {
            try
            {
                string actor = OASISSub.SubscriptionServiceIdentity.RequireAdministrator(HttpContext, _configuration);
                return Ok(await _usageRepository.CorrectAsync(actor, request, HttpContext.RequestAborted));
            }
            catch (UnauthorizedAccessException ex) { return StatusCode(403, new { IsError = true, Code = "ADMINISTRATOR_REQUIRED", ex.Message }); }
            catch (ArgumentException ex) { return BadRequest(new { IsError = true, Code = "INVALID_CORRECTION", ex.Message }); }
            catch (KeyNotFoundException ex) { return NotFound(new { IsError = true, Code = "USAGE_OPERATION_NOT_FOUND", ex.Message }); }
            catch (OASISSub.SubscriptionUsageConflictException ex) { return Conflict(new { IsError = true, Code = "CORRECTION_CONFLICT", ex.Message }); }
        }

        [Microsoft.AspNetCore.Authorization.Authorize]
        /// <summary>Platform exposure by month, holds awaiting an administrator, and the dry run for older holds.</summary>
        [HttpGet("usage/admin/platform-exposure")]
        public async Task<ActionResult> GetPlatformExposure([FromServices] OASISSub.IPlatformExposureStore exposure, [FromQuery] int months = 12)
        {
            try
            {
                OASISSub.SubscriptionServiceIdentity.RequireAdministrator(HttpContext, _configuration);
                return Ok(await exposure.GetPlatformExposureAsync(OASISSub.PlatformExposureRules.Current(), months, HttpContext.RequestAborted));
            }
            catch (UnauthorizedAccessException ex) { return StatusCode(403, new { IsError = true, Code = "ADMINISTRATOR_REQUIRED", ex.Message }); }
        }

        [HttpGet("usage/admin/migration/inventory")]
        public async Task<ActionResult> GetUsageMigrationInventory()
        {
            try
            {
                OASISSub.SubscriptionServiceIdentity.RequireAdministrator(HttpContext, _configuration);
                return Ok(await _usageRepository.GetMigrationInventoryAsync(HttpContext.RequestAborted));
            }
            catch (UnauthorizedAccessException ex) { return StatusCode(403, new { IsError = true, Code = "ADMINISTRATOR_REQUIRED", ex.Message }); }
        }

        [Microsoft.AspNetCore.Authorization.Authorize]
        [HttpPost("usage/admin/migration/opening-balance")]
        public async Task<ActionResult> ImportUsageOpeningBalance([FromBody] OASISSub.UsageOpeningBalanceManifest manifest)
        {
            try
            {
                string actor = OASISSub.SubscriptionServiceIdentity.RequireAdministrator(HttpContext, _configuration);
                OASISSub.UsageMigrationSignature.RequireApproval(manifest, actor, _configuration);
                return Ok(new { MigrationId = await _usageRepository.ImportOpeningBalanceAsync(actor, manifest, HttpContext.RequestAborted) });
            }
            catch (UnauthorizedAccessException ex) { return StatusCode(403, new { IsError = true, Code = "MIGRATION_APPROVAL_REQUIRED", ex.Message }); }
            catch (ArgumentException ex) { return BadRequest(new { IsError = true, Code = "INVALID_OPENING_BALANCE", ex.Message }); }
            catch (OASISSub.SubscriptionUsageConflictException ex) { return Conflict(new { IsError = true, Code = "MIGRATION_CONFLICT", ex.Message }); }
        }
        [Microsoft.AspNetCore.Authorization.Authorize]
        [HttpGet("usage/audit")]
        public async Task<ActionResult> GetUsageAudit([FromQuery] string beforeId = null, [FromQuery] int limit = 100)
        {
            var userId = GetCurrentUserId();
            if (string.IsNullOrEmpty(userId)) return Unauthorized(new { IsError = true, Message = "User not authenticated." });
            try { return Ok(await _usageRepository.GetAuditAsync(userId, beforeId, limit, HttpContext.RequestAborted)); }
            catch (ArgumentException ex) { return BadRequest(new { IsError = true, Code = "INVALID_AUDIT_CURSOR", ex.Message }); }
        }
        /// <summary>Returns authoritative subscription usage; plan and karma are never accepted from the caller.</summary>
        [Microsoft.AspNetCore.Authorization.Authorize]
        [HttpGet("usage/current")]
        public async Task<ActionResult> GetAuthoritativeUsage()
        {
            var userId = GetCurrentUserId();
            if (string.IsNullOrEmpty(userId)) return Unauthorized(new { IsError = true, Message = "User not authenticated." });
            return Ok(await _subscriptionService.GetUsageSummaryAsync(userId, await GetCurrentKarmaAsync(userId), HttpContext.RequestAborted));
        }

        /// <summary>Returns the authenticated avatar's operation projections; usage/audit returns immutable history.</summary>
        [Microsoft.AspNetCore.Authorization.Authorize]
        [HttpGet("usage/events")]
        public async Task<ActionResult> GetUsageEvents([FromQuery] int limit = 100)
        {
            var userId = GetCurrentUserId();
            if (string.IsNullOrEmpty(userId)) return Unauthorized(new { IsError = true, Message = "User not authenticated." });
            return Ok(await _subscriptionService.GetUsageEventsAsync(userId, limit, HttpContext.RequestAborted));
        }

        // ── Checkout ─────────────────────────────────────────────────────────

        [Microsoft.AspNetCore.Authorization.Authorize]
        [HttpPost("checkout/session")]
        public async Task<ActionResult> CreateCheckoutSession([FromBody] CreateCheckoutSessionRequest request)
        {
            if (request == null)
                return BadRequest(new { IsError = true, Message = "Request body required. Provide PlanId and optional SuccessUrl, CancelUrl." });
            if (!ModelState.IsValid)
                return BadRequest(new { IsError = true, Message = "Invalid request." });

            var plan = Plans.FirstOrDefault(p => p.Id == request.PlanId);
            if (plan == null)
                return BadRequest(new { IsError = true, Message = $"Unknown plan '{request.PlanId}'." });

            if (plan.IsContactSales)
                return BadRequest(new { IsError = true, Message = "Enterprise plan requires contacting sales." });

            string subscriberId=GetCurrentUserId();
            if (string.IsNullOrEmpty(subscriberId)) return Unauthorized(new { IsError=true, Message="User not authenticated." });
            var existing=await _subscriptionService.GetSubscriptionAsync(subscriberId);
            if (existing?.PlanId!="free" && !string.IsNullOrEmpty(existing?.StripeSubscriptionId) && existing.Status is not ("canceled" or "incomplete_expired"))
                return await BillingPortalResult(existing, request.SuccessUrl);

            if (_checkoutJournal != null &&
                (await _checkoutJournal.GetPendingCheckoutsAsync(subscriberId, HttpContext.RequestAborted)).Count != 0)
                return Conflict(new { IsError = true, ErrorCode = "CHECKOUT_ALREADY_PENDING",
                    Message = "Review your unfinished checkout before starting another payment or changing plan." });

            // Checked before anything is reserved: a malformed address or an unlisted return site must not leave a stuck checkout.
            if (!string.IsNullOrEmpty(request.CustomerEmail) &&
                (request.CustomerEmail.Length > 254 || !System.Net.Mail.MailAddress.TryCreate(request.CustomerEmail, out var customerEmail) || customerEmail.Address != request.CustomerEmail))
                return BadRequest(new { IsError = true, ErrorCode = "INVALID_CUSTOMER_EMAIL", Message = "Enter a valid email address." });
            foreach (string returnUrl in new[] { request.SuccessUrl, request.CancelUrl })
                if (returnUrl != null && !OASISSub.SubscriptionStripeConfiguration.IsAllowedReturnUrl(_configuration, returnUrl, allowRelativePath: plan.Id == "free"))
                    return BadRequest(new { IsError = true, ErrorCode = "RETURN_URL_NOT_ALLOWED", Message = "The return URL is not on an allowed site." });

            // Free/trial plan: provision immediately without Stripe
            if (plan.Id == "free")
            {
                var userId = GetCurrentUserId();
                if (string.IsNullOrEmpty(userId))
                    return Unauthorized(new { IsError = true, Message = "User not authenticated." });

                await _subscriptionService.UpsertSubscriptionAsync(new OASISSub.SubscriptionRecord
                {
                    UserId = userId,
                    PlanId = plan.Id,
                    StripeCustomerId = existing?.StripeCustomerId,
                    Status = "active",
                    CurrentPeriodStart = DateTime.UtcNow,
                    CurrentPeriodEnd = DateTime.UtcNow.AddYears(10)
                });
                var successUrl = request.SuccessUrl ?? "/";
                return Ok(new { IsError = false, Message = plan.Name + " plan activated.", SessionUrl = successUrl });
            }

            string operation = null;
            string journalAvatar = null;
            try
            {
                var secretKey = OASISSub.SubscriptionStripeConfiguration.SecretKey(_configuration);
                if (string.IsNullOrWhiteSpace(secretKey))
                    return StatusCode(500, new { IsError = true, Message = "Stripe not configured. Set STRIPE_SECRET_KEY environment variable." });

                var avatarId = GetCurrentUserId();
                if (!Guid.TryParseExact(avatarId, "D", out _)) return Unauthorized(new { IsError = true, Message = "An authenticated avatar is required for checkout." });
                var priceId = GetStripePriceId(plan.Id);
                if (string.IsNullOrWhiteSpace(priceId))
                    return StatusCode(500, new { IsError = true, Message = $"No Stripe Price ID configured for plan '{plan.Id}'. Set STRIPE_PRICE_{plan.Id.ToUpper()} environment variable." });

                var metadata = new Dictionary<string, string>
                {
                    ["avatar_id"] = avatarId,
                    ["plan_id"] = plan.Id,
                    ["oasis_ledger_scope"] = OASISSub.SubscriptionMongoConfiguration.DatabaseName(_configuration)
                };
                var options = new Stripe.Checkout.SessionCreateOptions
                {
                    PaymentMethodTypes = new List<string> { "card" },
                    LineItems = new List<Stripe.Checkout.SessionLineItemOptions>
                    {
                        new() { Price = priceId, Quantity = 1 }
                    },
                    Mode = "subscription",
                    SuccessUrl = CheckoutSuccessUrl(request.SuccessUrl ?? "https://oasisomniverse.one/checkout/success"),
                    CancelUrl = request.CancelUrl ?? "https://oasisomniverse.one/checkout/cancel",
                    Customer = existing?.StripeCustomerId,
                    CustomerEmail = string.IsNullOrEmpty(existing?.StripeCustomerId) ? request.CustomerEmail : null,
                    SubscriptionData = new Stripe.Checkout.SessionSubscriptionDataOptions { Metadata = metadata },
                    Metadata = metadata
                };

                if (_checkoutJournal == null)
                    return StatusCode(503, new { IsError = true, Message = "Durable checkout accounting is unavailable. No checkout was created." });
                operation = await _checkoutJournal.BeginCheckoutAsync(avatarId, plan.Id, HttpContext.RequestAborted);
                journalAvatar = avatarId;
                metadata["oasis_checkout_operation"] = operation;
                var service = new Stripe.Checkout.SessionService(StripeClient());
                // Once the operation is journaled the create and the recording of its session are not tied to the caller's connection: a client that
                // gives up mid-request must not leave a session at Stripe that the journal never learns about.
                var session = await service.CreateAsync(options,
                    new RequestOptions { IdempotencyKey = "oasis-checkout-" + operation }, System.Threading.CancellationToken.None);
                await _checkoutJournal.RecordCheckoutSessionAsync(avatarId, operation, session.Id, System.Threading.CancellationToken.None);

                return Ok(new CreateCheckoutSessionResponse
                {
                    IsError = false,
                    Message = "Checkout session created.",
                    SessionId = session.Id,
                    SessionUrl = session.Url
                });
            }
            catch (OASISSub.CheckoutReservationException conflict)
            {
                return Conflict(new { IsError = true, ErrorCode = conflict.Code, Message = conflict.Message });
            }
            catch (StripeException rejected) when (operation != null && IsDefiniteRejection(rejected))
            {
                // Stripe refused the request outright, so no session exists. Keep the reservation and the subscriber could never
                // check out, switch to the free plan or close the account.
                _logger?.LogWarning(rejected, "Stripe rejected the checkout request.");
                await _checkoutJournal.ReleaseCheckoutAsync(journalAvatar, operation, System.Threading.CancellationToken.None);
                return StatusCode(502, new { IsError = true, ErrorCode = "CHECKOUT_REJECTED", Message = "The payment provider could not start this checkout. Nothing was charged; you can try again." });
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Checkout could not be confirmed.");
                return StatusCode(500, new { IsError = true, Message = "Checkout could not be confirmed. Check My subscriptions before starting another checkout." });
            }
        }

        /// <summary>A 4xx answer from Stripe (other than a busy idempotency key or a rate limit) means the request was refused and nothing was created.</summary>
        private static bool IsDefiniteRejection(StripeException ex) =>
            (int)ex.HttpStatusCode is >= 400 and < 500 and not 409 and not 429;

        [Authorize]
        [HttpPost("billing/portal")]
        public async Task<ActionResult> CreateBillingPortal([FromBody] BillingPortalRequest request)
        {
            var userId=GetCurrentUserId();
            if(string.IsNullOrEmpty(userId))return Unauthorized();
            var record=await _subscriptionService.GetSubscriptionAsync(userId);
            if(string.IsNullOrEmpty(record?.StripeCustomerId))return BadRequest(new {IsError=true,Message="No Stripe billing account is linked to this subscriber."});
            return await BillingPortalResult(record,request?.ReturnUrl);
        }
        private async Task<ActionResult> BillingPortalResult(OASISSub.SubscriptionRecord record,string returnUrl)
        {
            if(!OASISSub.SubscriptionStripeConfiguration.IsAllowedReturnUrl(_configuration,returnUrl))
                return BadRequest(new {IsError=true,ErrorCode="RETURN_URL_NOT_ALLOWED",Message="An absolute return URL on an allowed site is required for Stripe billing management."});
            try
            {
                var session=await _billingPortal.CreateAsync(record,returnUrl,HttpContext.RequestAborted);
                return Ok(new {IsError=false,IsBillingPortal=true,SessionId=session.Id,SessionUrl=session.Url,Message="Manage the existing subscription in Stripe billing."});
            }
            catch(Exception ex) when(ex is StripeException || ex is InvalidOperationException)
            {
                _logger?.LogWarning(ex,"The Stripe billing portal could not be opened.");
                return StatusCode(503,new {IsError=true,ErrorCode="BILLING_PORTAL_UNAVAILABLE",Message="The billing portal is temporarily unavailable."});
            }
        }

        internal static string CheckoutSuccessUrl(string url)
        {
            int fragmentStart = url.IndexOf('#');
            string destination = fragmentStart < 0 ? url : url[..fragmentStart];
            string fragment = fragmentStart < 0 ? string.Empty : url[fragmentStart..];
            string separator = destination.Contains('?') ? "&" : "?";
            return destination + separator + "subscribed=1&session_id={CHECKOUT_SESSION_ID}" + fragment;
        }

        [Authorize]
        [HttpGet("checkout/session/{sessionId}")]
        public async Task<IActionResult> GetCheckoutSessionStatus(string sessionId)
        {
            string userId = GetCurrentUserId();
            if (!Guid.TryParseExact(userId, "D", out _)) return Unauthorized();
            if (string.IsNullOrWhiteSpace(sessionId) || !sessionId.StartsWith("cs_", StringComparison.Ordinal))
                return BadRequest(new { IsError=true, Message="A Stripe checkout session ID is required." });
            var service = CheckoutSessionService();
            if (service == null) return CheckoutProviderUnavailable();
            return await ReadCheckoutSessionStatusAsync(service, userId, sessionId);
        }

        [Authorize]
        [HttpGet("checkout/pending")]
        public async Task<IActionResult> GetPendingCheckouts()
        {
            var actor = GetCurrentUserId();
            if (!Guid.TryParseExact(actor, "D", out var id) || id == Guid.Empty) return Unauthorized();
            if (_checkoutJournal == null) return StatusCode(503, new { IsError = true, Message = "Checkout accounting is unavailable." });
            var pending = await _checkoutJournal.GetPendingCheckoutsAsync(actor, HttpContext.RequestAborted);
            return Ok(new { IsError = false, Result = pending.Select(row => new {
                row.OperationId, row.PlanId, row.RequestedAtUtc, HasProviderSession = row.StripeSessionId != null,
                ReconcileUrl = Url.Action(nameof(ReconcileCheckout), new { operationId = row.OperationId }) }) });
        }

        /// <summary>How long an unanswered checkout request can still produce a session: Stripe's idempotency window (24 hours) plus a margin.</summary>
        private static readonly TimeSpan UnresolvedCheckoutWindow = TimeSpan.FromHours(25);

        [Authorize]
        [HttpPost("checkout/operations/{operationId}/reconcile")]
        public async Task<IActionResult> ReconcileCheckout(string operationId)
        {
            var actor = GetCurrentUserId();
            if (!Guid.TryParseExact(actor, "D", out var actorId) || actorId == Guid.Empty) return Unauthorized();
            if (!Guid.TryParseExact(operationId, "D", out var operation) || operation == Guid.Empty)
                return BadRequest(new { IsError = true, Message = "A checkout operation identity is required." });
            if (_checkoutJournal == null) return StatusCode(503, new { IsError = true, Message = "Checkout accounting is unavailable." });
            var pending = (await _checkoutJournal.GetPendingCheckoutsAsync(actor, HttpContext.RequestAborted))
                .SingleOrDefault(row => row.OperationId == operationId);
            if (pending == null) return NotFound(new { IsError = true, Message = "No unresolved checkout belongs to this account and operation." });
            var service = CheckoutSessionService();
            if (service == null) return CheckoutProviderUnavailable();
            var sessionId = pending.StripeSessionId;
            if (sessionId == null)
            {
                Stripe.Checkout.Session match = null;
                var inspected = 0;
                await foreach (var candidate in service.ListAutoPagingAsync(new Stripe.Checkout.SessionListOptions {
                    Created = new DateRangeOptions { GreaterThanOrEqual = pending.RequestedAtUtc.AddMinutes(-1) }, Limit = 100
                }, cancellationToken: HttpContext.RequestAborted))
                {
                    if (++inspected > 1000)
                        return Conflict(new { IsError = true, Message = "Checkout reconciliation exceeded its bounded search. No new checkout was created." });
                    if (candidate.Metadata?.GetValueOrDefault("oasis_checkout_operation") != operationId) continue;
                    if (candidate.Metadata.GetValueOrDefault("avatar_id") != actor ||
                        candidate.Metadata.GetValueOrDefault("oasis_ledger_scope") != OASISSub.SubscriptionMongoConfiguration.DatabaseName(_configuration))
                        return Conflict(new { IsError = true, Message = "The checkout operation has conflicting account or ledger identity." });
                    if (match != null) return Conflict(new { IsError = true, Message = "Multiple Stripe sessions refer to this checkout operation. Reconciliation is required." });
                    match = candidate;
                }
                if (match == null)
                {
                    // Stripe keeps an idempotent request for 24 hours, so a request that was sent can no longer produce a session after that and
                    // nothing was found for it: the reservation is released so the account is not blocked for ever.
                    if (DateTime.UtcNow - pending.RequestedAtUtc > UnresolvedCheckoutWindow)
                    {
                        await _checkoutJournal.ReleaseCheckoutAsync(actor, operationId, System.Threading.CancellationToken.None);
                        return Conflict(new { IsError = true, ErrorCode = "CHECKOUT_RELEASED", Message = "No checkout was created for this attempt and it can no longer be created. The reservation was released; you can start a new checkout." });
                    }
                    return Conflict(new { IsError = true, Message = "The checkout outcome is still unconfirmed. No replacement checkout was created." });
                }
                sessionId = match.Id;
                await _checkoutJournal.RecordCheckoutSessionAsync(actor, operationId, sessionId, HttpContext.RequestAborted);
            }
            return await ReadCheckoutSessionStatusAsync(service, actor, sessionId, operationId);
        }

        [Authorize]
        [HttpPost("checkout/operations/{operationId}/cancel")]
        public async Task<IActionResult> CancelPendingCheckout(string operationId)
        {
            var actor = GetCurrentUserId();
            if (!Guid.TryParseExact(actor, "D", out var actorId) || actorId == Guid.Empty) return Unauthorized();
            if (!Guid.TryParseExact(operationId, "D", out var operation) || operation == Guid.Empty)
                return BadRequest(new { IsError = true, Message = "A checkout operation identity is required." });
            if (_checkoutJournal == null) return StatusCode(503, new { IsError = true, Message = "Checkout accounting is unavailable." });
            var pending = (await _checkoutJournal.GetPendingCheckoutsAsync(actor, HttpContext.RequestAborted))
                .SingleOrDefault(row => row.OperationId == operationId);
            if (pending == null) return NotFound(new { IsError = true, Message = "No unresolved checkout belongs to this account and operation." });
            if (pending.StripeSessionId == null)
                return Conflict(new { IsError = true, Message = "Reconcile the original checkout before cancelling it." });
            var service = CheckoutSessionService();
            if (service == null) return CheckoutProviderUnavailable();
            var canonical = await service.GetAsync(pending.StripeSessionId, cancellationToken: HttpContext.RequestAborted);
            if (!CheckoutBelongsToOperation(canonical, actor, operationId)) return Forbid();
            if (canonical.Status == "open")
            {
                var expired = await service.ExpireAsync(canonical.Id, cancellationToken: HttpContext.RequestAborted);
                if (expired.Id != canonical.Id || expired.Status != "expired" || !CheckoutBelongsToOperation(expired, actor, operationId))
                    throw new InvalidOperationException("Stripe did not acknowledge expiry of the selected checkout.");
                canonical = expired;
            }
            if (canonical.Status != "expired")
                return Conflict(new { IsError = true, Message = "This checkout is no longer open. Check its payment and subscription status before changing plan." });
            await CloseJournalledCheckoutAsync(actor, canonical);
            return Ok(new { IsError = false, IsSaved = true, Status = "expired", Message = "The original checkout is expired and its closure is recorded." });
        }

        private bool CheckoutBelongsToOperation(Stripe.Checkout.Session session, string actor, string operation) =>
            session.Metadata?.GetValueOrDefault("avatar_id") == actor &&
            session.Metadata?.GetValueOrDefault("oasis_checkout_operation") == operation &&
            session.Metadata?.GetValueOrDefault("oasis_ledger_scope") == OASISSub.SubscriptionMongoConfiguration.DatabaseName(_configuration);

        private Stripe.Checkout.SessionService CheckoutSessionService()
        {
            string secret = OASISSub.SubscriptionStripeConfiguration.SecretKey(_configuration);
            return string.IsNullOrWhiteSpace(secret) ? null : new Stripe.Checkout.SessionService(new StripeClient(secret));
        }

        private IActionResult CheckoutProviderUnavailable() => StatusCode(503, new
        {
            IsError = true,
            Code = "CHECKOUT_PROVIDER_UNAVAILABLE",
            Message = "Checkout verification is temporarily unavailable. Review the original checkout before trying another payment."
        });

        private async Task<IActionResult> ReadCheckoutSessionStatusAsync(Stripe.Checkout.SessionService service,
            string userId, string sessionId, string operationId = null)
        {
            Stripe.Checkout.Session session;
            try
            {
                session = await service.GetAsync(sessionId, cancellationToken: HttpContext.RequestAborted);
            }
            catch (StripeException ex) when (ex.HttpStatusCode == System.Net.HttpStatusCode.NotFound && ex.StripeError?.Code == "resource_missing")
            {
                return NotFound(new { IsError = true, Message = "The Stripe checkout session could not be found." });
            }
            if (IsOtherLedger(session.Metadata) || session.Metadata?.GetValueOrDefault("avatar_id") != userId) return Forbid();
            if (operationId != null && !CheckoutBelongsToOperation(session, userId, operationId))
                return Conflict(new { IsError = true, Message = "The canonical session does not match the checkout operation." });
            var record = await _subscriptionService.GetSubscriptionAsync(userId);
            bool activated = IsCheckoutActivated(session, record);
            if (activated || session.Status == "expired")
                await CloseJournalledCheckoutAsync(userId, session);
            return Ok(new { IsError=false, session.Status, session.PaymentStatus, SubscriptionStatus=record?.Status,
                Activated=activated, SessionId=session.Id, SessionUrl=session.Status == "open" ? session.Url : null,
                PlanId=session.Metadata?.GetValueOrDefault("plan_id"),
                CancelUrl=session.Status == "open" && session.Metadata?.GetValueOrDefault("oasis_checkout_operation") is string pendingOperation
                    ? Url.Action(nameof(CancelPendingCheckout), new { operationId = pendingOperation }) : null });
        }

        // ── Stripe Webhooks ──────────────────────────────────────────────────

        [HttpPost("webhooks/stripe")]
        public async Task<IActionResult> StripeWebhook()
        {
            string body;
            using (var reader = new System.IO.StreamReader(Request.Body))
                body = await reader.ReadToEndAsync();

            var webhookSecret = OASISSub.SubscriptionStripeConfiguration.WebhookSecret(_configuration);
            if (string.IsNullOrWhiteSpace(webhookSecret))
                return BadRequest("Webhook secret not configured.");

            var signature = Request.Headers["Stripe-Signature"].FirstOrDefault();
            if (string.IsNullOrEmpty(signature))
                return BadRequest("Missing Stripe-Signature header.");

            Event stripeEvent;
            try { stripeEvent = EventUtility.ConstructEvent(body, signature, webhookSecret, throwOnApiVersionMismatch: true); }
            catch (Exception ex) when (ex is StripeException || ex is JsonException || ex is ArgumentException)
            { return BadRequest(new { IsError = true, Code = "INVALID_STRIPE_WEBHOOK", Message = "The webhook signature or payload is invalid." }); }
            try
            {
                var diag = await HandleStripeEventAsync(stripeEvent, body);
                return Ok(new { processed = true, diag });
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "A signed Stripe event could not be processed.");
                return StatusCode(500, new { IsError = true, ErrorCode = "STRIPE_WEBHOOK_FAILED", Message = "The webhook event could not be processed." });
            }
        }

        private async Task<string> HandleStripeEventAsync(Event stripeEvent, string rawBody)
        {
            if (stripeEvent == null || string.IsNullOrWhiteSpace(stripeEvent.Type) || string.IsNullOrWhiteSpace(stripeEvent.Id))
                throw new InvalidOperationException("A signed Stripe event with a type and immutable event id is required.");
            string subscriptionId;
            string userId;
            Invoice invoice = null;
            switch (stripeEvent.Type)
            {
                case "checkout.session.expired":
                    var expiredCheckout = RequireStripeObject<Stripe.Checkout.Session>(stripeEvent);
                    if (IsOtherLedger(expiredCheckout.Metadata)) return "other_ledger_checkout";
                    if (expiredCheckout.Metadata?.ContainsKey("oasis_checkout_operation") != true) return "historical_checkout_expiry";
                    if (expiredCheckout.Status != "expired" ||
                        expiredCheckout.Metadata.GetValueOrDefault("oasis_ledger_scope") != OASISSub.SubscriptionMongoConfiguration.DatabaseName(_configuration) ||
                        !Guid.TryParseExact(expiredCheckout.Metadata.GetValueOrDefault("avatar_id"), "D", out var expiredActor) || expiredActor == Guid.Empty)
                        throw new InvalidOperationException("Signed checkout expiry has invalid account or ledger identity.");
                    await CloseJournalledCheckoutAsync(expiredActor.ToString("D"), expiredCheckout);
                    return "checkout_expiry_recorded";
                case "checkout.session.completed":
                    var checkout = RequireStripeObject<Stripe.Checkout.Session>(stripeEvent);
                    if (IsOtherLedger(checkout.Metadata)) return "other_ledger_checkout";
                    subscriptionId = checkout.SubscriptionId;
                    userId = checkout.Metadata?.GetValueOrDefault("avatar_id");
                    break;
                case "customer.subscription.created":
                case "customer.subscription.updated":
                case "customer.subscription.deleted":
                    var subscription = RequireStripeObject<Stripe.Subscription>(stripeEvent);
                    if (IsOtherLedger(subscription.Metadata)) return "other_ledger_subscription";
                    subscriptionId = subscription.Id;
                    userId = subscription.Metadata?.GetValueOrDefault("avatar_id");
                    if (string.IsNullOrEmpty(userId))
                        userId = (await _subscriptionService.GetSubscriptionByStripeSubscriptionIdAsync(subscription.Id))?.UserId;
                    break;
                case "invoice.paid":
                case "invoice.payment_succeeded":
                case "invoice.payment_failed":
                    invoice = RequireStripeObject<Invoice>(stripeEvent);
                    if (string.IsNullOrWhiteSpace(invoice.SubscriptionId))
                    {
                        if(invoice.Metadata?.GetValueOrDefault("oasis_usage_cost_basis")!=OASISSub.StripePaidOverageGateway.CostBasis)return "non_subscription_invoice";
                        if(invoice.Metadata?.GetValueOrDefault("oasis_ledger_scope")!=OASISSub.SubscriptionMongoConfiguration.DatabaseName(_configuration))return "other_ledger_overage_invoice";
                        var statementId=invoice.Metadata.GetValueOrDefault("oasis_overage_statement_id");
                        var statement=await _overages.GetStatementAsync(statementId,HttpContext.RequestAborted)
                            ?? throw new InvalidOperationException("Signed overage invoice has no immutable statement; retry after billing persistence.");
                        var canonicalInvoice=await _overageGateway.GetAsync(statement,invoice.Id,HttpContext.RequestAborted);
                        string sourceHash=Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(rawBody)));
                        await _overages.RecordInvoiceAsync(statement.Id,null,canonicalInvoice,stripeEvent.Id,sourceHash,HttpContext.RequestAborted);
                        return "overage_invoice_applied";
                    }
                    subscriptionId = invoice.SubscriptionId;
                    userId = (await _subscriptionService.GetSubscriptionByStripeSubscriptionIdAsync(subscriptionId))?.UserId;
                    if (string.IsNullOrEmpty(userId))
                    {
                        var invoiceSubscription = await new Stripe.SubscriptionService(StripeClient()).GetAsync(subscriptionId, cancellationToken: HttpContext.RequestAborted);
                        if (IsOtherLedger(invoiceSubscription.Metadata)) return "other_ledger_subscription_invoice";
                        userId = invoiceSubscription.Metadata?.GetValueOrDefault("avatar_id");
                    }
                    break;
                default: return "unhandled_" + stripeEvent.Type;
            }
            if (!Guid.TryParseExact(userId, "D", out _) || string.IsNullOrWhiteSpace(subscriptionId))
                throw new InvalidOperationException("Stripe subscription ownership has not been established; retry after its verified subscription metadata or legacy snapshot is available.");
            OASISSub.OrderRecord order = null;
            if (stripeEvent.Type is "invoice.paid" or "invoice.payment_succeeded")
            {
                if (invoice.Status != "paid" || !invoice.Paid || string.IsNullOrWhiteSpace(invoice.Currency))
                    throw new InvalidOperationException("A paid invoice with its actual Stripe amount and currency is required.");
                var invoicedPlans = Plans.Where(plan => invoice.Lines?.Data?.Any(line => line.Amount > 0 && line.Price?.Id == GetStripePriceId(plan.Id) && !string.IsNullOrEmpty(line.Price?.Id)) == true).ToList();
                order = new OASISSub.OrderRecord { UserId = userId, PlanId = invoicedPlans.Count == 1 ? invoicedPlans[0].Id : null, StripeInvoiceId = invoice.Id, Amount = OASISSub.StripeAmount.FromMinorUnits(invoice.AmountPaid, invoice.Currency),
                    Currency = invoice.Currency.ToUpperInvariant(), Status = "paid", Description = "Stripe subscription invoice", CreatedAt = invoice.Created,
                    HostedInvoiceUrl = invoice.HostedInvoiceUrl, InvoicePdfUrl = invoice.InvoicePdf };
            }
            string fingerprint = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(rawBody)));
            bool applied = await _billingRepository.ApplyStripeEventAsync(stripeEvent.Id, fingerprint, userId, stripeEvent.Created, async ct =>
            {
                var canonical = await new Stripe.SubscriptionService(StripeClient()).GetAsync(subscriptionId, cancellationToken: ct);
                if (IsOtherLedger(canonical.Metadata))
                    throw new InvalidOperationException("Canonical Stripe subscription belongs to a different billing ledger.");
                var matchingPlans = Plans.Where(plan => canonical.Items?.Data?.Any(item => item.Price?.Id == GetStripePriceId(plan.Id) && !string.IsNullOrEmpty(item.Price?.Id)) == true).ToList();
                if (matchingPlans.Count != 1) throw new InvalidOperationException("Canonical Stripe subscription must match exactly one configured OASIS plan price.");
                var canonicalOwner = canonical.Metadata?.GetValueOrDefault("avatar_id");
                if (!string.IsNullOrEmpty(canonicalOwner) && canonicalOwner != userId)
                    throw new InvalidOperationException("Canonical Stripe metadata does not match the established avatar owner.");

                return new OASISSub.SubscriptionRecord { UserId = userId, PlanId = matchingPlans[0].Id, Status = canonical.Status,
                    StripeCustomerId = canonical.CustomerId, StripeSubscriptionId = canonical.Id, StripeSubscriptionCreatedAtUtc = canonical.Created,
                    CurrentPeriodStart = canonical.CurrentPeriodStart, CurrentPeriodEnd = canonical.CurrentPeriodEnd, CancelAtPeriodEnd=canonical.CancelAtPeriodEnd, CreatedAt = canonical.Created };
            }, order, HttpContext.RequestAborted);
            if (stripeEvent.Type == "checkout.session.completed" && stripeEvent.Data.Object is Stripe.Checkout.Session completed &&
                completed.Metadata?.ContainsKey("oasis_checkout_operation") == true)
            {
                var persisted = await _subscriptionService.GetSubscriptionAsync(userId);
                if (IsCheckoutActivated(completed, persisted)) await CloseJournalledCheckoutAsync(userId, completed);
            }
            return applied ? "applied" : "already_applied";
        }

        private static bool IsCheckoutActivated(Stripe.Checkout.Session session, OASISSub.SubscriptionRecord record) =>
            session.Status == "complete" && (session.PaymentStatus is "paid" or "no_payment_required") &&
            record != null && record.StripeSubscriptionId == session.SubscriptionId && (record.Status is "active" or "trialing");

        private async Task CloseJournalledCheckoutAsync(string avatarId, Stripe.Checkout.Session session)
        {
            var operation = session.Metadata?.GetValueOrDefault("oasis_checkout_operation");
            // Sessions created before the journal protocol have no operation identity.
            if (operation == null) return;
            if (_checkoutJournal == null) throw new InvalidOperationException("Durable checkout accounting is unavailable.");
            await _checkoutJournal.CloseCheckoutAsync(avatarId, operation, session.Id, HttpContext.RequestAborted);
        }

        private bool IsOtherLedger(Dictionary<string, string> metadata)
        {
            var scope = metadata?.GetValueOrDefault("oasis_ledger_scope");
            return !string.IsNullOrEmpty(scope) && scope != OASISSub.SubscriptionMongoConfiguration.DatabaseName(_configuration);
        }

        private static T RequireStripeObject<T>(Event stripeEvent) where T : class =>
            stripeEvent.Data?.Object as T ?? throw new InvalidOperationException("Signed Stripe event contains an unexpected or incomplete object schema.");

        protected virtual IStripeClient StripeClient()
        {
            string secret = OASISSub.SubscriptionStripeConfiguration.SecretKey(_configuration);
            if (string.IsNullOrWhiteSpace(secret)) throw new InvalidOperationException("STRIPE_SECRET_KEY is required to read canonical subscription state.");
            return new StripeClient(secret);
        }
        // ── My Subscriptions ─────────────────────────────────────────────────

        [Authorize]
        [HttpGet("subscriptions/me")]
        public async Task<ActionResult> GetMySubscriptions()
        {
            var userId = GetCurrentUserId();
            if (string.IsNullOrEmpty(userId))
                return Unauthorized(new { IsError = true, Message = "User not authenticated." });

            var record = await _subscriptionService.GetSubscriptionAsync(userId);
            if (record == null)
                return Ok(new { Result = Array.Empty<object>(), IsError = false, Message = "No active subscription.", CheckoutRecovery = CheckoutRecoveryLinks() });

            var plan = Plans.FirstOrDefault(p => p.Id == record.PlanId);
            var result = new[]
            {
                new
                {
                    Id = record.StripeSubscriptionId ?? record.UserId,
                    record.PlanId,
                    PlanName = plan?.Name ?? record.PlanId,
                    Status = record.IsBillingAdmissionOpen ? record.Status : "closing",
                    RenewsOn = record.CancelAtPeriodEnd ? (DateTime?)null : record.CurrentPeriodEnd,
                    EndsOn = record.CancelAtPeriodEnd ? record.CurrentPeriodEnd : (DateTime?)null,
                    record.CancelAtPeriodEnd,
                    record.StripeCustomerId,
                    record.StripeSubscriptionId,
                    record.CurrentPeriodStart,
                    record.CurrentPeriodEnd,
                    record.PayAsYouGoEnabled,
                    record.CreatedAt
                }
            };

            return Ok(new { Result = result, IsError = false, Message = "Subscription loaded.", CheckoutRecovery = CheckoutRecoveryLinks() });
        }

        private object CheckoutRecoveryLinks() => _checkoutJournal == null ? null : new {
            Protocol = "checkout-journal-v1", PendingUrl = Url.Action(nameof(GetPendingCheckouts)) };

        /// <summary>How many NFTs the signed-in avatar may still mint this month.</summary>
        [Authorize]
        [HttpGet("mint-allowance")]
        public async Task<ActionResult> GetMyMintAllowance()
        {
            var report = await OASISSub.MintAllowanceReport.ForAsync(HttpContext?.Items["Avatar"] as NextGenSoftware.OASIS.API.Core.Interfaces.IAvatar);
            var body = new { report.Result, report.IsError, report.Message };
            return report.IsError ? StatusCode(503, body) : Ok(body);
        }

        // ── Orders ───────────────────────────────────────────────────────────

        [Authorize]
        [HttpGet("orders/me")]
        public async Task<ActionResult> GetMyOrders()
        {
            var userId = GetCurrentUserId();
            if (string.IsNullOrEmpty(userId))
                return Unauthorized(new { IsError = true, Message = "User not authenticated." });

            var orders = await _subscriptionService.GetOrdersAsync(userId);
            return Ok(new { Result = orders, IsError = false, Message = "Orders loaded." });
        }

        // ── Pay-as-you-go ────────────────────────────────────────────────────

        [Authorize]
        [HttpPost("toggle-pay-as-you-go")]
        public async Task<IActionResult> TogglePayAsYouGo([FromBody] TogglePayAsYouGoRequest request)
        {
            if (request == null)
                return BadRequest(new { IsError = true, Message = "Request body required." });

            var userId = GetCurrentUserId();
            if (string.IsNullOrEmpty(userId))
                return Unauthorized(new { IsError = true, Message = "User not authenticated." });

            if(request.Enabled)
            {
                if(string.IsNullOrWhiteSpace(request.PricingVersion) || string.IsNullOrWhiteSpace(request.PricingSha256) || request.MonthlyLimitUsd<0.50m || request.MonthlyLimitUsd>1000000m)
                    return BadRequest(new {IsError=true,Code="OVERAGE_CONSENT_REQUIRED",Message="Review the published USD prices and choose a monthly spending cap before enabling paid overages."});
                try
                {
                    var prices=OASISSub.PaidOveragePricing.Load();
                    if(request.PricingVersion!=prices.Version || request.PricingSha256!=prices.PricingSha256)return Conflict(new {IsError=true,Code="OVERAGE_TERMS_CHANGED",Message="Review the current overage prices."});
                    var record=await _subscriptionService.GetSubscriptionAsync(userId);
                    if(string.IsNullOrWhiteSpace(record?.StripeSubscriptionId))return BadRequest(new {IsError=true,Message="An active paid Stripe subscription is required."});
                    prices.Rate(record.PlanId);
                    await _overageGateway.VerifyPaymentReadyAsync(record,HttpContext.RequestAborted);
                    await _billingRepository.SetPaidOverageConsentAsync(userId,OASISSub.PersonalBillingPayerSnapshot.AfterVerification(record,DateTime.UtcNow),prices.Version,request.PricingSha256,request.MonthlyLimitUsd,HttpContext.RequestAborted);
                }
                catch(OASISSub.SubscriptionUsageConflictException ex){return Conflict(new {IsError=true,ex.Message});}
                catch(StripeException ex)
                {
                    _logger?.LogWarning(ex,"The payment method could not be verified with Stripe.");
                    return BadRequest(new {IsError=true,ErrorCode="PAYMENT_METHOD_UNVERIFIED",Message="The payment method could not be verified with the payment provider."});
                }
                catch(Exception ex) when(ex is InvalidOperationException || ex is ArgumentException)
                {return BadRequest(new {IsError=true,ex.Message});}
            }
            else await _subscriptionService.SetPayAsYouGoAsync(userId,false);

            return Ok(new
            {
                IsError = false,
                Success = true,
                PayAsYouGoEnabled = request.Enabled,
                Message = request.Enabled ? "USD paid overages enabled with the agreed spending cap." : "Paid overages disabled for future operations; existing authorized charges remain payable."
            });
        }

        [Authorize]
        [HttpGet("overages/statements")]
        public async Task<ActionResult> GetOverageStatements()
        {
            var user=GetCurrentUserId();if(string.IsNullOrWhiteSpace(user))return Unauthorized();
            return Ok((await _overages.GetStatementsAsync(user,100,HttpContext.RequestAborted))
                .Select(PersonalOverageStatementView.From).ToArray());
        }
        [Authorize]
        [HttpGet("overages/admin/statements")]
        public async Task<ActionResult> GetOverageStatementsAdmin([FromQuery]string userId=null)
        {
            try {OASISSub.SubscriptionServiceIdentity.RequireAdministrator(HttpContext,_configuration);}
            catch(UnauthorizedAccessException){return StatusCode(403);}
            return Ok(await _overages.GetStatementsAsync(userId,100,HttpContext.RequestAborted));
        }
        [Authorize]
        [HttpPost("overages/pay-now")]
        public async Task<ActionResult> PayOveragesNow([FromBody]PayOveragesRequest request)
        {
            var user=GetCurrentUserId();if(string.IsNullOrWhiteSpace(user))return Unauthorized();
            if(request==null || (request.BillingRequestId==null)==(request.StatementId==null) ||
                request.StatementId!=null && request.Month!=null || request.StatementId==null &&
                (!Guid.TryParseExact(request.BillingRequestId,"D",out var billingId) || billingId==Guid.Empty))
                return BadRequest(new {IsError=true,Message="Choose a unique billing request UUID or one existing statement without changing its month."});
            try
            {
                var statement=request.StatementId==null
                    ? await _overages.PrepareAsync(user,request.Month ?? DateTime.UtcNow.ToString("yyyy-MM",System.Globalization.CultureInfo.InvariantCulture),request.BillingRequestId,HttpContext.RequestAborted)
                    : await _overages.GetStatementForSubscriberAsync(user,request.StatementId,HttpContext.RequestAborted);
                if(statement==null)return Ok(new {IsError=false,NoCharges=true,Message="There are no uninvoiced paid overages."});
                return Ok(new {IsError=false,NoCharges=false,
                    Statement=PersonalOverageStatementView.From(await _overageBilling.CollectAsync(statement,HttpContext.RequestAborted,retryPayment:request.StatementId!=null))});
            }
            catch(KeyNotFoundException){return NotFound(new {IsError=true,Message="The subscriber billing statement was not found."});}
            catch(Exception ex) when(ex is ArgumentException || ex is FormatException || ex is OASISSub.SubscriptionUsageConflictException)
            {return BadRequest(new {IsError=true,ex.Message});}
            catch(Exception ex) when(ex is not OperationCanceledException)
            {return StatusCode(503,new {IsError=true,Message="Overage collection is pending. Reuse the same billing request to check its status."});}
        }
        [System.Text.Json.Serialization.JsonConverter(typeof(OASISSub.PersonalPayOveragesRequestJsonConverter))]
        public sealed class PayOveragesRequest {public string BillingRequestId {get;set;} public string Month {get;set;} public string StatementId {get;set;}}

        // Subscriber responses retain display fields and exclude private Stripe routing, leases and internal errors.
        private sealed record PersonalOverageStatementView(string Id,string Month,long AmountMinorUsd,string State,
            bool PaymentFailed,string HostedInvoiceUrl,DateTime CreatedAtUtc)
        {
            public static PersonalOverageStatementView From(OASISSub.PaidOverageStatement statement) =>
                new(statement.Id,statement.Month,statement.AmountMinorUsd,statement.State,statement.PaymentFailed,
                    statement.HostedInvoiceUrl,statement.CreatedAtUtc);
        }

        [HttpGet("overages/prices")]
        public ActionResult GetPaidOveragePrices() => Ok(OASISSub.PaidOveragePricing.Load());

        // ── Usage ─────────────────────────────────────────────────────────────

        [Authorize]
        [HttpGet("usage")]
        public async Task<IActionResult> GetUsage()
        {
            var userId = GetCurrentUserId();
            if (string.IsNullOrEmpty(userId))
                return Unauthorized(new { IsError = true, Message = "User not authenticated." });

            var now = DateTime.UtcNow;
            var month = new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc);
            var ledgerTask = _usageRepository.GetAggregateForPeriodAsync(userId, month, HttpContext.RequestAborted);
            var recordTask = _subscriptionService.GetSubscriptionAsync(userId);
            await Task.WhenAll(ledgerTask, recordTask);
            var ledger = await ledgerTask;
            var record = await recordTask;
            var requests = ledger.MonthlyRequests;
            var planId = record?.PlanId ?? "free";
            var plan = Plans.FirstOrDefault(p => p.Id == planId);
            var limit = plan?.MaxRequestsPerMonth ?? 1000;

            return Ok(new
            {
                currentMonth = new
                {
                    requests,
                    limit,
                    remaining = limit < 0 ? -1 : Math.Max(0, limit - requests),
                    overage = limit < 0 ? 0 : Math.Max(0, requests - limit)
                },
                payAsYouGoEnabled = OASISSub.PaidOveragePricing.HasConsent(record),
                payAsYouGoAvailable = record?.StripeSubscriptionId != null && record.Status is "active" or "trialing",
                hasBoundPersonalConsent = OASISSub.PersonalChargeConsent.HasBoundTerms(record),
                paidOverageTermsSha256 = record?.PaidOverageTermsSha256,
                paidOverageTermsVersion = record?.PaidOverageTermsVersion,
                monthlyOverageLimitUsd = record?.MonthlyOverageLimitUsd ?? 0,
                overagePaymentBlocked = record?.OveragePaymentBlocked ?? false,
                includedAiBudgetUsd = OASISSub.SubscriptionService.GetUsagePolicy(planId,0).MonthlyBudgetUsd,
                overageCharges = new
                {
                    currentMonth = ledger.SettledOverageUsd,
                    reservedUsd = ledger.ReservedOverageUsd,
                    isSupported = true,
                    currency = "USD"
                },
                subscription = new
                {
                    planId,
                    planName = plan?.Name ?? planId,
                    status = record?.Status ?? "free",
                    currentPeriodStart = record?.CurrentPeriodStart,
                    currentPeriodEnd = record?.CurrentPeriodEnd
                }
            });
        }

        // ── HyperDrive ───────────────────────────────────────────────────────

        [Authorize]
        [HttpPost("update-hyperdrive-config")]
        public async Task<ActionResult<OASISResult<bool>>> UpdateHyperDriveConfig([FromBody] UpdateHyperDriveConfigRequest request)
        {
            if (request == null)
                return BadRequest(new OASISResult<bool> { IsError = true, Message = "Request body required." });

            // This endpoint changes server-wide DNA, never a subscriber's purchased plan.
            try { OASISSub.SubscriptionServiceIdentity.RequireAdministrator(HttpContext, _configuration); }
            catch (UnauthorizedAccessException ex)
            { return StatusCode(403, new OASISResult<bool> { IsError = true, Message = ex.Message }); }
            try
            {
                var dna = OASISDNAManager.OASISDNA.OASIS;
                if (dna != null)
                {
                    dna.SubscriptionConfig.PlanType = request.PlanType;
                    dna.SubscriptionConfig.PayAsYouGoEnabled = request.PayAsYouGoEnabled;

                    var limits = HyperDriveLimitsFor(request.PlanType);
                    dna.SubscriptionConfig.MaxReplicationsPerMonth = limits.MaxReplications;
                    dna.SubscriptionConfig.MaxFailoversPerMonth = limits.MaxFailovers;
                    dna.SubscriptionConfig.MaxStorageGB = limits.MaxStorageGB;
                    dna.SubscriptionConfig.CostPerReplication = limits.CostPerReplication;
                    dna.SubscriptionConfig.CostPerFailover = limits.CostPerFailover;
                    dna.SubscriptionConfig.CostPerGB = limits.CostPerGB;

                    bool freeOnly = request.PlanType == "free" || request.PlanType == "Free";
                    dna.ReplicationRules.FreeProvidersOnly = freeOnly;
                    dna.ReplicationRules.CostThreshold = freeOnly ? 0 : limits.CostThreshold;
                    dna.FailoverRules.FreeProvidersOnly = freeOnly;
                    dna.FailoverRules.CostThreshold = freeOnly ? 0 : limits.CostThreshold;

                    await OASISDNAManager.SaveDNAAsync();
                }

                return Ok(new OASISResult<bool> { Result = true, Message = "HyperDrive configuration updated." });
            }
            catch (Exception ex)
            {
                return BadRequest(new OASISResult<bool> { IsError = true, Message = ex.Message, Exception = ex });
            }
        }

        [Authorize]
        [HttpGet("hyperdrive-usage")]
        public async Task<ActionResult<OASISResult<HyperDriveUsageDto>>> GetHyperDriveUsage()
        {
            var userId = GetCurrentUserId();
            var dna = OASISDNAManager.OASISDNA.OASIS;
            var config = dna?.SubscriptionConfig ?? new SubscriptionConfig();

            var now = DateTime.UtcNow;
            var usage = string.IsNullOrEmpty(userId)
                ? new OASISSub.UsageRecord()
                : await _subscriptionService.GetUsageAsync(userId, now.Year, now.Month);

            var dto = new HyperDriveUsageDto
            {
                PlanType = config.PlanType,
                PayAsYouGoEnabled = config.PayAsYouGoEnabled,
                CurrentUsage = new System.Collections.Generic.Dictionary<string, long>
                {
                    { "Replications", 0 },
                    { "Failovers", 0 },
                    { "StorageGB", (long)usage.StorageUsedGB },
                    { "Requests", usage.RequestCount }
                },
                Limits = new System.Collections.Generic.Dictionary<string, int>
                {
                    { "Replications", config.MaxReplicationsPerMonth },
                    { "Failovers", config.MaxFailoversPerMonth },
                    { "StorageGB", config.MaxStorageGB },
                    { "Requests", Plans.FirstOrDefault(p => p.Id == config.PlanType.ToLower())?.MaxRequestsPerMonth ?? 1000 }
                },
                Costs = new System.Collections.Generic.Dictionary<string, decimal>
                {
                    { "PerReplication", config.CostPerReplication },
                    { "PerFailover", config.CostPerFailover },
                    { "PerGB", config.CostPerGB }
                }
            };

            return Ok(new OASISResult<HyperDriveUsageDto> { Result = dto, Message = "HyperDrive usage retrieved." });
        }

        [Authorize]
        [HttpPost("check-hyperdrive-quota")]
        public async Task<ActionResult<OASISResult<QuotaCheckResult>>> CheckHyperDriveQuota([FromBody] QuotaCheckRequest request)
        {
            if (request == null)
                return BadRequest(new OASISResult<QuotaCheckResult> { IsError = true, Message = "Request body required." });

            var dna = OASISDNAManager.OASISDNA.OASIS;
            var config = dna?.SubscriptionConfig ?? new SubscriptionConfig();
            var limits = HyperDriveLimitsFor(config.PlanType);

            var userId = GetCurrentUserId();
            var now = DateTime.UtcNow;
            var usage = string.IsNullOrEmpty(userId)
                ? new OASISSub.UsageRecord()
                : await _subscriptionService.GetUsageAsync(userId, now.Year, now.Month);

            int currentUsage = request.OperationType switch
            {
                "Requests" => (int)Math.Min(usage.RequestCount, int.MaxValue),
                _ => 0
            };
            int limit = request.OperationType switch
            {
                "Replications" => limits.MaxReplications,
                "Failovers" => limits.MaxFailovers,
                "Storage" or "StorageGB" => limits.MaxStorageGB,
                "Requests" => Plans.FirstOrDefault(p => p.Id == config.PlanType.ToLower())?.MaxRequestsPerMonth ?? 1000,
                _ => 0
            };

            var result = new QuotaCheckResult
            {
                CanProceed = currentUsage < limit || limit < 0,
                CurrentUsage = currentUsage,
                Limit = limit,
                Remaining = limit < 0 ? int.MaxValue : Math.Max(0, limit - currentUsage),
                WouldExceedQuota = limit >= 0 && currentUsage >= limit,
                RequiresPayAsYouGo = limit >= 0 && currentUsage >= limit && config.PayAsYouGoEnabled,
                EstimatedCost = currentUsage >= limit ? GetEstimatedCost(request.OperationType, config) : 0
            };

            return Ok(new OASISResult<QuotaCheckResult> { Result = result, Message = "Quota check complete." });
        }

        // ── Helpers ──────────────────────────────────────────────────────────

        /// <summary>No app headers: (null, null). Valid: the app. Present but invalid, partial, disabled or unsupported: a 401.</summary>
        private async Task<(OASISSub.AppAccountRecord App, ActionResult Error)> ResolveAppAsync(OASISSub.IAppAccountRepository appAccounts)
        {
            var headers = Request.Headers;
            if (!headers.ContainsKey(OASISSub.AppAccountRules.AppIdHeader) && !headers.ContainsKey(OASISSub.AppAccountRules.AppKeyHeader))
                return (null, null);
            var app = appAccounts == null ? null : await OASISSub.VerifiedAppIdentity.VerifyOncePerRequestAsync(HttpContext, appAccounts, HttpContext.RequestAborted);
            return app != null ? (app, null)
                : (null, Unauthorized(new { IsError = true, Code = "APP_CREDENTIAL_INVALID", Message = "The app credential is invalid or the app account is disabled." }));
        }

        private string GetCurrentUserId()
        {
            if (User?.Identity?.IsAuthenticated != true) return null;
            string claim = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value ?? User.FindFirst("sub")?.Value;
            if (!Guid.TryParseExact(claim, "D", out var authenticatedId)) return null;
            if (HttpContext.Items.TryGetValue("Avatar", out var value) && value is IAvatar avatar && avatar.Id != authenticatedId) return null;
            return authenticatedId.ToString("D");
        }
        internal static async Task<int> GetCurrentKarmaAsync(string userId, System.Threading.CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!Guid.TryParse(userId, out var avatarId)) return 0;
            var result = await Program.AvatarManager.LoadAvatarDetailAsync(avatarId);
            cancellationToken.ThrowIfCancellationRequested();
            if (result.IsError || result.Result == null)
                throw new InvalidOperationException($"Unable to load authoritative karma for subscription usage: {result.Message}");
            return result.Result.Karma > int.MaxValue ? int.MaxValue : (int)Math.Max(0, result.Result.Karma);
        }

        private static HyperDriveLimits HyperDriveLimitsFor(string planType) => planType?.ToLower() switch
        {
            "bronze" or "basic" => new HyperDriveLimits { MaxReplications = 1000, MaxFailovers = 100, MaxStorageGB = 1, CostThreshold = 10, CostPerReplication = 0.01m, CostPerFailover = 0.05m, CostPerGB = 0.10m },
            "silver" or "pro" => new HyperDriveLimits { MaxReplications = 10_000, MaxFailovers = 1000, MaxStorageGB = 10, CostThreshold = 50, CostPerReplication = 0.005m, CostPerFailover = 0.025m, CostPerGB = 0.05m },
            "gold" => new HyperDriveLimits { MaxReplications = 100_000, MaxFailovers = 10_000, MaxStorageGB = 100, CostThreshold = 100, CostPerReplication = 0.002m, CostPerFailover = 0.01m, CostPerGB = 0.02m },
            "enterprise" => new HyperDriveLimits { MaxReplications = int.MaxValue, MaxFailovers = int.MaxValue, MaxStorageGB = int.MaxValue, CostThreshold = 0, CostPerReplication = 0.001m, CostPerFailover = 0.005m, CostPerGB = 0.01m },
            _ => new HyperDriveLimits { MaxReplications = 100, MaxFailovers = 10, MaxStorageGB = 0, CostThreshold = 0 }
        };

        private static decimal GetEstimatedCost(string operationType, SubscriptionConfig config) => operationType switch
        {
            "Replications" => config.CostPerReplication,
            "Failovers" => config.CostPerFailover,
            "Storage" or "StorageGB" => config.CostPerGB,
            _ => 0m
        };

        /// <summary>
        /// Looks up the Stripe Price ID for a plan from env vars or OASISDNA config.
        /// Env vars take priority: STRIPE_PRICE_BRONZE, STRIPE_PRICE_SILVER, STRIPE_PRICE_GOLD, STRIPE_PRICE_ENTERPRISE.
        /// Set these in Railway (production) or OASISDNA.json Stripe section (local dev).
        /// Get Price IDs from: Stripe Dashboard → Products → your plan → Pricing → copy price_xxx.
        /// </summary>
        private string GetStripePriceId(string planId)
        {
            return OASISSub.SubscriptionStripeConfiguration.PriceId(_configuration, planId);
        }

        // ── OLD: auto-create Stripe Products/Prices on first checkout ──────────
        // Replaced by GetStripePriceId() above. Kept for reference — the new approach
        // requires Price IDs to be set explicitly in config, giving full control over
        // the Stripe product catalogue (no accidental duplicates, matches NFT Founders pattern).
        //
        // private async Task<string> GetOrCreateStripePriceAsync(PlanDto plan)
        // {
        //     var priceService = new PriceService();
        //     var prices = await priceService.ListAsync(new PriceListOptions { Active = true, Limit = 100 });
        //     var existing = prices.Data.FirstOrDefault(p =>
        //         p.UnitAmount == (long)(plan.PriceMonthly * 100) &&
        //         p.Currency == plan.Currency.ToLower() &&
        //         p.Recurring?.Interval == "month" &&
        //         p.Metadata.ContainsKey("plan_id") && p.Metadata["plan_id"] == plan.Id);
        //     if (existing != null) return existing.Id;
        //
        //     var productService = new ProductService();
        //     var product = await productService.CreateAsync(new ProductCreateOptions
        //     {
        //         Name = $"OASIS {plan.Name} Plan",
        //         Description = string.Join(", ", plan.Features),
        //         Metadata = new Dictionary<string, string> { { "plan_id", plan.Id } }
        //     });
        //
        //     var price = await priceService.CreateAsync(new PriceCreateOptions
        //     {
        //         Product = product.Id,
        //         UnitAmount = (long)(plan.PriceMonthly * 100),
        //         Currency = plan.Currency.ToLower(),
        //         Recurring = new PriceRecurringOptions { Interval = "month" },
        //         Metadata = new Dictionary<string, string>
        //         {
        //             { "plan_id", plan.Id },
        //             { "max_requests", plan.MaxRequestsPerMonth.ToString() },
        //             { "max_storage_gb", plan.MaxStorageGB.ToString() }
        //         }
        //     });
        //
        //     return price.Id;
        // }

        // ── DTOs / inner types ───────────────────────────────────────────────

        public class CreateCheckoutSessionRequest
        {
            [Required]
            public string PlanId { get; set; }
            public string SuccessUrl { get; set; }
            public string CancelUrl { get; set; }
            public string CouponCode { get; set; }
            public string CustomerEmail { get; set; }
            public string AvatarId { get; set; }
        }

        public class CreateCheckoutSessionResponse
        {
            public bool IsError { get; set; }
            public string Message { get; set; }
            public string SessionId { get; set; }
            public string SessionUrl { get; set; }
        }

        [System.Text.Json.Serialization.JsonConverter(typeof(OASISSub.PersonalOverageConsentRequestJsonConverter))]
        public class TogglePayAsYouGoRequest
        {
            public bool Enabled { get; set; }
            public string PricingVersion { get; set; }
            public string PricingSha256 { get; set; }
            public decimal MonthlyLimitUsd { get; set; }
        }
        public sealed class BillingPortalRequest { public string ReturnUrl { get; set; } }

        public class UpdateHyperDriveConfigRequest
        {
            public string PlanType { get; set; }
            public bool PayAsYouGoEnabled { get; set; }
        }

        public class HyperDriveUsageDto
        {
            public string PlanType { get; set; }
            public bool PayAsYouGoEnabled { get; set; }
            public Dictionary<string, long> CurrentUsage { get; set; }
            public Dictionary<string, int> Limits { get; set; }
            public Dictionary<string, decimal> Costs { get; set; }
        }

        public class QuotaCheckRequest
        {
            public string OperationType { get; set; }
        }

        public class QuotaCheckResult
        {
            public bool CanProceed { get; set; }
            public int CurrentUsage { get; set; }
            public int Limit { get; set; }
            public int Remaining { get; set; }
            public bool WouldExceedQuota { get; set; }
            public bool RequiresPayAsYouGo { get; set; }
            public decimal EstimatedCost { get; set; }
        }

        private class HyperDriveLimits
        {
            public int MaxReplications { get; set; }
            public int MaxFailovers { get; set; }
            public int MaxStorageGB { get; set; }
            public decimal CostThreshold { get; set; }
            public decimal CostPerReplication { get; set; }
            public decimal CostPerFailover { get; set; }
            public decimal CostPerGB { get; set; }
            public string PlanType { get; set; }
        }
    }

    public sealed class AuthorizeSubscriptionRequest
    {
        public string ConsumingService { get; set; }
    }

}
