using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription.Ledger;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;
using Xunit;

namespace SubscriptionLedger.ProtocolTests;

public sealed class LedgerClock : TimeProvider
{
    public DateTime Now = new(2026, 9, 22, 12, 0, 0, DateTimeKind.Utc);
    public override DateTimeOffset GetUtcNow() => new(Now);
}

/// <summary>A protocol test that needs the disposable MongoDB replica set named by SUBSCRIPTION_TEST_MONGODB_URI (a theory). Without it
/// the test is reported as skipped with that reason, and CI (which provides the replica set) fails the run if any of them is skipped.</summary>
public sealed class OurWorldNativeTheoryAttribute : TheoryAttribute
{
    public OurWorldNativeTheoryAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(OurWorldNativeFactAttribute.Variable)))
            Skip = "Needs the disposable MongoDB replica set named by " + OurWorldNativeFactAttribute.Variable + " (CI: mongodb://127.0.0.1:27029/?replicaSet=oasisRecoveryRs).";
    }
}

internal static class LedgerTestSupport
{
    /// <summary>Completes the opening-balance gate of a fresh ledger with the reviewed (canonically empty) legacy source, as a deployment does.</summary>
    public static async Task OpenGateAsync(MongoSubscriptionUsageRepository ledger)
    {
        var inventory = await ledger.GetMigrationInventoryAsync(default);
        await ledger.ImportOpeningBalanceAsync("test-admin", new UsageOpeningBalanceManifest
        {
            MigrationId = Guid.NewGuid().ToString(), ApprovedBy = "test-admin", SourceDigest = inventory.SourceDigest,
            EvidenceSha256 = new string('a', 64), Signature = new string('b', 64)
        }, default);
    }

    /// <summary>A real caller treats a contended ledger (every attempt of one unit of work lost its race) as a retryable 409; every other
    /// conflict, limit or validation failure is a protocol answer and is rethrown unchanged.</summary>
    public static async Task<T> Contended<T>(Func<Task<T>> call)
    {
        for (int attempt = 0; ; attempt++)
        {
            try { return await call(); }
            catch (SubscriptionUsageConflictException ex) when (attempt < 20 && ex.Message.StartsWith(LedgerStore.ContendedCode, StringComparison.Ordinal))
            { await Task.Delay(25); }
        }
    }

    public static async Task Contended(Func<Task> call) => await Contended(async () => { await call(); return true; });

    public static SubscriptionRecord ActiveSubscription(string userId, string plan = "enterprise") => new() { UserId = userId, PlanId = plan, Status = "active" };
}
