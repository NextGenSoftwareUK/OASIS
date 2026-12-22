using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using MongoDB.Bson;
using MongoDB.Driver;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.OurWorld;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription.Ledger;
using Old = NextGenSoftware.OASIS.API.ONODE.WebAPI.Benchmarks.FrozenRawMongoBaseline;
using New = NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription;
using NewReconciliation = NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.SubscriptionReconciliation;
using MongoSource = NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.MongoDBOASIS;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Benchmarks;

/// <summary>
/// Holon billing benchmark: the frozen raw-MongoDB billing path (<c>FrozenRawMongoBaseline</c>, the code as of commit 7d394d8166)
/// against the holon ledger path that replaced it, on one local MongoDB replica set (never a shared cluster; loopback only).
/// Each side gets its own throwaway database that is dropped at the end. Measures (1) the latency of one billed request
/// (authorize, start, settle), (2) on-disk size per 10,000 usage records, (3) reconciler run time over the same data, writes
/// results.json and results.md, and exits 1 when a budget is exceeded.
/// </summary>
public static class Program
{
    private const double LatencyBudgetMs = 5.0;      // new p95 minus old p95, per billed request
    private const double StorageBudgetRatio = 2.0;   // new total size divided by old total size

    public static async Task<int> Main(string[] args)
    {
        try { return await Run(args); }
        catch (Exception error) { Console.Error.WriteLine("BENCHMARK ERROR: " + error); return 2; }
    }

