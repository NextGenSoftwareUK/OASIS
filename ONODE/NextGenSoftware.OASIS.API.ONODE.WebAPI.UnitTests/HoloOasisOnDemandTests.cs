using System;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Cql;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

public class HoloOasisOnDemandTests
{
    [Fact]
    public async Task StartsOnFirstUseOnceStaysWhileLeasedAndStopsWhenIdle()
    {
        var clock = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        int starts = 0, stops = 0;
        var holo = new HoloOasisOnDemand(_ => { starts++; return Task.CompletedTask; },
            () => { stops++; return Task.CompletedTask; }, TimeSpan.FromMinutes(10), () => clock, _ => { });
        Assert.Equal(0, starts);
        await Task.WhenAll(holo.AcquireAsync(CancellationToken.None), holo.AcquireAsync(CancellationToken.None));
        Assert.Equal(1, starts);
        clock = clock.AddHours(1);
        await holo.SweepAsync();
        Assert.Equal(0, stops);
        holo.Release();
        holo.Release();
        clock = clock.AddMinutes(9);
        await holo.SweepAsync();
        Assert.Equal(0, stops);
        clock = clock.AddMinutes(2);
        await holo.SweepAsync();
        Assert.Equal(1, stops);
        await holo.AcquireAsync(CancellationToken.None);
        Assert.Equal(2, starts);
    }

    [Fact]
    public async Task ACrashedConductorIsStartedAgainEvenWhileItIsInUse()
    {
        int starts = 0, stops = 0;
        var alive = true;
        var holo = new HoloOasisOnDemand(_ => { starts++; alive = true; return Task.CompletedTask; },
            () => { stops++; return Task.CompletedTask; }, TimeSpan.FromMinutes(10), log: _ => { }, isAlive: () => alive);
        await holo.AcquireAsync(CancellationToken.None);
        alive = false;
        Assert.Contains("\"state\":\"stopped\"", System.Text.Json.JsonSerializer.Serialize(holo.Status()));
        await holo.AcquireAsync(CancellationToken.None);
        Assert.Equal((2, 1), (starts, stops));
        Assert.Contains("\"state\":\"running\"", System.Text.Json.JsonSerializer.Serialize(holo.Status()));
    }

    [Fact]
    public async Task BackgroundWorkHoldsItOpenButNeitherStartsItNorKeepsItAwake()
    {
        var clock = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        int starts = 0, stops = 0;
        var holo = new HoloOasisOnDemand(_ => { starts++; return Task.CompletedTask; }, () => { stops++; return Task.CompletedTask; },
            TimeSpan.FromMinutes(10), () => clock, _ => { });
        Assert.Null(holo.TryHold());
        Assert.Equal(0, starts);
        await holo.AcquireAsync(CancellationToken.None);
        holo.Release();
        clock = clock.AddMinutes(11);
        var hold = holo.TryHold();
        await holo.SweepAsync();
        Assert.Equal(0, stops);
        hold.Dispose();
        hold.Dispose();
        await holo.SweepAsync();
        Assert.Equal(1, stops);
    }

    [Fact]
    public async Task ACallerWhoLeavesDoesNotCancelTheStart()
    {
        using var caller = new CancellationTokenSource();
        var holo = new HoloOasisOnDemand(token => { caller.Cancel(); token.ThrowIfCancellationRequested(); return Task.CompletedTask; },
            () => Task.CompletedTask, TimeSpan.FromMinutes(10), log: _ => { });
        await holo.AcquireAsync(caller.Token);
        Assert.Contains("\"state\":\"running\"", System.Text.Json.JsonSerializer.Serialize(holo.Status()));
    }

    [Fact]
    public async Task DoesNotStopWhileAnotherProcessStillHasAppsOnIt()
    {
        var clock = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var stops = 0;
        var needed = true;
        var holo = new HoloOasisOnDemand(_ => { clock = clock.AddSeconds(98); return Task.CompletedTask; }, () => { stops++; return Task.CompletedTask; },
            TimeSpan.FromMinutes(10), () => clock, _ => { }, isNeeded: () => Task.FromResult(needed));
        Assert.Contains("\"startupSeconds\":null", System.Text.Json.JsonSerializer.Serialize(holo.Status()));
        await holo.AcquireAsync(CancellationToken.None);
        holo.Release();
        Assert.Contains("\"startupSeconds\":98", System.Text.Json.JsonSerializer.Serialize(holo.Status()));
        clock = clock.AddMinutes(11);
        await holo.SweepAsync();
        Assert.Equal(0, stops);
        needed = false;
        await holo.SweepAsync();
        Assert.Equal(1, stops);
    }

    [Theory]
    [InlineData("Name:\tholochain\nVmRSS:\t 1300000 kB\nRssAnon:\t 1253376 kB\nRssFile:\t   46624 kB\n", 1224)]
    [InlineData("Name:\tholochain\nState:\tZ (zombie)\n", 0)]
    public void ReadsTheMemoryLinuxCannotTakeBack(string status, long megabytes)
        => Assert.Equal(megabytes, HoloOasisDevelopmentConductor.AnonymousMemoryMb(status));

    [Theory]
    [InlineData("{}", null)]
    [InlineData("{\"OASIS\":{\"Sandbox\":{\"Sidecars\":{\"OnDemand\":true,\"IdleMinutes\":10,\"AlwaysOn\":\"\"}}}}", 10)]
    [InlineData("{\"OASIS\":{\"Sandbox\":{\"Sidecars\":{\"OnDemand\":true,\"AlwaysOn\":\"GUNOASIS, HoloOASIS\"}}}}", null)]
    public void ReadsTheSidecarSettings(string dna, int? minutes)
        => Assert.Equal(minutes, (int?)HoloOasisOnDemand.IdlePeriod(dna)?.TotalMinutes);
}
