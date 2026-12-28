using System;
using NextGenSoftware.OASIS.API.Core.Services.Subscriptions;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.UnitTests;

public class UsageRecoveryBackoffTests
{
    [Fact]
    public void ChecksSpreadOutAndThenStop()
    {
        var now = new DateTime(2026, 12, 28, 0, 0, 0, DateTimeKind.Utc);
        Assert.Equal(now.AddMinutes(1), MongoUsageOutboxStore.NextRecoveryCheck(1, now));
        Assert.Equal(now.AddMinutes(8), MongoUsageOutboxStore.NextRecoveryCheck(4, now));
        Assert.Equal(now.AddHours(6), MongoUsageOutboxStore.NextRecoveryCheck(13, now));
        Assert.Equal(DateTime.MaxValue.Ticks, MongoUsageOutboxStore.NextRecoveryCheck(MongoUsageOutboxStore.MaximumRecoveryChecks, now).Ticks);
    }
}
