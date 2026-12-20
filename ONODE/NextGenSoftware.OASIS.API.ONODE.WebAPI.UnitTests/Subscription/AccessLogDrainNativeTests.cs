using Microsoft.Extensions.Logging.Abstractions;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.AccessLog;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests.Subscription;

/// <summary>An accepted access event is written by the real flush worker, through the holon store, even after logging is switched
/// off or an app opts out, both on the periodic timer and on the shutdown drain. Runs on the disposable replica set CI provides.</summary>
public sealed class AccessLogDrainNativeTests
{
    [OurWorldNativeFact] public Task AcceptedEventDrainsOnTheTimerAfterGlobalOptOut() => Drain(appOptIn: false, shutdownDrain: false);
    [OurWorldNativeFact] public Task AcceptedEventDrainsOnShutdownAfterGlobalOptOut() => Drain(appOptIn: false, shutdownDrain: true);
    [OurWorldNativeFact] public Task AcceptedEventDrainsOnTheTimerAfterAppOptOut() => Drain(appOptIn: true, shutdownDrain: false);
    [OurWorldNativeFact] public Task AcceptedEventDrainsOnShutdownAfterAppOptOut() => Drain(appOptIn: true, shutdownDrain: true);

    private static async Task Drain(bool appOptIn, bool shutdownDrain)
    {
        await using var ledger = await TestLedger.Create("accesslog_drain");
        var settings = new AccessLogSettings { Enabled = !appOptIn, FlushIntervalSeconds = shutdownDrain ? 60 : 1 };
        var store = new MongoAccessLogStore(ledger.Store);
        var service = new AccessLogService(() => settings, store);
        using var worker = new AccessLogFlushHostedService(service, () => settings, NullLogger<AccessLogFlushHostedService>.Instance);
        var avatar = Guid.NewGuid();
        var accepted = Guid.NewGuid();
        var ignored = Guid.NewGuid();
        try
        {
            if (appOptIn) service.Overrides.Replace(new (string, bool?)[] { ("app", true) });
            service.Record(avatar, "app", "load", new[] { (accepted, "Holon") });
            settings.Enabled = false;
            service.Overrides.Replace(Array.Empty<(string, bool?)>());
            Assert.False(service.IsEnabled);
            service.Record(avatar, "app", "load", new[] { (ignored, "Holon") });
            await worker.StartAsync(default);
            if (!shutdownDrain)
            {
                // Bounded observation of the actual timer/insert on the real backend, before shutdown can flush it.
                var observed = false;
                for (var attempt = 0; attempt < 40; attempt++)
                {
                    if ((await store.QueryByAvatarAsync(avatar, 10, 0, default)).Count == 1) { observed = true; break; }
                    await Task.Delay(250);
                }
                Assert.True(observed, "The periodic worker did not drain the accepted event while logging was off.");
            }
            using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            await worker.StopAsync(stop.Token);
            var recorded = Assert.Single(await store.QueryByAvatarAsync(avatar, 10, 0, default));
            Assert.Equal(accepted, Assert.Single(recorded.HolonIds));
            Assert.Equal(0, service.DroppedEvents);
            Assert.Equal(0, service.FailedBatches);
        }
        finally
        {
            using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            await worker.StopAsync(stop.Token);
        }
    }
}
