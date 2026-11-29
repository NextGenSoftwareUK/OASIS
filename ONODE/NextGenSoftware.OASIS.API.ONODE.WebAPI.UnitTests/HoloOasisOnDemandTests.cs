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

    [Theory]
    [InlineData("{}", null)]
    [InlineData("{\"OASIS\":{\"Sandbox\":{\"Sidecars\":{\"OnDemand\":true,\"IdleMinutes\":10,\"AlwaysOn\":\"\"}}}}", 10)]
    [InlineData("{\"OASIS\":{\"Sandbox\":{\"Sidecars\":{\"OnDemand\":true,\"AlwaysOn\":\"GUNOASIS, HoloOASIS\"}}}}", null)]
    public void ReadsTheSidecarSettings(string dna, int? minutes)
        => Assert.Equal(minutes, (int?)HoloOasisOnDemand.IdlePeriod(dna)?.TotalMinutes);
}
