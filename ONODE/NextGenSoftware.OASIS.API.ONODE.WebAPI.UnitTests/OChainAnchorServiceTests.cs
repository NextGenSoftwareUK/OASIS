using Microsoft.Extensions.Logging;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.OChain;
using NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

/// <summary>When the hourly anchor job runs, how long it waits, and that a failure is logged and never stops it.</summary>
public sealed class OChainAnchorServiceTests
{
    private sealed class RecordedLog : ILogger<OChainAnchorHostedService>
    {
        public readonly List<(LogLevel Level, string Text)> Lines = new();
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel level) => true;
        public void Log<TState>(LogLevel level, EventId id, TState state, Exception? error, Func<TState, Exception?, string> text) => Lines.Add((level, text(state, error)));
    }

    private static OASISDNA Dna(OChainSettings? settings) => new() { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS
        { HyperDriveMode = HyperDriveModes.V2, StorageProviders = new StorageProviderSettings(), OChain = settings, OASISSystemAccountId = Guid.NewGuid().ToString() } };

    private static OChainSettings Settings(bool enabled, bool anchoring, int minutes = 10) => new()
        { Enabled = enabled, Anchoring = new OChainAnchoringSettings { Enabled = anchoring, IntervalMinutes = minutes, Providers = { "SolanaOASIS" } } };

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task NothingRunsWhileOChainOrAnchoringIsOff(bool enabled, bool anchoring)
    {
        var log = new RecordedLog();
        var service = new OChainAnchorHostedService(() => Dna(Settings(enabled, anchoring)), _ => throw new InvalidOperationException("The job ran."), log);
        Assert.Equal(TimeSpan.FromMinutes(5), await service.RunOnceAsync(CancellationToken.None));
        Assert.Empty(log.Lines);
    }

    [Fact]
    public async Task ItWaitsWhileTheDnaIsNotLoadedOrHasNoSection()
    {
        foreach (var dna in new[] { null, new OASISDNA { OASIS = null! }, Dna(null) })
        {
            var service = new OChainAnchorHostedService(() => dna!, _ => throw new InvalidOperationException("The job ran."), new RecordedLog());
            Assert.Equal(TimeSpan.FromMinutes(5), await service.RunOnceAsync(CancellationToken.None));
        }
    }

    [Theory]
    [InlineData(10, 10)]
    [InlineData(0, 1)]
    [InlineData(-5, 1)]
    public async Task AFailureIsLoggedAndTheNextRunStillComes(int configured, int expected)
    {
        var log = new RecordedLog();
        var service = new OChainAnchorHostedService(() => Dna(Settings(true, true, configured)), _ => throw new InvalidOperationException("No store."), log);
        Assert.Equal(TimeSpan.FromMinutes(expected), await service.RunOnceAsync(CancellationToken.None));
        Assert.Equal(LogLevel.Error, Assert.Single(log.Lines).Level);
    }

    [Fact]
    public async Task StoppingTheNodeIsNotSwallowed()
    {
        var service = new OChainAnchorHostedService(() => Dna(Settings(true, true)), _ => throw new OperationCanceledException(), new RecordedLog());
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.RunOnceAsync(CancellationToken.None));
    }

    [Fact]
    public async Task ARunWithNothingToAnchorLogsNothing()
    {
        var folder = Directory.CreateTempSubdirectory("oasis-ochain-job-");
        var store = new SQLLiteDBOASIS($"Data Source={Path.Combine(folder.FullName, "job.db")};Pooling=False") { IsVersionControlEnabled = true };
        try
        {
            Assert.False((await store.ActivateProviderAsync()).IsError);
            var log = new RecordedLog();
            var service = new OChainAnchorHostedService(() => Dna(Settings(true, true)), dna =>
            {
                var providers = new ProviderManager(null, dna) { IsAutoFailOverEnabled = false, IsAutoLoadBalanceEnabled = false, IsAutoReplicationEnabled = false };
                providers.RegisterProvider(store);
                return new HolonManager(store, dna, providers);
            }, log);
            Assert.Equal(TimeSpan.FromMinutes(10), await service.RunOnceAsync(CancellationToken.None));
            Assert.Empty(log.Lines);
        }
        finally
        {
            await store.DeActivateProviderAsync();
            store.Dispose();
            folder.Delete(true);
        }
    }
}
