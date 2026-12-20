using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Controllers;

/// <summary>Authenticated app ownership, atomic setting choices and native usage/billing views.</summary>
[ApiController]
[Authorize]
[Route("api/subscription/app-owner")]
public sealed class SubscriptionAppOwnerController(MongoSubscriptionUsageRepository repository, IConfiguration configuration,
    IUsageSeriesSource series, IPaidOverageGateway gateway = null) : ControllerBase
{
    [HttpGet("apps")]
    public Task<IActionResult> MyApps()
    {
        return Run(async actor => (await repository.GetOwnedAppsAsync(actor, HttpContext.RequestAborted))
            .Select(app => new { app.AppId, app.Name, app.PlanId, app.Status,
                ownerViewEnabled = app.Overrides?.OwnerViewEnabled ?? Defaults.OwnerViewEnabled, app.Overrides }).ToList());
    }

    [HttpGet("{appId}/settings")]
    public Task<IActionResult> Settings(string appId, [FromServices] Services.Seal.HolonSealPolicy sealPolicy,
        [FromServices] Services.Purge.HolonPurgePolicy purgePolicy)
    {
        return Run(async actor =>
        {
            var app = await repository.GetAppForOwnerAsync(appId, actor, IsAdministrator(actor), HttpContext.RequestAborted);
            var purgeSettings = purgePolicy.Settings;
            return new
            {
                app.AppId,
                overrides = app.Overrides ?? new AppUsageOverrides(),
                nodeDefaults = new
                {
                    ownerViewEnabled = Defaults.OwnerViewEnabled,
                    warningsEnabled = Defaults.WarningsEnabled,
                    accessLogEnabled = OASISBootLoader.OASISBootLoader.OASISDNA?.OASIS?.AccessLog?.Enabled ?? false,
                    sealedHistoryAvailable = sealPolicy.IsAvailable,
                    versionPurgeAvailable = purgeSettings.Enabled,
                    versionPurgeAfterDays = Math.Max(0, purgeSettings.PurgeAfterDays)
                }
            };
        });
    }

    [HttpPost("{appId}/settings")]
    public Task<IActionResult> SaveSettings(string appId, [FromBody] JsonElement request)
    {
        return Run(async actor => await repository.SetAppOverridesAsync(appId, new AppUsageSettingsPatch(request),
            actor, IsAdministrator(actor), HttpContext.RequestAborted), isSave: true);
    }

    [HttpGet("{appId}/notifications")]
    public Task<IActionResult> Notifications(string appId)
    {
        return Run(async actor =>
        {
            var app = await repository.GetAppForOwnerAsync(appId, actor, IsAdministrator(actor), HttpContext.RequestAborted);
            var subject = "app:" + app.AppId + ":owner:" + actor;
            return SubscriptionNotificationController.View(subject,
                await repository.GetNotificationSettingsAsync(subject, HttpContext.RequestAborted), app.Overrides?.WarningsEnabled);
        });
    }

    [HttpPost("{appId}/notifications")]
    public Task<IActionResult> SaveNotifications(string appId, [FromBody] UsageNotificationPreferencesRequest request)
    {
        return Run(async actor =>
        {
            if (request == null) throw new ArgumentException("Notification preferences are required.");
            var app = await repository.GetAppForOwnerAsync(appId, actor, IsAdministrator(actor), HttpContext.RequestAborted);
            var subject = "app:" + app.AppId + ":owner:" + actor;
            var saved = await repository.SaveNotificationSettingsAsync(subject, request.Thresholds,
                request.EmailRequested, actor, request.WarningsEnabled, HttpContext.RequestAborted);
            return SubscriptionNotificationController.View(subject, saved, app.Overrides?.WarningsEnabled);
        }, isSave: true);
    }

    [HttpGet("{appId}/usage")]
    public Task<IActionResult> Usage(string appId, [FromQuery] string from = null, [FromQuery] string to = null)
    {
        return Run(async actor =>
        {
            var app = await repository.GetAppForOwnerAsync(appId, actor, IsAdministrator(actor), HttpContext.RequestAborted);
            if (!(app.Overrides?.OwnerViewEnabled ?? Defaults.OwnerViewEnabled))
                throw new SubscriptionUsageConflictException("The owner usage view is turned off for this app.");
            var now = DateTime.UtcNow;
            var (start, end) = UsageSeries.NormaliseRange(from, to, now);
            var pool = await repository.GetAppPoolUsageAsync(appId, HttpContext.RequestAborted);
            var subjects = Enumerable.Range(0, MongoSubscriptionUsageRepository.MaxPoolShards)
                .Select(shard => MongoSubscriptionUsageRepository.PoolShardSubject(appId, shard)).ToList();
            var buckets = await series.GetDailySeriesAsync(subjects, start, end, HttpContext.RequestAborted);
            var daily = UsageSeries.Build("app:" + appId, buckets, start, end, pool.Limits?.DailyCallLimit ?? 0,
                pool.Limits?.MonthlyRequestLimit ?? 0, pool.Usage?.MonthlyRequests ?? 0, pool.Usage?.DailyCalls ?? 0);
            var top = await repository.GetAppTopUsersAsync(appId, 25, HttpContext.RequestAborted);
            // The ledger identifies avatars by ID. Do not add one directory/provider read per row to render usage.
            return new { app = new { app.AppId, app.Name, app.PlanId }, pool, series = daily,
                users = top.Select(user => new { avatarId = user.UserId, requests = user.Requests,
                    units = user.Units, costUsd = user.SettledCostUsd }).ToList(), avatarNamesIncluded = false };
        });
    }

    private static UsageVisibilitySettings Defaults => OASISBootLoader.OASISBootLoader.OASISDNA?.OASIS?.UsageVisibility ?? new();

    [HttpGet("{appId}/payg")]
    public Task<IActionResult> Billing(string appId)
    {
        return Run(async actor =>
        {
            var app = await repository.GetAppForOwnerAsync(appId, actor, IsAdministrator(actor), HttpContext.RequestAborted);
            var prices = AppOveragePrices.Load();
            var pool = await repository.GetAppPoolUsageAsync(appId, HttpContext.RequestAborted);
            var settings = app.Payg ?? new AppPaygSettings();
            var configured = prices.HasPrice(app.PlanId);
            var rate = configured ? prices.Rate(app.PlanId) : 0m;
            var statements = await repository.GetStatementsAsync("app:" + appId, 24, HttpContext.RequestAborted);
            var unavailableReason = AppBillingConsent.UnavailableReason(app, Defaults.AppPayAsYouGoEnabled);
            return new { featureEnabled = unavailableReason == null, unavailableReason, pricesConfigured = configured,
                pricingVersion = prices.Version, pricingSha256 = prices.PricingSha256, currency = prices.Currency,
                hasAcceptedCurrentTerms = AppBillingConsent.HasCurrentTerms(settings, app.PlanId, prices),
                ratePerRequestUsd = rate, settings,
                estimate = AppOverageEstimate.Compute(pool.Usage?.MonthlyRequests ?? 0,
                    pool.Limits?.MonthlyRequestLimit ?? 0, rate, settings.MonthlyCapUsd),
                statements = statements.Select(AppOverageStatementView.From).ToList() };
        });
    }

    [HttpPost("{appId}/payg")]
    public Task<IActionResult> SaveBilling(string appId, [FromBody] AppPaygConsentRequest request)
    {
        return Run(async actor =>
        {
            if (request == null) throw new ArgumentException("App billing preferences are required.");
            var administrator = IsAdministrator(actor);
            var appAccount = await repository.GetAppForOwnerAsync(appId, actor, administrator, HttpContext.RequestAborted);
            AppBillingPayerSnapshot verifiedPayer = null;
            if (request.Enabled)
            {
                if (!(appAccount.OwnerAvatarIds?.Contains(actor, StringComparer.OrdinalIgnoreCase) ?? false))
                    throw new UnauthorizedAccessException("An app owner must consent to charges against their own billing account.");
                request.ValidateOptIn(AppOveragePrices.Load());
                AppBillingConsent.RequireEligible(appAccount);
                var payer = await repository.GetSubscriptionAsync(actor, HttpContext.RequestAborted);
                AppBillingConsent.RequirePaidPayer(payer, DateTime.UtcNow);
                if (gateway == null || string.IsNullOrWhiteSpace(SubscriptionStripeConfiguration.SecretKey(configuration)))
                    throw new AppBillingUnavailableException("Stripe payment verification is unavailable on this node.");
                try { await gateway.VerifyPaymentReadyAsync(payer, HttpContext.RequestAborted); }
                catch (global::Stripe.StripeException)
                { throw new AppBillingUnavailableException("Stripe could not verify the app payer. Check Manage billing and try again."); }
                catch (InvalidOperationException error)
                { throw new SubscriptionUsageConflictException(error.Message); }
                verifiedPayer = AppBillingPayerSnapshot.AfterVerification(payer, DateTime.UtcNow);
            }
            return await repository.SetAppPaygAsync(appId, request, actor, administrator, verifiedPayer, HttpContext.RequestAborted);
        }, isSave: true);
    }

    [HttpPost("{appId}/payg/pay-now")]
    public Task<IActionResult> PayNow(string appId, [FromBody] JsonElement request,
        [FromServices] PaidOverageBillingService billing)
    {
        return Run(async actor =>
        {
            if (request.ValueKind != JsonValueKind.Object)
                throw new ArgumentException("An app billing request is required.");
            string requestId = null, month = null, statementId = null;
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var field in request.EnumerateObject())
            {
                if (!seen.Add(field.Name) || field.Value.ValueKind != JsonValueKind.String)
                    throw new ArgumentException("App billing fields must be unique strings.");
                switch (field.Name.ToLowerInvariant())
                {
                    case "billingrequestid": requestId = field.Value.GetString(); break;
                    case "month": month = field.Value.GetString(); break;
                    case "statementid": statementId = field.Value.GetString(); break;
                    default: throw new ArgumentException("Unknown app billing field.");
                }
            }
            if (month != null && !DateTime.TryParseExact(month, "yyyy-MM", System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.None, out _))
                throw new ArgumentException("Choose a UTC billing month in yyyy-MM format.");
            if ((requestId == null) == (statementId == null) || (statementId != null && month != null))
                throw new ArgumentException("Choose either a new billing request or an existing statement, without changing its month.");
            var statement = statementId == null
                ? await repository.PrepareAppStatementForOwnerAsync(appId,
                    month ?? DateTime.UtcNow.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture),
                    requestId, actor, IsAdministrator(actor), HttpContext.RequestAborted)
                : await repository.GetAppStatementForOwnerAsync(appId, statementId, actor, IsAdministrator(actor), HttpContext.RequestAborted);
            if (statement == null) return new { appId, noCharges = true, statement = (AppOverageStatementView)null };
            try { statement = await billing.CollectAsync(statement, HttpContext.RequestAborted, retryPayment: statementId != null); }
            catch (global::Stripe.StripeException)
            {
                throw new AppBillingUnavailableException("App invoice collection is pending. Reuse this billing request to check its status.");
            }
            catch (System.Net.Http.HttpRequestException)
            {
                throw new AppBillingUnavailableException("App invoice collection is pending. Reuse this billing request to check its status.");
            }
            return new { appId, noCharges = false, statement = AppOverageStatementView.From(statement) };
        });
    }

    // Public billing responses never expose customer/subscription IDs, leases, source IDs or internal errors.
    private sealed record AppOverageStatementView(string Id, string Month, decimal AmountUsd,
        string State, bool PaymentFailed, string HostedInvoiceUrl)
    {
        public static AppOverageStatementView From(PaidOverageStatement statement) => new(statement.Id,
            statement.Month, statement.AmountMinorUsd / 100m, statement.State, statement.PaymentFailed, statement.HostedInvoiceUrl);
    }

    private bool IsAdministrator(string actor)
    {
        try { return SubscriptionServiceIdentity.RequireAdministrator(HttpContext, configuration) == actor; }
        catch (UnauthorizedAccessException) { return false; }
    }

    private async Task<IActionResult> Run<T>(Func<string, Task<T>> action, bool isSave = false)
    {
        string actor;
        try { actor = SubscriptionServiceIdentity.RequireSubscriber(HttpContext); }
        catch (UnauthorizedAccessException error)
        { return Unauthorized(new OASISResult<bool> { IsError = true, Message = error.Message }); }
        try
        {
            return Ok(new OASISResult<T> { Result = await action(actor), IsLoaded = true,
                IsSaved = isSave, SavedCount = isSave ? 1 : 0 });
        }
        catch (UnauthorizedAccessException error)
        { return StatusCode(403, new OASISResult<bool> { IsError = true, Message = error.Message }); }
        catch (ArgumentException error)
        { return BadRequest(new OASISResult<bool> { IsError = true, Message = error.Message }); }
        catch (SubscriptionUsageConflictException error)
        { return Conflict(new OASISResult<bool> { IsError = true, Message = error.Message }); }
        catch (AppBillingUnavailableException error)
        { return StatusCode(503, new OASISResult<bool> { IsError = true, Message = error.Message }); }
        catch (KeyNotFoundException error)
        { return NotFound(new OASISResult<bool> { IsError = true, Message = error.Message }); }
    }
}
