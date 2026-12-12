using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Sandbox
{
    /// <summary>
    /// Deletes the sandbox's throwaway demo avatars, and everything they own, once they are older than the retention period.
    /// Every setting comes from DNA (<c>OASIS.Sandbox</c>). The service is registered on every WEB4 but does nothing unless that
    /// node's DNA has <c>OASIS.Sandbox.Enabled</c> set, so no other deployment ever deletes anything. See
    /// <see cref="SandboxAvatarCleanup"/> for what counts as a demo avatar.
    /// </summary>
    public sealed class SandboxCleanupHostedService : BackgroundService
    {
        private static readonly TimeSpan BootPoll = TimeSpan.FromSeconds(5);
        private readonly ILogger<SandboxCleanupHostedService> _logger;
        private readonly SandboxSubscriptionLifecycle _subscriptions;

        public SandboxCleanupHostedService(ILogger<SandboxCleanupHostedService> logger, SandboxSubscriptionLifecycle subscriptions)
        { _logger = logger; _subscriptions = subscriptions; }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            try
            {
                // The DNA is only loaded once OASIS has booted, so wait for that before reading the sandbox settings.
                while (!OASISBootLoader.OASISBootLoader.IsOASISBooted)
                    await Task.Delay(BootPoll, stoppingToken);

                if (!SandboxOptions.Enabled) return;
                _logger.LogInformation("Sandbox cleanup is on: demo avatars older than {Retention} are removed with their data, every {Interval}.",
                    SandboxOptions.Retention, SandboxOptions.CleanupInterval);

                await Task.Delay(SandboxOptions.CleanupInitialDelay, stoppingToken);
                while (!stoppingToken.IsCancellationRequested)
                {
                    try
                    {
                        await NextGenSoftware.OASIS.API.Core.Services.Hosting.IdleSleep.WaitUntilAwakeAsync(stoppingToken);
                        using var holo = Cql.HoloOasisOnDemand.Current?.TryHold();      // if its conductor is running, it must not stop during the sweep
                        var report = await CreateCleanup().SweepAsync(stoppingToken);
                        if (report.AvatarsRemoved + report.AvatarsKept > 0)
                            _logger.LogInformation("Sandbox cleanup: removed {Avatars} demo avatars and {Holons} holons; {Kept} kept for retry.",
                                report.AvatarsRemoved, report.HolonsRemoved, report.AvatarsKept);
                        if (report.ProvidersSkipped.Count > 0)
                            _logger.LogInformation("Sandbox cleanup: skipped providers that are not available on this node: {Providers}.", string.Join(", ", report.ProvidersSkipped));
                        foreach (var failure in report.Failures)
                            _logger.LogWarning("Sandbox cleanup: {Failure}", failure);
                        var billing = await _subscriptions.SweepAsync(
                            SandboxOptions.AtLeastOne(SandboxOptions.Current.MaximumAvatarsRemovedPerSweep,
                                nameof(SandboxOptions.Current.MaximumAvatarsRemovedPerSweep)), stoppingToken);
                        if (billing.Removed + billing.Deferred > 0)
                            _logger.LogInformation("Sandbox subscription cleanup: retired {Removed}; {Deferred} retained for unresolved usage or changed ownership.",
                                billing.Removed, billing.Deferred);
                    }
                    catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
                    catch (Exception exception) { _logger.LogError(exception, "Sandbox cleanup pass failed."); }

                    await Task.Delay(SandboxOptions.CleanupInterval, stoppingToken);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
        }

        internal static SandboxAvatarCleanup CreateCleanup()
        {
            var settings = SandboxOptions.Current;
            return new SandboxAvatarCleanup(
                async provider =>
                {
                    // Ask each store itself: a routed load answers from the primary and would miss a copy left in another.
                    var storage = ProviderManager.Instance.GetStorageProvider(provider)
                        ?? throw new InvalidOperationException($"{provider} is not registered.");
                    var loaded = await storage.LoadAllAvatarsAsync();
                    if (loaded.IsError) throw new InvalidOperationException($"Listing {provider} avatars failed: {loaded.Message}");
                    return (IReadOnlyList<IAvatar>)(loaded.Result ?? Enumerable.Empty<IAvatar>()).ToList();
                },
                async (avatarId, provider) =>
                {
                    // Ask the provider for the owner's own rows. HolonManager's avatarId is the viewer (a
                    // wizard sees everything), so it would list the whole store, and one legacy duplicate
                    // identity anywhere then failed every demo avatar's cleanup.
                    var storage = ProviderManager.Instance.GetStorageProvider(provider)
                        ?? throw new InvalidOperationException($"{provider} is not registered.");
                    var loaded = await storage.LoadAllHolonsAsync(avatarId, includePublic: false, type: HolonType.All,
                        loadChildren: false, recursive: false, maxChildDepth: 0, curentChildDepth: 0, continueOnError: true,
                        loadChildrenFromProvider: false, version: 0);
                    if (loaded.IsError) throw new InvalidOperationException($"Listing {provider} holons of {avatarId} failed: {loaded.Message}");
                    return (IReadOnlyList<IHolon>)(loaded.Result ?? Enumerable.Empty<IHolon>()).ToList();
                },
                async (holonId, avatarId, provider) => !(await HolonManager.Instance.DeleteHolonAsync(holonId, avatarId, softDelete: false, providerType: provider)).IsError,
                async (avatarId, provider) =>
                {
                    var deleted = await Program.AvatarManager.DeleteAvatarAsync(avatarId, softDelete: false, providerType: provider);
                    return !deleted.IsError && deleted.Result;
                },
                SandboxOptions.Providers(), settings.DemoAvatarUsernamePrefix, settings.DemoAvatarEmailDomain, SandboxOptions.Retention,
                SandboxOptions.AtLeastOne(settings.MaximumAvatarsRemovedPerSweep, nameof(settings.MaximumAvatarsRemovedPerSweep)),
                isAvailable: provider =>
                {
                    // An activated store is reachable, and a CQL sandbox sidecar starts on its first real query. A store that failed to
                    // activate (Neo4j on a node without it) is not retried for every avatar.
                    var storage = ProviderManager.Instance.GetStorageProvider(provider);
                    return storage != null && (storage.IsProviderActivated || Cql.CqlSandboxSidecar.IsDeferred(provider));
                });
        }
    }
}
