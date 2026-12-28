using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text;
using MongoDB.Bson;
using MongoDB.Driver;
using NextGenSoftware.OASIS.API.Core.Services.Subscriptions;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;
using Xunit.Abstractions;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests.Subscription;

/// <summary>What one keyed charge costs the database (BILL-1): commands (each one a round trip), documents, bytes and time, per phase
/// for one request at a time, and for a whole charge with 10 and 50 requests of one customer at once. The counters are server-wide
/// (serverStatus), so the numbers are only meaningful when this class runs alone, as the billing-charge-cost workflow runs it.</summary>
public class KeyedChargeCostNativeTests(ITestOutputHelper output)
{
    private static readonly string[] Monitoring = { "hello", "isMaster", "ismaster", "ping", "serverStatus", "endSessions", "buildInfo" };
    private static readonly string[] Phases = { "lookup", "authorize", "start", "settle" };

    private sealed record Counters(Dictionary<string, long> Commands, long Returned, long Inserted, long Updated, long Examined, long BytesIn, long BytesOut);

    private static async Task<Counters> Read(IMongoDatabase admin)
    {
        var status = await admin.RunCommandAsync<BsonDocument>(new BsonDocument("serverStatus", 1));
        var metrics = status["metrics"].AsBsonDocument;
        var commands = metrics["commands"].AsBsonDocument.Elements
            .Where(e => e.Value.IsBsonDocument && !Monitoring.Contains(e.Name))
            .ToDictionary(e => e.Name, e => e.Value["total"].ToInt64());
        return new Counters(commands, metrics["document"]["returned"].ToInt64(), metrics["document"]["inserted"].ToInt64(),
            metrics["document"]["updated"].ToInt64(), metrics["queryExecutor"]["scannedObjects"].ToInt64(),
            status["network"]["bytesIn"].ToInt64(), status["network"]["bytesOut"].ToInt64());
    }

    private static string PerCharge(Counters before, Counters after, int charges)
    {
        var commands = after.Commands.Select(c => (c.Key, Count: c.Value - before.Commands.GetValueOrDefault(c.Key)))
            .Where(c => c.Count > 0).OrderByDescending(c => c.Count).ToList();
        string Each(long total) => ((double)total / charges).ToString("0.0");
        return $"commands {Each(commands.Sum(c => c.Count))} ({string.Join(", ", commands.Select(c => $"{c.Key} {Each(c.Count)}"))}); " +
            $"documents returned {Each(after.Returned - before.Returned)}, examined {Each(after.Examined - before.Examined)}, " +
            $"inserted {Each(after.Inserted - before.Inserted)}, updated {Each(after.Updated - before.Updated)}; " +
            $"bytes to server {Each(after.BytesIn - before.BytesIn)}, from server {Each(after.BytesOut - before.BytesOut)}";
    }

    private static string Percentiles(IEnumerable<double> values)
    {
        var sorted = values.Order().ToArray();
        double At(double p) => sorted[Math.Min(sorted.Length - 1, (int)Math.Ceiling(p * sorted.Length) - 1)];
        return sorted.Length == 0 ? "no samples" : $"p50 {At(0.50):0.0} ms, p95 {At(0.95):0.0} ms";
    }

    private static async Task Charge(MongoSubscriptionUsageRepository ledger, string user, Func<string, Func<Task>, Task> phase)
    {
        var operation = Guid.NewGuid().ToString("D");
        var now = DateTime.UtcNow;
        await phase("lookup", () => ledger.GetSubscriptionAsync(user));
        await phase("authorize", () => ledger.AuthorizeAsync(new SubscriptionUsageEvent {
            OperationId = operation, UserId = user, ConsumingService = "WEB4", Endpoint = "POST /billed-request",
            MeterCategory = "api.request", Status = "authorized", RequestedUnits = 1, ReservedCostUsd = 0,
            RequestFingerprint = new string('a', 64), AuthorizedAtUtc = now, ExpiresAtUtc = now.AddMinutes(15) }, 0, default));
        await phase("start", () => ledger.StartAsync(new UsageStartRequest { UserId = user, OperationId = operation, ConsumingService = "WEB4" }, default));
        await phase("settle", () => ledger.SettleAsync(user, new UsageSettlementRequest {
            OperationId = operation, UserId = user, ConsumingService = "WEB4", Outcome = "succeeded", Provider = "test", Model = "test-model",
            ProviderRequestId = operation, PromptTokens = 1, Units = 1, ActualCostUsd = 0, EstimatedCostUsd = 0,
            CostSource = "test-measurement", PricingCatalogueVersion = "test-v1",
            ProviderReceipts = new() { new() { Provider = "test", Model = "test-model", ProviderRequestId = operation, PromptTokens = 1, Units = 1,
                ActualCostUsd = 0, CostSource = "test-measurement", PricingCatalogueVersion = "test-v1" } } }, default));
    }

