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
public static partial class Program
{
    private const double LatencyBudgetMs = 25.0;     // new p95 minus old p95, per billed request (Tech Lead budget, 23 Dec 2026; was 5 ms)
    private const double StorageBudgetRatio = 10.0;  // new total size divided by old total size (Tech Lead budget, 23 Dec 2026; was 2x)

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
        int records = IntArg(args, "--records", 1_000), warmup = IntArg(args, "--warmup", 100), users = IntArg(args, "--users", 50);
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
            var profiler = new CommandProfiler(client.GetDatabase(newDatabase), newDatabase);
            var newRun = await Measure(newSide, userIds, warmup, records, newSide, profiler);
            var commands = await profiler.Probe(newSide, userIds[0], records, "final");
            var newStorage = await Storage(client, newDatabase);
            var newReconcile = await Reconcile(newSide, userIds);
            var leased = await MeasureLeases(client, uri);

            double scale = 10_000.0 / records;
            double deltaP95 = newRun.Total.P95 - oldRun.Total.P95, deltaP50 = newRun.Total.P50 - oldRun.Total.P50;
            double ratio = newStorage.TotalSize / (double)Math.Max(1, oldStorage.TotalSize);
            bool latencyPass = deltaP95 < LatencyBudgetMs, storagePass = ratio < StorageBudgetRatio;
            var result = new
            {
                generatedAtUtc = DateTime.UtcNow, records, warmup, users,
                baseline = "FrozenRawMongoBaseline = Services/Subscription and Services/SubscriptionReconciliation at commit 7d394d8166",
                budgets = new { addedP95LatencyMs = LatencyBudgetMs, storageRatio = StorageBudgetRatio },
                commandsPerRequest = commands,
                latency = new { old = oldRun, @new = newRun, deltaP50Ms = deltaP50, deltaP95Ms = deltaP95, pass = latencyPass },
                storage = new
                {
                    old = Scaled(oldStorage, scale), @new = Scaled(newStorage, scale), unit = "bytes per 10,000 usage records",
                    ratioTotalSize = ratio, pass = storagePass,
                    oldCollections = oldStorage.Collections, newCollections = newStorage.Collections,
                    oldDocuments = oldStorage.Documents.ToDictionary(x => x.Key, x => new { documents = x.Value.Count, averageBytes = x.Value.AvgBytes }),
                    newDocuments = newStorage.Documents.ToDictionary(x => x.Key, x => new { documents = x.Value.Count, averageBytes = x.Value.AvgBytes })
                },
                reconcile = new { old = oldReconcile, @new = newReconcile, ratio = newReconcile.TotalSeconds / Math.Max(1e-9, oldReconcile.TotalSeconds) },
                leased,
                // The gate is the leased path; the per-operation figures above are kept for comparison.
                passed = LeasedPass(leased, oldRun.Total.P95)
            };
            await System.IO.File.WriteAllTextAsync(Path.Combine(output, "results.json"), JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true }));
            string markdown = Markdown(records, oldRun, newRun, deltaP50, deltaP95, latencyPass, Scaled(oldStorage, scale), Scaled(newStorage, scale), ratio, storagePass, oldReconcile, newReconcile, oldStorage, newStorage, commands)
                + Environment.NewLine + LeasedMarkdown(leased, oldRun.Total.P95);
            await System.IO.File.WriteAllTextAsync(Path.Combine(output, "results.md"), markdown);
            await System.IO.File.WriteAllTextAsync(Path.Combine(output, "diagnostics.txt"), profiler.Report());
            Console.WriteLine(markdown);
            return LeasedPass(leased, oldRun.Total.P95) ? 0 : 1;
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
    /// <summary>MongoDB commands one billed request issues on the holon side, from the server profiler (authorize, start, settle and their sum).</summary>
    private sealed record CommandsPerRequest(double Authorize, double Start, double Settle, double Total);
    private sealed record StorageSize(long DataSize, long StorageBytes, long IndexSize, long TotalSize, long Objects, Dictionary<string, long> Collections,
        Dictionary<string, (long Count, long AvgBytes)> Documents);
    private sealed record ReconcileRun(int Accounts, double TotalSeconds, double MeanMs, int Findings);

    private interface IBillingSide
    {
        Task<(double Authorize, double Start, double Settle)> BilledRequest(string userId);
        Task<(int Findings, double Ms)> Reconcile(string userId, string month);
        Task InitializeReconciler();
    }

    private static async Task<LatencyRun> Measure(IBillingSide side, string[] userIds, int warmup, int requests,
        NewSide observed = null, CommandProfiler profiler = null)
    {
        var clock = Stopwatch.StartNew();
        for (int i = 0; i < warmup; i++) { await side.BilledRequest(userIds[i % userIds.Length]); if ((i + 1) % 50 == 0) Console.WriteLine($"  warm-up {i + 1}/{warmup} ({clock.Elapsed.TotalSeconds:F0}s)"); }
        var total = new double[requests]; var a = new double[requests]; var s = new double[requests]; var t = new double[requests];
        for (int i = 0; i < requests; i++)
        {
            var (auth, start, settle) = await side.BilledRequest(userIds[i % userIds.Length]);
            a[i] = auth; s[i] = start; t[i] = settle; total[i] = auth + start + settle;
            if ((i + 1) % 250 == 0)
            {
                Console.WriteLine($"  request {i + 1}/{requests} ({clock.Elapsed.TotalSeconds:F0}s, last {total[i]:F1} ms)");
                // Diagnostic probe requests are extra requests: they are not part of the measured samples above.
                if (profiler != null && observed != null) await profiler.Probe(observed, userIds[0], i + 1, "after " + (i + 1) + " requests");
            }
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
        var documents = new Dictionary<string, (long Count, long AvgBytes)>();
        foreach (string name in await (await db.ListCollectionNamesAsync()).ToListAsync())
        {
            var c = await db.RunCommandAsync<BsonDocument>(new BsonDocument { { "collStats", name } });
            long size(string n) => c.TryGetValue(n, out var v) && v.IsNumeric ? v.ToInt64() : 0;
            collections[name] = size("storageSize") + size("totalIndexSize");
            documents[name] = (size("count"), size("avgObjSize"));
        }
        long storage = Long("storageSize"), index = Long("indexSize");
        return new StorageSize(Long("dataSize"), storage, index, storage + index, Long("objects"), collections, documents);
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

    // One billed request on both sides, built once so the two paths receive identical input.
    private static NextGenSoftware.OASIS.API.Core.Services.Subscriptions.UsageAuthorizationRequest AuthorizationRequest(string operationId) => new()
    {
        OperationId = operationId, ConsumingService = "WEB4", Endpoint = "GET /benchmark", MeterCategory = "api.request", RequestedUnits = 1,
        EstimatedCostUsd = 0, RequestFingerprint = new string('a', 64)
    };

    private static NextGenSoftware.OASIS.API.Core.Services.Subscriptions.UsageSettlementRequest SettlementRequest(string userId, string operationId) => new()
    {
        OperationId = operationId, UserId = userId, ConsumingService = "WEB4", Outcome = "succeeded", Provider = "benchmark", Model = "benchmark-model", ProviderRequestId = operationId,
        PromptTokens = 1, ActualCostUsd = 0, EstimatedCostUsd = 0, Units = 1, CostSource = "benchmark-measurement", PricingCatalogueVersion = "benchmark-v1",
        ProviderReceipts = new() { new() { Provider = "benchmark", Model = "benchmark-model", ProviderRequestId = operationId, PromptTokens = 1, Units = 1, ActualCostUsd = 0,
            CostSource = "benchmark-measurement", PricingCatalogueVersion = "benchmark-v1" } }
    };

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
        // The public billing path: SubscriptionService (what the usage controller and the local authority call) for authorize and
        // settle, the repository's start (what the start endpoint calls). Both sides use the same shape.
        private readonly Old.FrozenRawMongoUsageRepository repo; private readonly Old.SubscriptionService service; private readonly Old.FrozenRawMongoUsageReconciler reconciler;
        private OldSide(Old.FrozenRawMongoUsageRepository repo, Old.FrozenRawMongoUsageReconciler reconciler)
        { this.repo = repo; this.reconciler = reconciler; service = new Old.SubscriptionService(null, repo, repo); }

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
            string op = Guid.NewGuid().ToString("D");
            var w = Stopwatch.StartNew();
            var decision = await service.AuthorizeUsageAsync(userId, 0, AuthorizationRequest(op), default); double a = Ms(w);
            if (!decision.Allowed) throw new InvalidOperationException("Old path denied the benchmark request: " + decision.Code + " " + decision.Message);
            w.Restart(); await repo.StartAsync(new() { OperationId = op, UserId = userId, ConsumingService = "WEB4" }, default); double s = Ms(w);
            w.Restart();
            await service.SettleUsageAsync(userId, SettlementRequest(userId, op), default);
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
        // The public billing path, as on the old side: SubscriptionService for authorize and settle, the repository's start.
        private readonly New.MongoSubscriptionUsageRepository repo; private readonly New.SubscriptionService service; private readonly NewReconciliation.MongoUsageReconciler reconciler;
        private NewSide(New.MongoSubscriptionUsageRepository repo, NewReconciliation.MongoUsageReconciler reconciler)
        { this.repo = repo; this.reconciler = reconciler; service = new New.SubscriptionService(null, repo, repo); }

        public static async Task<NewSide> Create(string uri, string database, string[] users)
        {
            var (ledger, _, repository, _) = await CreateLedger(uri, database, users);
            return new NewSide(repository, new NewReconciliation.MongoUsageReconciler(ledger, TimeProvider.System));
        }

        /// <summary>A holon ledger on a fresh database with subscribed users and its per-operation repository.</summary>
        internal static async Task<(LedgerStore Ledger, MongoSource Provider, New.MongoSubscriptionUsageRepository Repository,
            New.MongoSubscriptionUsageRepository Billing)> CreateLedger(string uri, string database, string[] users)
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
            var repository = new New.MongoSubscriptionUsageRepository(ledger, database, TimeProvider.System, new NewPolicy(), initializeEmptyLedger: true);
            return (ledger, provider, repository, repository);
        }

        public Task<(double, double, double)> BilledRequest(string userId) => BilledRequest(userId, null);

        /// <summary>One billed request. The observer (diagnostic probes only) is called around each phase, outside its stopwatch.</summary>
        public async Task<(double, double, double)> BilledRequest(string userId, IPhaseObserver observer)
        {
            string op = Guid.NewGuid().ToString("D");
            if (observer != null) await observer.Before("authorize");
            var w = Stopwatch.StartNew();
            var decision = await service.AuthorizeUsageAsync(userId, 0, AuthorizationRequest(op), default); double a = Ms(w);
            if (!decision.Allowed) throw new InvalidOperationException("New path denied the benchmark request: " + decision.Code + " " + decision.Message);
            if (observer != null) { await observer.After("authorize"); await observer.Before("start"); }
            w.Restart(); await repo.StartAsync(new() { OperationId = op, UserId = userId, ConsumingService = "WEB4" }, default); double s = Ms(w);
            if (observer != null) { await observer.After("start"); await observer.Before("settle"); }
            w.Restart();
            await service.SettleUsageAsync(userId, SettlementRequest(userId, op), default);
            double t = Ms(w);
            if (observer != null) await observer.After("settle");
            return (a, s, t);
        }

        public Task InitializeReconciler() => Task.CompletedTask; // holon kinds need no index set-up
        public async Task<(int, double)> Reconcile(string userId, string month)
        {
            var w = Stopwatch.StartNew(); var report = await reconciler.ReconcileAsync(userId, month, default); return (report.Findings.Count, Ms(w));
        }
    }

    // ---- diagnostics -------------------------------------------------------------------------------------------------

    private interface IPhaseObserver
    {
        Task Before(string phase);
        Task After(string phase);
    }

    /// <summary>
    /// Explains where a billed request spends its time inside MongoDB, on the NEW side only. The ledger builds its own MongoDB
    /// client inside the storage provider, so the driver's CommandSucceeded events cannot be subscribed from here; the server's
    /// own database profiler (level 2, this throwaway database only) records the same commands and also their plan
    /// (COLLSCAN or IXSCAN) and the documents they examined, which is what exposes a per-request cost that grows with the data.
    /// It is switched on only for a few extra probe requests after every 250 requests, never for the measured ones, so it does
    /// not distort the latency numbers (the probes add about ten billed requests to the data, under 1%). Per probe it prints the commands per phase and the top 10 by total server time.
    /// </summary>
    private sealed class CommandProfiler : IPhaseObserver
    {
        private const int ProbeRequests = 2, Top = 10;
        private readonly IMongoDatabase database;
        private readonly string databaseName;
        private readonly StringBuilder log = new();
        private readonly Dictionary<string, Aggregate> window = new();
        private readonly Dictionary<string, PhaseTotals> phases = new();

        private sealed class Aggregate { public long Count; public double Millis; public long DocsExamined; public long KeysExamined; }
        private sealed class PhaseTotals { public long Commands, CollectionScans, DocsExamined; public double Millis; }

        public CommandProfiler(IMongoDatabase database, string databaseName) { this.database = database; this.databaseName = databaseName; }

        public string Report() => log.ToString();

        private void Say(string line) { Console.WriteLine(line); log.AppendLine(line); }

        public async Task<CommandsPerRequest> Probe(NewSide side, string userId, int afterRequests, string label)
        {
            window.Clear(); phases.Clear();
            try
            {
                for (int i = 0; i < ProbeRequests; i++) await side.BilledRequest(userId, this);
            }
            finally
            {
                // Leave no profile collection behind: the storage figures are measured afterwards.
                await SetLevel(0);
                try { await database.DropCollectionAsync("system.profile"); } catch (MongoException) { }
            }
            Say($"  MongoDB commands per billed request, {label} (server profiler, {ProbeRequests} probe requests, per request):");
            foreach (var phase in new[] { "authorize", "start", "settle" })
            {
                if (!phases.TryGetValue(phase, out var p)) continue;
                Say($"    {phase,-9} commands {p.Commands / (double)ProbeRequests,6:F1}  full collection scans {p.CollectionScans / (double)ProbeRequests,5:F1}  " +
                    $"documents examined {p.DocsExamined / (double)ProbeRequests,9:F0}  server ms {p.Millis / ProbeRequests,8:F1}");
            }
            Say($"  Top {Top} commands by total server time (count, total ms, docs examined, plan, command collection filter shape):");
            foreach (var entry in window.OrderByDescending(x => x.Value.Millis).Take(Top))
                Say($"    {entry.Value.Count,4}x {entry.Value.Millis,8:F1} ms {entry.Value.DocsExamined,9} docs  {entry.Key}");
            double Per(string phase) => phases.TryGetValue(phase, out var totals) ? totals.Commands / (double)ProbeRequests : 0;
            var summary = new CommandsPerRequest(Per("authorize"), Per("start"), Per("settle"), Per("authorize") + Per("start") + Per("settle"));
            Say($"  Total commands per billed request: {summary.Total:F1} (authorize {summary.Authorize:F1}, start {summary.Start:F1}, settle {summary.Settle:F1})");
            return summary;
        }

        public async Task Before(string phase)
        {
            await SetLevel(0);
            try { await database.DropCollectionAsync("system.profile"); } catch (MongoException) { }
            await database.CreateCollectionAsync("system.profile", new CreateCollectionOptions { Capped = true, MaxSize = 64L * 1024 * 1024 });
            await SetLevel(2);
        }

        public async Task After(string phase)
        {
            await SetLevel(0);
            var entries = await database.GetCollection<BsonDocument>("system.profile").Find(FilterDefinition<BsonDocument>.Empty).ToListAsync();
            if (!phases.TryGetValue(phase, out var totals)) phases[phase] = totals = new PhaseTotals();
            foreach (var entry in entries)
            {
                string ns = entry.GetValue("ns", "").AsString;
                if (ns.EndsWith(".system.profile", StringComparison.Ordinal) || ns.EndsWith(".$cmd", StringComparison.Ordinal) && IsHousekeeping(entry)) continue;
                string plan = entry.GetValue("planSummary", "").AsString;
                double millis = entry.GetValue("millis", 0).ToDouble();
                long docs = entry.GetValue("docsExamined", 0).ToInt64(), keys = entry.GetValue("keysExamined", 0).ToInt64();
                totals.Commands++; totals.Millis += millis; totals.DocsExamined += docs;
                if (plan.StartsWith("COLLSCAN", StringComparison.Ordinal)) totals.CollectionScans++;
                string key = $"[{(plan.Length == 0 ? "-" : plan)}] {Describe(entry)}";
                if (!window.TryGetValue(key, out var aggregate)) window[key] = aggregate = new Aggregate();
                aggregate.Count++; aggregate.Millis += millis; aggregate.DocsExamined += docs; aggregate.KeysExamined += keys;
            }
        }

        private Task SetLevel(int level)
            => database.RunCommandAsync<BsonDocument>(new BsonDocument { { "profile", level }, { "slowms", 0 } });

        internal static bool IsHousekeeping(BsonDocument entry)
            => entry.TryGetValue("command", out var c) && c.IsBsonDocument && c.AsBsonDocument.ElementCount > 0
               && c.AsBsonDocument.GetElement(0).Name is "profile" or "hello" or "isMaster" or "ping" or "endSessions";

        private string Describe(BsonDocument entry)
        {
            string op = entry.GetValue("op", "").AsString;
            var command = entry.TryGetValue("command", out var c) && c.IsBsonDocument ? c.AsBsonDocument : new BsonDocument();
            string name = command.ElementCount > 0 ? command.GetElement(0).Name : op;
            string collection = command.ElementCount > 0 && command.GetElement(0).Value.IsString ? command.GetElement(0).Value.AsString
                : entry.GetValue("ns", "").AsString.Replace(databaseName + ".", "");
            BsonValue shaped = command.TryGetValue("filter", out var f) ? f : command.TryGetValue("q", out var q) ? q
                : command.TryGetValue("pipeline", out var pipe) && pipe.IsBsonArray && pipe.AsBsonArray.Count > 0 ? pipe.AsBsonArray[0]
                : command.TryGetValue("deletes", out var d) && d.IsBsonArray && d.AsBsonArray.Count > 0 && d.AsBsonArray[0].IsBsonDocument ? d.AsBsonArray[0]["q"]
                : command.TryGetValue("updates", out var u) && u.IsBsonArray && u.AsBsonArray.Count > 0 && u.AsBsonArray[0].IsBsonDocument ? u.AsBsonArray[0]["q"]
                : BsonNull.Value;
            string shape = Shape(shaped, 0);
            return shape.Length > 240 ? $"{name} {collection} {shape[..240]}..." : $"{name} {collection} {shape}";
        }

        /// <summary>The field names and operators of a filter with every value replaced, so equal shapes group together.</summary>
        private static string Shape(BsonValue value, int depth)
        {
            if (depth > 6) return "...";
            if (value.IsBsonDocument)
                return "{" + string.Join(",", value.AsBsonDocument.Select(e => e.Name + (e.Name == "$expr" || e.Name.StartsWith('$') || e.Value.IsBsonDocument || e.Value.IsBsonArray ? ":" + Shape(e.Value, depth + 1) : ""))) + "}";
            if (value.IsBsonArray) return value.AsBsonArray.Count == 0 ? "[]" : "[" + Shape(value.AsBsonArray[0], depth + 1) + (value.AsBsonArray.Count > 1 ? ",..." : "") + "]";
            return value.IsBsonNull ? "" : "?";
        }
    }

    // ---- report ------------------------------------------------------------------------------------------------------

    private static string Markdown(int records, LatencyRun o, LatencyRun n, double dP50, double dP95, bool latencyPass, object oldScaled, object newScaled,
        double ratio, bool storagePass, ReconcileRun oldR, ReconcileRun newR, StorageSize oldS, StorageSize newS, CommandsPerRequest commands)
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
        sb.AppendLine($"| MongoDB commands per billed request (holon side, server profiler) | n/a | {F(commands.Total)} (authorize {F(commands.Authorize)}, start {F(commands.Start)}, settle {F(commands.Settle)}) | n/a | none set | n/a |");
        sb.AppendLine();
        sb.AppendLine("On-disk size by collection after the run (bytes, storage plus indexes):");
        sb.AppendLine();
        sb.AppendLine("| Side | Collection | Bytes (storage plus indexes) | Documents | Average bytes per document (uncompressed) |");
        sb.AppendLine("|---|---|---|---|---|");
        foreach (var c in oldS.Collections.OrderByDescending(x => x.Value).Take(8)) sb.AppendLine($"| old | {c.Key} | {c.Value} | {oldS.Documents[c.Key].Count} | {oldS.Documents[c.Key].AvgBytes} |");
        foreach (var c in newS.Collections.OrderByDescending(x => x.Value).Take(8)) sb.AppendLine($"| new | {c.Key} | {c.Value} | {newS.Documents[c.Key].Count} | {newS.Documents[c.Key].AvgBytes} |");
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