    private static async Task<int> Run(string[] args)
    {
        string uri = Environment.GetEnvironmentVariable("BENCH_MONGODB_URI") ?? Environment.GetEnvironmentVariable("SUBSCRIPTION_TEST_MONGODB_URI")
            ?? throw new InvalidOperationException("Set BENCH_MONGODB_URI to the local MongoDB replica set (mongodb://127.0.0.1:27029/?replicaSet=oasisRecoveryRs).");
        if (new MongoUrl(uri).Servers.Any(s => s.Host != "127.0.0.1" && s.Host != "localhost"))
            throw new InvalidOperationException("The benchmark runs only against a loopback MongoDB replica set, never a shared cluster.");
        int records = IntArg(args, "--records", 3_000), warmup = IntArg(args, "--warmup", 100), users = IntArg(args, "--users", 50);
        string output = StringArg(args, "--out", "benchmark-results");
        Directory.CreateDirectory(output);

        var client = new MongoClient(uri);
        string suffix = Guid.NewGuid().ToString("N");
        string oldDatabase = "bench_old_" + suffix, newDatabase = "bench_new_" + suffix;
        var userIds = Enumerable.Range(0, users).Select(_ => Guid.NewGuid().ToString("D")).ToArray();
        try
        {
            Console.WriteLine($"Old (frozen raw MongoDB) path: {records} billed requests + {warmup} warm-up, {users} subscribers");
            var oldSide = await OldSide.Create(client, oldDatabase, userIds);
            var oldRun = await Measure(oldSide, userIds, warmup, records);
            var oldStorage = await Storage(client, oldDatabase);
            var oldReconcile = await Reconcile(oldSide, userIds);

            Console.WriteLine($"New (holon ledger) path: {records} billed requests + {warmup} warm-up, {users} subscribers");
            var newSide = await NewSide.Create(uri, newDatabase, userIds);
            var newRun = await Measure(newSide, userIds, warmup, records);
            var newStorage = await Storage(client, newDatabase);
            var newReconcile = await Reconcile(newSide, userIds);

            double scale = 10_000.0 / records;
            double deltaP95 = newRun.Total.P95 - oldRun.Total.P95, deltaP50 = newRun.Total.P50 - oldRun.Total.P50;
            double ratio = newStorage.TotalSize / (double)Math.Max(1, oldStorage.TotalSize);
            bool latencyPass = deltaP95 < LatencyBudgetMs, storagePass = ratio < StorageBudgetRatio;
            var result = new
            {
                generatedAtUtc = DateTime.UtcNow, records, warmup, users,
                baseline = "FrozenRawMongoBaseline = Services/Subscription and Services/SubscriptionReconciliation at commit 7d394d8166",
                budgets = new { addedP95LatencyMs = LatencyBudgetMs, storageRatio = StorageBudgetRatio },
                latency = new { old = oldRun, @new = newRun, deltaP50Ms = deltaP50, deltaP95Ms = deltaP95, pass = latencyPass },
                storage = new
                {
                    old = Scaled(oldStorage, scale), @new = Scaled(newStorage, scale), unit = "bytes per 10,000 usage records",
                    ratioTotalSize = ratio, pass = storagePass,
                    oldCollections = oldStorage.Collections, newCollections = newStorage.Collections
                },
                reconcile = new { old = oldReconcile, @new = newReconcile, ratio = newReconcile.TotalSeconds / Math.Max(1e-9, oldReconcile.TotalSeconds) },
                passed = latencyPass && storagePass
            };
            await System.IO.File.WriteAllTextAsync(Path.Combine(output, "results.json"), JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true }));
            string markdown = Markdown(records, oldRun, newRun, deltaP50, deltaP95, latencyPass, Scaled(oldStorage, scale), Scaled(newStorage, scale), ratio, storagePass, oldReconcile, newReconcile, oldStorage, newStorage);
            await System.IO.File.WriteAllTextAsync(Path.Combine(output, "results.md"), markdown);
            Console.WriteLine(markdown);
            return latencyPass && storagePass ? 0 : 1;
        }
        finally
        {
            await client.DropDatabaseAsync(oldDatabase);
            await client.DropDatabaseAsync(newDatabase);
        }
    }

    // ---- measurement -------------------------------------------------------------------------------------------------

    private sealed record Percentiles(double P50, double P95, double P99, double Mean, double Max);
    private sealed record LatencyRun(int Requests, Percentiles Total, Percentiles Authorize, Percentiles Start, Percentiles Settle);
    private sealed record StorageSize(long DataSize, long StorageBytes, long IndexSize, long TotalSize, long Objects, Dictionary<string, long> Collections);
    private sealed record ReconcileRun(int Accounts, double TotalSeconds, double MeanMs, int Findings);

    private interface IBillingSide
    {
        Task<(double Authorize, double Start, double Settle)> BilledRequest(string userId);
        Task<(int Findings, double Ms)> Reconcile(string userId, string month);
        Task InitializeReconciler();
    }

    private static async Task<LatencyRun> Measure(IBillingSide side, string[] userIds, int warmup, int requests)
    {
        var clock = Stopwatch.StartNew();
        for (int i = 0; i < warmup; i++) { await side.BilledRequest(userIds[i % userIds.Length]); if ((i + 1) % 50 == 0) Console.WriteLine($"  warm-up {i + 1}/{warmup} ({clock.Elapsed.TotalSeconds:F0}s)"); }
        var total = new double[requests]; var a = new double[requests]; var s = new double[requests]; var t = new double[requests];
        for (int i = 0; i < requests; i++)
        {
            var (auth, start, settle) = await side.BilledRequest(userIds[i % userIds.Length]);
            a[i] = auth; s[i] = start; t[i] = settle; total[i] = auth + start + settle;
            if ((i + 1) % 250 == 0) Console.WriteLine($"  request {i + 1}/{requests} ({clock.Elapsed.TotalSeconds:F0}s, last {total[i]:F1} ms)");
        }
        return new LatencyRun(requests, Pct(total), Pct(a), Pct(s), Pct(t));
    }

    private static Percentiles Pct(double[] values)
    {
        var sorted = values.OrderBy(v => v).ToArray();
        double At(double q) => sorted[Math.Min(sorted.Length - 1, (int)Math.Ceiling(q * sorted.Length) - 1)];
        return new Percentiles(At(0.50), At(0.95), At(0.99), sorted.Average(), sorted[^1]);
    }

    private static async Task<StorageSize> Storage(MongoClient client, string database)
    {
        var db = client.GetDatabase(database);
        var stats = await db.RunCommandAsync<BsonDocument>(new BsonDocument { { "dbStats", 1 }, { "scale", 1 } });
        long Long(string name) => stats.TryGetValue(name, out var v) && v.IsNumeric ? v.ToInt64() : 0;
        var collections = new Dictionary<string, long>();
        foreach (string name in await (await db.ListCollectionNamesAsync()).ToListAsync())
        {
            var c = await db.RunCommandAsync<BsonDocument>(new BsonDocument { { "collStats", name } });
            long size(string n) => c.TryGetValue(n, out var v) && v.IsNumeric ? v.ToInt64() : 0;
            collections[name] = size("storageSize") + size("totalIndexSize");
        }
        long storage = Long("storageSize"), index = Long("indexSize");
        return new StorageSize(Long("dataSize"), storage, index, storage + index, Long("objects"), collections);
    }

    private static object Scaled(StorageSize s, double scale) => new
    {
        dataSize = (long)(s.DataSize * scale), storageSize = (long)(s.StorageBytes * scale), indexSize = (long)(s.IndexSize * scale),
        totalSize = (long)(s.TotalSize * scale), objects = (long)(s.Objects * scale)
    };

    private static async Task<ReconcileRun> Reconcile(IBillingSide side, string[] userIds)
    {
        string month = DateTime.UtcNow.ToString("yyyy-MM", CultureInfo.InvariantCulture);
        await side.InitializeReconciler();
        await side.Reconcile(userIds[0], month); // warm-up (not counted)
        int findings = 0; var watch = Stopwatch.StartNew();
        foreach (string user in userIds) findings += (await side.Reconcile(user, month)).Findings;
        watch.Stop();
        return new ReconcileRun(userIds.Length, watch.Elapsed.TotalSeconds, watch.Elapsed.TotalMilliseconds / userIds.Length, findings);
    }

    // ---- the two sides -----------------------------------------------------------------------------------------------

    private static double Ms(Stopwatch w) => w.Elapsed.TotalMilliseconds;

    private sealed class OldPolicy : Old.ISubscriptionUsagePolicyProvider
    {
        public Old.SubscriptionUsagePolicy GetPolicy(string plan, int karma) =>
            new() { MonthlyRequestLimit = -1, DailyCallLimit = 0, DailyTokenLimit = 0, MonthlyBudgetUsd = 100m };
    }

    private sealed class NewPolicy : New.ISubscriptionUsagePolicyProvider
    {
        public New.SubscriptionUsagePolicy GetPolicy(string plan, int karma) =>
            new() { MonthlyRequestLimit = -1, DailyCallLimit = 0, DailyTokenLimit = 0, MonthlyBudgetUsd = 100m };
    }

    private sealed class OldSide : IBillingSide
    {
        private readonly Old.FrozenRawMongoUsageRepository repo; private readonly Old.FrozenRawMongoUsageReconciler reconciler;
        private OldSide(Old.FrozenRawMongoUsageRepository repo, Old.FrozenRawMongoUsageReconciler reconciler) { this.repo = repo; this.reconciler = reconciler; }

        public static async Task<OldSide> Create(MongoClient client, string database, string[] users)
        {
            var db = client.GetDatabase(database);
            await db.GetCollection<BsonDocument>("subscription_usage_migrations").InsertOneAsync(new BsonDocument
            { { "_id", "v1-opening-balance" }, { "InitializationMode", "benchmark" }, { "Actor", "benchmark" }, { "CompletedAtUtc", DateTime.UtcNow } });
            foreach (string user in users)
                await db.GetCollection<Old.SubscriptionRecord>("subscription_records").InsertOneAsync(new() { UserId = user, PlanId = "enterprise", Status = "free" });
            return new OldSide(new Old.FrozenRawMongoUsageRepository(client, database, TimeProvider.System, new OldPolicy(), initializeEmptyLedger: true),
                new Old.FrozenRawMongoUsageReconciler(client, database, TimeProvider.System));
        }

        public async Task<(double, double, double)> BilledRequest(string userId)
        {
            string op = Guid.NewGuid().ToString("D"); var now = DateTime.UtcNow;
            var request = new Old.SubscriptionUsageEvent
            {
                OperationId = op, UserId = userId, ConsumingService = "WEB4", Endpoint = "GET /benchmark", MeterCategory = "api.request", RequestedUnits = 1,
                RequestFingerprint = new string('a', 64), Status = "authorized", PlanId = "enterprise", AuthorizedAtUtc = now, ExpiresAtUtc = now.AddMinutes(5)
            };
            var w = Stopwatch.StartNew(); await repo.AuthorizeAsync(request, 0, default); double a = Ms(w);
            w.Restart(); await repo.StartAsync(new() { OperationId = op, UserId = userId, ConsumingService = "WEB4" }, default); double s = Ms(w);
            w.Restart();
            await repo.SettleAsync(userId, new NextGenSoftware.OASIS.API.Core.Services.Subscriptions.UsageSettlementRequest
            {
                OperationId = op, UserId = userId, ConsumingService = "WEB4", Outcome = "succeeded", Provider = "benchmark", Model = "benchmark-model", ProviderRequestId = op,
                PromptTokens = 1, ActualCostUsd = 0, EstimatedCostUsd = 0, Units = 1, CostSource = "benchmark-measurement", PricingCatalogueVersion = "benchmark-v1",
                ProviderReceipts = new() { new() { Provider = "benchmark", Model = "benchmark-model", ProviderRequestId = op, PromptTokens = 1, Units = 1, ActualCostUsd = 0,
                    CostSource = "benchmark-measurement", PricingCatalogueVersion = "benchmark-v1" } }
            }, default);
            return (a, s, Ms(w));
        }

        public Task InitializeReconciler() => reconciler.InitializeAsync(default);
        public async Task<(int, double)> Reconcile(string userId, string month)
        {
            var w = Stopwatch.StartNew(); var report = await reconciler.ReconcileAsync(userId, month, default); return (report.Findings.Count, Ms(w));
        }
    }

    private sealed class NewSide : IBillingSide
    {
        private readonly New.MongoSubscriptionUsageRepository repo; private readonly NewReconciliation.MongoUsageReconciler reconciler;
        private NewSide(New.MongoSubscriptionUsageRepository repo, NewReconciliation.MongoUsageReconciler reconciler) { this.repo = repo; this.reconciler = reconciler; }

        public static async Task<NewSide> Create(string uri, string database, string[] users)
        {
            var provider = new MongoSource(uri, database);
            var activated = await provider.ActivateProviderAsync();
            if (activated.IsError) throw new InvalidOperationException(activated.Message);
            var dna = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS {
                HyperDriveMode = HyperDriveModes.V2, StorageProviders = new StorageProviderSettings { LogSwitchingProviders = false } } };
            var registry = new ProviderManager(null, dna) { IsAutoFailOverEnabled = false, IsAutoReplicationEnabled = false, IsAutoLoadBalanceEnabled = false };
            var ledger = new LedgerStore(new OurWorldHolonStore(new HolonManager(provider, dna, registry), provider, Guid.NewGuid()));
            await ledger.RunAsync((s, ct) => { s.Insert(LedgerKinds.UsageMigrations, new UsageMigrationRecord
                { Id = UsageMigrationRecord.MarkerId, InitializationMode = "benchmark", Actor = "benchmark", CompletedAtUtc = DateTime.UtcNow }); return Task.FromResult(true); }, default);
            foreach (string user in users)
                await ledger.RunAsync((s, ct) => { s.Insert(LedgerKinds.Subscriptions, new New.SubscriptionRecord { UserId = user, PlanId = "enterprise", Status = "free" }); return Task.FromResult(true); }, default);
            return new NewSide(new New.MongoSubscriptionUsageRepository(ledger, database, TimeProvider.System, new NewPolicy(), initializeEmptyLedger: true),
                new NewReconciliation.MongoUsageReconciler(ledger, TimeProvider.System));
        }

        public async Task<(double, double, double)> BilledRequest(string userId)
        {
            string op = Guid.NewGuid().ToString("D"); var now = DateTime.UtcNow;
            var request = new New.SubscriptionUsageEvent
            {
                OperationId = op, UserId = userId, ConsumingService = "WEB4", Endpoint = "GET /benchmark", MeterCategory = "api.request", RequestedUnits = 1,
                RequestFingerprint = new string('a', 64), Status = "authorized", PlanId = "enterprise", AuthorizedAtUtc = now, ExpiresAtUtc = now.AddMinutes(5)
            };
            var w = Stopwatch.StartNew(); await repo.AuthorizeAsync(request, 0, default); double a = Ms(w);
            w.Restart(); await repo.StartAsync(new() { OperationId = op, UserId = userId, ConsumingService = "WEB4" }, default); double s = Ms(w);
            w.Restart();
            await repo.SettleAsync(userId, new NextGenSoftware.OASIS.API.Core.Services.Subscriptions.UsageSettlementRequest
            {
                OperationId = op, UserId = userId, ConsumingService = "WEB4", Outcome = "succeeded", Provider = "benchmark", Model = "benchmark-model", ProviderRequestId = op,
                PromptTokens = 1, ActualCostUsd = 0, EstimatedCostUsd = 0, Units = 1, CostSource = "benchmark-measurement", PricingCatalogueVersion = "benchmark-v1",
                ProviderReceipts = new() { new() { Provider = "benchmark", Model = "benchmark-model", ProviderRequestId = op, PromptTokens = 1, Units = 1, ActualCostUsd = 0,
                    CostSource = "benchmark-measurement", PricingCatalogueVersion = "benchmark-v1" } }
            }, default);
            return (a, s, Ms(w));
        }

        public Task InitializeReconciler() => Task.CompletedTask; // holon kinds need no index set-up
        public async Task<(int, double)> Reconcile(string userId, string month)
        {
            var w = Stopwatch.StartNew(); var report = await reconciler.ReconcileAsync(userId, month, default); return (report.Findings.Count, Ms(w));
        }
    }

    // ---- report ------------------------------------------------------------------------------------------------------

    private static string Markdown(int records, LatencyRun o, LatencyRun n, double dP50, double dP95, bool latencyPass, object oldScaled, object newScaled,
        double ratio, bool storagePass, ReconcileRun oldR, ReconcileRun newR, StorageSize oldS, StorageSize newS)
    {
        string F(double v) => v.ToString("0.00", CultureInfo.InvariantCulture);
        string Mb(long b) => (b / 1048576.0).ToString("0.00", CultureInfo.InvariantCulture) + " MiB";
        double scale = 10_000.0 / records;
        var sb = new StringBuilder();
        sb.AppendLine("### Holon billing benchmark (old raw MongoDB path vs holon ledger)");
        sb.AppendLine();
        sb.AppendLine($"{records} billed requests per side on a local MongoDB replica set. Each request is authorize, start and settle.");
        sb.AppendLine();
        sb.AppendLine("| Metric | Old (raw Mongo) | New (holon ledger) | Difference | Budget | Result |");
        sb.AppendLine("|---|---|---|---|---|---|");
        sb.AppendLine($"| Request p50 (ms) | {F(o.Total.P50)} | {F(n.Total.P50)} | {F(dP50)} | n/a | n/a |");
        sb.AppendLine($"| Request p95 (ms) | {F(o.Total.P95)} | {F(n.Total.P95)} | {F(dP95)} | < {LatencyBudgetMs:0.0} ms added | {(latencyPass ? "PASS" : "FAIL")} |");
        sb.AppendLine($"| Request p99 (ms) | {F(o.Total.P99)} | {F(n.Total.P99)} | {F(n.Total.P99 - o.Total.P99)} | n/a | n/a |");
        sb.AppendLine($"| Authorize p95 (ms) | {F(o.Authorize.P95)} | {F(n.Authorize.P95)} | {F(n.Authorize.P95 - o.Authorize.P95)} | n/a | n/a |");
        sb.AppendLine($"| Start p95 (ms) | {F(o.Start.P95)} | {F(n.Start.P95)} | {F(n.Start.P95 - o.Start.P95)} | n/a | n/a |");
        sb.AppendLine($"| Settle p95 (ms) | {F(o.Settle.P95)} | {F(n.Settle.P95)} | {F(n.Settle.P95 - o.Settle.P95)} | n/a | n/a |");
        sb.AppendLine($"| Storage per 10,000 records, data + indexes on disk | {Mb((long)(oldS.TotalSize * scale))} | {Mb((long)(newS.TotalSize * scale))} | x{F(ratio)} | < x{StorageBudgetRatio:0.0} | {(storagePass ? "PASS" : "FAIL")} |");
        sb.AppendLine($"| Storage per 10,000 records, uncompressed data | {Mb((long)(oldS.DataSize * scale))} | {Mb((long)(newS.DataSize * scale))} | x{F(newS.DataSize / (double)Math.Max(1, oldS.DataSize))} | n/a | n/a |");
        sb.AppendLine($"| Reconciler, {oldR.Accounts} accounts (s) | {F(oldR.TotalSeconds)} | {F(newR.TotalSeconds)} | x{F(newR.TotalSeconds / Math.Max(1e-9, oldR.TotalSeconds))} | none set | n/a |");
        sb.AppendLine($"| Reconciler mean per account (ms) | {F(oldR.MeanMs)} | {F(newR.MeanMs)} | {F(newR.MeanMs - oldR.MeanMs)} | none set | n/a |");
        sb.AppendLine();
        sb.AppendLine("On-disk size by collection after the run (bytes, storage plus indexes):");
        sb.AppendLine();
        sb.AppendLine("| Side | Collection | Bytes |");
        sb.AppendLine("|---|---|---|");
        foreach (var c in oldS.Collections.OrderByDescending(x => x.Value).Take(8)) sb.AppendLine($"| old | {c.Key} | {c.Value} |");
        foreach (var c in newS.Collections.OrderByDescending(x => x.Value).Take(8)) sb.AppendLine($"| new | {c.Key} | {c.Value} |");
        sb.AppendLine();
        sb.AppendLine(latencyPass && storagePass ? "**Within budget.**" : "**OVER BUDGET.** See Docs/WIP/Release and Status/THREE_DATABASES_WORK_LOG.md (holon billing benchmark) for the Core-side fixes.");
        return sb.ToString();
    }

    private static int IntArg(string[] args, string name, int fallback)
    {
        int i = Array.IndexOf(args, name);
        return i >= 0 && i + 1 < args.Length ? int.Parse(args[i + 1], CultureInfo.InvariantCulture) : fallback;
    }

    private static string StringArg(string[] args, string name, string fallback)
    {
        int i = Array.IndexOf(args, name);
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : fallback;
    }
}
