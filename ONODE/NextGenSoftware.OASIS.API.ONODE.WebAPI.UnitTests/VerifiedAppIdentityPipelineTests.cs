using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.AccessLog;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

/// <summary>
/// An app is the one whose id and key the server verified. A bare X-OASIS-App-Id header names no app: it never picks the
/// purge policy, the sealing switch, the access-log entry or the purge audit.
/// </summary>
public sealed class VerifiedAppIdentityPipelineTests
{
    private sealed class MemoryStore : IAccessLogStore
    {
        public readonly List<AccessLogEvent> Events = new();
        public Task InsertAsync(IReadOnlyList<AccessLogEvent> batch, CancellationToken c) { Events.AddRange(batch); return Task.CompletedTask; }
        public Task<IReadOnlyList<AccessLogEvent>> QueryByHolonAsync(Guid id, int l, int o, CancellationToken c) => throw new NotSupportedException();
        public Task<IReadOnlyList<AccessLogEvent>> QueryByAvatarAsync(Guid id, int l, int o, CancellationToken c) => throw new NotSupportedException();
    }

    private sealed class Envelope { public OASISResult<IHolon> Result { get; set; } = new(); }

    [Fact]
    public async Task A_read_with_an_unverified_app_header_is_logged_with_no_app()
    {
        var store = new MemoryStore();
        var service = new AccessLogService(() => new AccessLogSettings { Enabled = true }, store);
        var http = new DefaultHttpContext();
        http.Items["Avatar"] = new NextGenSoftware.OASIS.API.Core.Holons.Avatar { Id = Guid.NewGuid() };
        http.Request.Headers["X-OASIS-App-Id"] = "x";
        var descriptor = new ActionDescriptor();
        descriptor.RouteValues["action"] = "LoadHolon";
        var executed = new ActionExecutedContext(new ActionContext(http, new RouteData(), descriptor), new List<IFilterMetadata>(), null!)
        {
            Result = new ObjectResult(new Envelope { Result = new OASISResult<IHolon> { Result = new NextGenSoftware.OASIS.API.Core.Holons.Holon { Id = Guid.NewGuid() } } })
        };

        new AccessLogFilter(service).OnActionExecuted(executed);
        await service.FlushAsync();

        var logged = Assert.Single(store.Events);
        Assert.Null(logged.AppId);
    }
}

public sealed class PurgeCallerAppTests
{
    [Fact]
    public void A_purge_request_with_only_the_app_id_header_is_audited_with_no_app()
    {
        NextGenSoftware.OASIS.API.Core.OASISRequestContext.AppId = null;
        var http = new DefaultHttpContext();
        http.Request.Headers["X-OASIS-App-Id"] = "x";
        var controller = new NextGenSoftware.OASIS.API.ONODE.WebAPI.Controllers.DataController { ControllerContext = new ControllerContext { HttpContext = http } };
        var method = typeof(NextGenSoftware.OASIS.API.ONODE.WebAPI.Controllers.DataController).GetMethod("PurgeCaller", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;

        var caller = (NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Purge.HolonPurgeCaller)method.Invoke(controller, null)!;

        Assert.Null(caller.AppId);
    }
}

/// <summary>The request pipeline, the purge hook and the sealing switch see only the app whose key was checked.</summary>
public sealed class VerifiedAppPurgeSchedulingTests
{
    private const string Key = "oak_x-key";

    private sealed class Accounts : NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription.IAppAccountRepository
    {
        public Task<NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription.AppAccountRecord> VerifyAppCredentialAsync(string appId, string apiKey, CancellationToken cancellationToken = default)
            => Task.FromResult(appId == "x" && NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription.AppAccountRules.KeyMatches(apiKey, NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription.AppAccountRules.Hash(Key))
                ? new NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription.AppAccountRecord { AppId = "x", Status = "active" } : null!);
        public Task<(NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription.AppAccountRecord Account, string ApiKey)> CreateAppAccountAsync(string appId, string name, string planId, string actor, string reason, bool pooledQuota = false, string perUserPlanId = null!, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<(NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription.AppAccountRecord Account, string ApiKey)> RotateAppAccountKeyAsync(string appId, string actor, string reason, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription.AppAccountRecord> UpdateAppAccountAsync(string appId, string planId, string status, string actor, string reason, bool? pooledQuota = null, string perUserPlanId = null!, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<IReadOnlyList<NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription.AppAccountRecord>> ListAppAccountsAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }

    private static async Task<int> DeleteThroughThePipelineAsync(string? key)
    {
        // VersionPurge on, nothing purged by default, app x purges at deletion (0 days).
        var policy = new NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Purge.HolonPurgePolicy(() => new VersionPurgeSettings { Enabled = true, ApplyToAll = false, PurgeAfterDays = 30 });
        policy.ReplaceApps(new[] { new KeyValuePair<string, NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Purge.PurgeChoice>("x", new NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Purge.PurgeChoice { Enabled = true, Days = 0 }) });
        var store = new Moq.Mock<NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Purge.IHolonPurgeStore>().Object;
        var service = new NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Purge.HolonPurgeService(policy, store, new Moq.Mock<NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Purge.IHolonPurgeBackend>().Object);
        var services = new Microsoft.Extensions.DependencyInjection.ServiceCollection()
            .AddSingleton<NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription.IAppAccountRepository>(new Accounts())
            .BuildServiceProvider();
        var hook = new NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Purge.HolonPurgeHostedService(service, store, services);
        var app = new Microsoft.AspNetCore.Builder.ApplicationBuilder(services);
        app.UseMiddleware<NextGenSoftware.OASIS.API.ONODE.WebAPI.Middleware.VerifiedAppIdentityMiddleware>();
        app.Run(context =>
        {
            // What HolonPurging.NotifyDeleted hands the registered hook when a holon is deleted in this request.
            hook.OnHolonDeleted(new NextGenSoftware.OASIS.API.Core.Holons.Holon { Id = Guid.NewGuid(), CreatedByAvatarId = Guid.NewGuid(), DeletedDate = DateTime.UtcNow },
                NextGenSoftware.OASIS.API.Core.Holons.HolonSealing.CurrentAppId);
            return Task.CompletedTask;
        });
        var http = new DefaultHttpContext { RequestServices = services };
        http.Request.Headers["X-OASIS-App-Id"] = "x";
        if (key != null) http.Request.Headers["X-OASIS-App-Key"] = key;
        await app.Build()(http);
        return service.QueuedCount;
    }

    [Fact]
    public async Task Deleting_with_only_the_app_id_header_schedules_no_purge_under_that_app()
        => Assert.Equal(0, await DeleteThroughThePipelineAsync(null));

    [Fact]
    public async Task Deleting_with_a_wrong_key_schedules_no_purge_under_that_app()
        => Assert.Equal(0, await DeleteThroughThePipelineAsync("oak_wrong"));

    [Fact]
    public async Task Deleting_as_the_verified_app_schedules_its_purge()
        => Assert.Equal(1, await DeleteThroughThePipelineAsync(Key));
}
