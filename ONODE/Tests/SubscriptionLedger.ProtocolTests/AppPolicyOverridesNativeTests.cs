using System.Text.Json;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription.Ledger;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests.Subscription;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;
using Xunit;

namespace SubscriptionLedger.ProtocolTests;

public sealed class AppPolicyOverridesNativeTests
{
    // The former test also inspected the raw MongoDB find command (no limit, a projection naming only AppId and the two switches).
    // App accounts are holons now and are read whole through the ledger session, so there is no command projection to inspect;
    // what protects the account secrets is the shape of the result, which this test asserts directly.
    [OurWorldNativeFact]
    public async Task CompletePolicyProjectionIncludesAppsBeyondAdminPageWithoutAccountSecrets()
    {
        await using var store = await TestLedger.Create("app_policy");
        var repository = new MongoSubscriptionUsageRepository(store.Store, "app-policy", TimeProvider.System);
        var records = Enumerable.Range(0, 501).Select(index => new AppAccountRecord
        {
            AppId = "app-" + index.ToString("D4"),
            KeyHashSha256 = Guid.NewGuid().ToString("N"),
            Name = new string('x', 1024),
            Overrides = index == 0 ? null : new AppUsageOverrides
            {
                AccessLogEnabled = index == 500,
                SealedHistoryEnabled = index == 500
            }
        }).ToArray();
        foreach (var chunk in records.Chunk(50)) await store.Insert(LedgerKinds.AppAccounts, chunk);

        var policies = await repository.ListAppPolicyOverridesAsync();
        Assert.Equal(501, policies.Count);
        var last = Assert.Single(policies.Where(policy => policy.AppId == "app-0500"));
        Assert.True(last.AccessLogEnabled);
        Assert.True(last.SealedHistoryEnabled);
        var inherited = Assert.Single(policies.Where(policy => policy.AppId == "app-0000"));
        Assert.Null(inherited.AccessLogEnabled);
        Assert.Null(inherited.SealedHistoryEnabled);
        Assert.All(typeof(AppPolicyOverrides).GetProperties(), property => Assert.Contains(property.Name,
            new[] { nameof(AppPolicyOverrides.AppId), nameof(AppPolicyOverrides.AccessLogEnabled), nameof(AppPolicyOverrides.SealedHistoryEnabled) }));
        string json = JsonSerializer.Serialize(policies);
        foreach (var record in records) Assert.DoesNotContain(record.KeyHashSha256, json);
        Assert.DoesNotContain(records[0].Name, json);
    }
}
