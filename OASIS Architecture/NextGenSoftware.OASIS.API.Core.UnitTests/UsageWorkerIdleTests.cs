using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NextGenSoftware.OASIS.API.Core.Services.Subscriptions;
using Xunit;
using Xunit.Abstractions;

namespace NextGenSoftware.OASIS.API.Core.UnitTests;

public class UsageWorkerIdleTests
{
    private readonly ITestOutputHelper _output;
    private int _operations;

    public UsageWorkerIdleTests(ITestOutputHelper output) => _output = output;

    private Web4UsageSettlementWorker Worker(Mock<IUsageOutboxStore> outbox)
    {
        outbox.Setup(o => o.ClaimPendingAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<DateTime>(), It.IsAny<TimeSpan>(), It.IsAny<CancellationToken>()))
            .Callback(() => Interlocked.Increment(ref _operations)).ReturnsAsync((UsageOutboxOperation)null!);
        outbox.Setup(o => o.FindInterruptedAsync(It.IsAny<string>(), It.IsAny<DateTime>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .Callback(() => Interlocked.Increment(ref _operations)).ReturnsAsync((IReadOnlyList<UsageOutboxOperation>)Array.Empty<UsageOutboxOperation>());
        var options = new Web4UsageLedgerOptions { Service = "WEB5",
            EndpointPolicy = _ => new UsageEndpointPolicy { MeterCategory = "api.request", ReservedUnits = 1, PricingCatalogueVersion = "test-v1" } };
        return new Web4UsageSettlementWorker(outbox.Object, Mock.Of<IUsageReservationAuthority>(), options,
            Array.Empty<IUsageRecoveryResolver>(), NullLogger<Web4UsageSettlementWorker>.Instance);
    }

    [Fact]
    public async Task SevenIdleServicesStayUnderFiveThousandOperationsADay()
    {
        using var worker = Worker(new Mock<IUsageOutboxStore>());
        var day = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var passed = TimeSpan.Zero;
        worker.Delay = (wait, token) =>
        {
            passed += wait;
            if (passed < TimeSpan.FromDays(1)) return Task.CompletedTask;
            day.TrySetResult();
            return Task.Delay(Timeout.Infinite, token);
        };

        _ = Task.Run(() => worker.StartAsync(CancellationToken.None));
        await day.Task.WaitAsync(TimeSpan.FromSeconds(60));
        await worker.StopAsync(CancellationToken.None);

        _output.WriteLine("Idle operations a day: {0} for one service, {1} for seven", _operations, _operations * 7);
        Assert.InRange(_operations * 7, 1, 4999);
    }

    [Fact]
    public async Task QueuedWorkWakesAnIdleWorker()
    {
        var outbox = new Mock<IUsageOutboxStore>();
        var work = new SemaphoreSlim(0, 1);
        outbox.As<IUsageOutboxSignal>().Setup(s => s.WaitForWorkAsync(It.IsAny<CancellationToken>()))
            .Returns((CancellationToken token) => work.WaitAsync(token));
        using var worker = Worker(outbox);
        worker.Delay = (wait, token) => Task.Delay(Timeout.Infinite, token);

        await worker.StartAsync(CancellationToken.None);
        await Task.Delay(100);
        var before = _operations;
        worker.Delay = (wait, token) => wait == TimeSpan.FromSeconds(5) ? Task.CompletedTask : Task.Delay(Timeout.Infinite, token);
        work.Release();
        for (var i = 0; i < 100 && _operations == before; i++) await Task.Delay(50);
        await worker.StopAsync(CancellationToken.None);

        Assert.True(_operations > before);
    }
}