    [OurWorldNativeFact]
    public async Task ReportTheCostOfAKeyedCharge()
    {
        await using var store = await TestLedger.Create("keyed_charge_cost");
        var ledger = new MongoSubscriptionUsageRepository(store.Store, "keyed-charge-cost-tests", TimeProvider.System, initializeEmptyLedger: true);
        var admin = new MongoClient(Environment.GetEnvironmentVariable(OurWorldNativeFactAttribute.Variable)).GetDatabase("admin");
        var report = new StringBuilder("Keyed charge cost\n");

        async Task<string> Customer()
        {
            var user = Guid.NewGuid().ToString("D");
            await ledger.SaveSubscriptionAsync(new SubscriptionRecord { UserId = user, PlanId = "silver", Status = "active" });
            await Charge(ledger, user, (_, run) => run()); // the first charge of a month creates the buckets; keep it out of the numbers
            return user;
        }

        const int Sequential = 100;
        var single = await Customer();
        foreach (var name in Phases)
        {
            // Run the phases before the measured one outside the counters, so each row holds that phase alone.
            var times = new List<double>();
            var total = new List<(Counters Before, Counters After)>();
            for (int i = 0; i < Sequential; i++)
                await Charge(ledger, single, async (phase, run) =>
                {
                    if (phase != name) { await run(); return; }
                    var before = await Read(admin);
                    var watch = Stopwatch.StartNew(); await run(); watch.Stop();
                    total.Add((before, await Read(admin)));
                    times.Add(watch.Elapsed.TotalMilliseconds);
                });
            var zero = new Counters(new(), 0, 0, 0, 0, 0, 0);
            var sum = total.Aggregate(zero, (acc, x) => new Counters(
                x.After.Commands.ToDictionary(c => c.Key, c => acc.Commands.GetValueOrDefault(c.Key) + c.Value - x.Before.Commands.GetValueOrDefault(c.Key)),
                acc.Returned + x.After.Returned - x.Before.Returned, acc.Inserted + x.After.Inserted - x.Before.Inserted,
                acc.Updated + x.After.Updated - x.Before.Updated, acc.Examined + x.After.Examined - x.Before.Examined,
                acc.BytesIn + x.After.BytesIn - x.Before.BytesIn, acc.BytesOut + x.After.BytesOut - x.Before.BytesOut));
            report.Append($"one at a time, {name}: {Percentiles(times)}; {PerCharge(zero, sum, Sequential)}\n");
        }
        Assert.Equal(1 + Phases.Length * Sequential, (await ledger.GetAggregateAsync(single, default)).MonthlyRequests);

        foreach (var concurrency in new[] { 10, 50 })
        {
            var user = await Customer();
            const int Rounds = 4;
            var beforeReply = new ConcurrentBag<double>(); var whole = new ConcurrentBag<double>(); var failures = new ConcurrentBag<string>();
            var before = await Read(admin);
            for (int round = 0; round < Rounds; round++)
                await Task.WhenAll(Enumerable.Range(0, concurrency).Select(_ => Task.Run(async () =>
                {
                    var watch = Stopwatch.StartNew();
                    try
                    {
                        await Charge(ledger, user, async (phase, run) => { await run(); if (phase == "start") beforeReply.Add(watch.Elapsed.TotalMilliseconds); });
                        whole.Add(watch.Elapsed.TotalMilliseconds);
                    }
                    catch (Exception ex) { failures.Add(ex.GetType().Name + ": " + ex.Message); }
                })));
            var after = await Read(admin);
            report.Append($"{concurrency} at once for one customer, before the reply: {Percentiles(beforeReply)}; whole charge: {Percentiles(whole)}; " +
                $"failed {failures.Count}/{concurrency * Rounds} {failures.FirstOrDefault()}; per charge {PerCharge(before, after, concurrency * Rounds)}\n");
            if (failures.IsEmpty)
                Assert.Equal(1 + concurrency * Rounds, (await ledger.GetAggregateAsync(user, default)).MonthlyRequests);
        }

        output.WriteLine(report.ToString());
        var file = Environment.GetEnvironmentVariable("BILLING_CHARGE_COST_REPORT");
        if (!string.IsNullOrWhiteSpace(file)) await File.WriteAllTextAsync(file, report.ToString());
    }
}
