using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NextGenSoftware.OASIS.API.Core.Services.Subscriptions;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.UnitTests;

public class Web4UsageSettlementWorkerStartTests
{
    [Fact]
    public async Task TheServiceStartsWithTheOutboxDownAndClaimsNothingUntilItIsPrepared()
    {
        var options = new Web4UsageLedgerOptions { Service = "WEB5", WorkerInterval = TimeSpan.FromMilliseconds(20),
            EndpointPolicy = _ => new UsageEndpointPolicy { MeterCategory = "api.request", ReservedUnits = 1, PricingCatalogueVersion = "test-v1" } };
        var up = false;
        var claimed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var outbox = new Mock<IUsageOutboxStore>();
        outbox.Setup(o => o.InitializeAsync(It.IsAny<CancellationToken>()))
            .Returns(() => up ? Task.CompletedTask : Task.FromException(new TimeoutException("store down")));
        outbox.Setup(o => o.ClaimPendingAsync("WEB5", It.IsAny<string>(), It.IsAny<DateTime>(), It.IsAny<TimeSpan>(), It.IsAny<CancellationToken>()))
            .Callback(() => claimed.TrySetResult()).ReturnsAsync((UsageOutboxOperation)null!);
        using var worker = new Web4UsageSettlementWorker(outbox.Object, Mock.Of<IUsageReservationAuthority>(), options,
            Array.Empty<IUsageRecoveryResolver>(), NullLogger<Web4UsageSettlementWorker>.Instance);

        await worker.StartAsync(CancellationToken.None);
        await Task.Delay(100);
        Assert.False(claimed.Task.IsCompleted);
        up = true;
        await claimed.Task.WaitAsync(TimeSpan.FromSeconds(10));
        await worker.StopAsync(CancellationToken.None);
    }
}
