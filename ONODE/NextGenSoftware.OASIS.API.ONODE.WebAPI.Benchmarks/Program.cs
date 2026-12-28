using System.Diagnostics;
using System.Globalization;
using System.Text;
using MongoDB.Bson;
using MongoDB.Driver;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Services.Subscriptions;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.OurWorld;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription.Ledger;
using MongoSource = NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.MongoDBOASIS;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Benchmarks;

/// <summary>
/// One billed charge (authorize, start, settle) under a delegated grant, on one loopback MongoDB replica set:
/// the current raw-collection billing repository against the same record reads and writes made as holons through
/// <see cref="LedgerStore"/>. The holon side stands in for the billing repository until it is ported; it runs one unit of
/// work per phase and touches the same records, but none of the repository's validation, so it is a floor for the port.
/// The two sides alternate in blocks after a warm-up. Exit code 0 when holons are no slower at median and p95, else 1.
/// </summary>
public static class Program
{
    private const int Users = 50;
    private const string Service = "WEB5";
    private const string Endpoint = "GET /benchmark";

    public static async Task<int> Main(string[] args)
    {
        try { return await Run(args); }
        catch (Exception error) { Console.Error.WriteLine("BENCHMARK ERROR: " + error); return 2; }
    }

    private static async Task<int> Run(string[] args)
    {
        string uri = Environment.GetEnvironmentVariable("BENCH_MONGODB_URI")
            ?? throw new InvalidOperationException("Set BENCH_MONGODB_URI to a local MongoDB replica set.");
        if (new MongoUrl(uri).Servers.Any(s => s.Host != "127.0.0.1" && s.Host != "localhost"))
            throw new InvalidOperationException("The benchmark runs only against a loopback MongoDB replica set, never a shared cluster.");
        int blocks = IntArg(args, "--blocks", 4), perBlock = IntArg(args, "--block-size", 250), warmup = IntArg(args, "--warmup", 100);
        string output = StringArg(args, "--out", "benchmark-results");
        Directory.CreateDirectory(output);
        int history = IntArg(args, "--history", 0);
        if (history > 0) LoadHistory(history);
        int minThreads = IntArg(args, "--min-threads", 0);
        if (minThreads > 0) ThreadPool.SetMinThreads(minThreads, minThreads);

        // --split measures one charge at a time through a metering pass-through: time waiting on the database, and ours.
        DatabaseMeter meter = null;
        if (args.Contains("--split"))
        {
            meter = DatabaseMeter.Start(27030, new MongoUrl(uri).Server.Port);
            uri = "mongodb://127.0.0.1:27030/?directConnection=true";
        }
        var client = new MongoClient(uri);
        string suffix = Guid.NewGuid().ToString("N")[..12];
        string rawDatabase = "bench_raw_" + suffix, holonDatabase = "bench_holon_" + suffix, leanDatabase = "bench_lean_" + suffix;
        var users = Enumerable.Range(0, Users).Select(_ => Guid.NewGuid().ToString("D")).ToArray();
        try
        {
            var raw = await RawSide.Create(client, rawDatabase, users);
            var holon = await HolonSide.Create(uri, holonDatabase, users);
            var lean = await HolonSide.Create(uri, leanDatabase, users, lean: true);
            // --only raw|holon|lean traces one side on its own, so its CPU and allocations are not mixed with the others'.
            string only = StringArg(args, "--only", "");
            var sides = new ISide[] { raw, holon, lean };
            if (only.Length > 0)
            {
                var one = only == "raw" ? (ISide)raw : only == "holon" ? holon : lean;
                foreach (var atOnce in IntArg(args, "--at-once", 0) is > 0 and var chosen ? new[] { chosen } : new[] { 1, Users })
                    for (int done = 0; done < blocks * perBlock; done += atOnce)
                        await Task.WhenAll(Enumerable.Range(done, atOnce).Select(i => one.Charge(users[i % Users])));
                return 0;
            }
            foreach (var side in sides)
                for (int i = 0; i < warmup; i++) await side.Charge(users[i % Users]);
            if (meter != null)
            {
                await Split(meter, sides, users, blocks * perBlock, output);
                return 0;
            }

            var report = new StringBuilder("| Path | At once | Charges | Median ms | p95 ms | Failed |\n|---|---|---|---|---|---|\n");
            bool passed = true;
            foreach (int atOnce in new[] { 1, Users })
            {
                var samples = sides.ToDictionary(s => s, _ => new List<double>());
                var failed = sides.ToDictionary(s => s, _ => 0);
                for (int block = 0; block < blocks; block++)
                    foreach (var side in block % 2 == 0 ? sides : sides.Reverse().ToArray())
                        for (int done = 0; done < perBlock; done += atOnce)
                        {
                            var wave = Enumerable.Range(done, Math.Min(atOnce, perBlock - done)).Select(async i =>
                            {
                                var watch = Stopwatch.StartNew();
                                try { await side.Charge(users[i % Users]); return (Ms: watch.Elapsed.TotalMilliseconds, Error: (Exception)null); }
                                catch (SubscriptionUsageConflictException conflict) { return (Ms: 0d, Error: (Exception)conflict); }
                            });
                            foreach (var result in await Task.WhenAll(wave))
                                if (result.Error == null) samples[side].Add(result.Ms); else failed[side]++;
                        }
                foreach (var side in sides)
                    report.AppendLine(string.Format(CultureInfo.InvariantCulture, "| {0} | {1} | {2} | {3:F1} | {4:F1} | {5} |",
                        side.Name, atOnce, samples[side].Count, Percentile(samples[side], 0.50), Percentile(samples[side], 0.95), failed[side]));
                passed &= failed[lean] == 0 && Percentile(samples[lean], 0.50) <= Percentile(samples[raw], 0.50)
                    && Percentile(samples[lean], 0.95) <= Percentile(samples[raw], 0.95);
            }
            report.AppendLine().AppendLine("The holon side reads and writes the same records but skips the repository's validation: this can only rule the port out or show it could be fast enough. The finished money core is timed again before it merges.");
            foreach (int atOnce in new[] { 1, Users })
            {
                report.AppendLine().Append(await Profile(client, rawDatabase, raw, users, atOnce));
                report.Append(await Profile(client, holonDatabase, holon, users, atOnce));
                report.Append(await Profile(client, leanDatabase, lean, users, atOnce));
            }
            report.AppendLine().Append(await LegacyCheckCost(client, "bench_scan_" + suffix));
            report.AppendLine($"Ledger retries: {holon.Retries} (lean {lean.Retries}); minimum worker threads: {minThreads}.");
            Console.WriteLine(report.ToString());
            await System.IO.File.WriteAllTextAsync(Path.Combine(output, "results.md"), report.ToString());
            return passed ? 0 : 1;
        }
        finally
        {
            await client.DropDatabaseAsync(rawDatabase);
            await client.DropDatabaseAsync(holonDatabase);
            await client.DropDatabaseAsync(leanDatabase);
        }
    }

    /// <summary>Server commands, server time and documents examined per charge, by collection and command (MongoDB profiler).</summary>
    private static async Task Split(DatabaseMeter meter, ISide[] sides, string[] users, int charges, string output)
    {
        var text = new StringBuilder("| Path, one at a time | Charges | Median ms | Waiting on database ms | Our work ms | Database calls |\n|---|---|---|---|---|---|\n");
        var lists = new StringBuilder();
        static double Median(IEnumerable<double> values) { var all = values.OrderBy(v => v).ToArray(); return all[all.Length / 2]; }
        foreach (var side in sides)
        {
            var rows = new List<(double Total, double Database, string[] Commands)>();
            for (int i = 0; i < charges; i++)
            {
                meter.Reset();
                var watch = Stopwatch.StartNew();
                await side.Charge(users[i % users.Length]);
                double total = watch.Elapsed.TotalMilliseconds;
                var (database, commands) = meter.Read();
                rows.Add((total, database, commands));
            }
            text.AppendLine(string.Format(CultureInfo.InvariantCulture, "| {0} | {1} | {2:F1} | {3:F1} | {4:F1} | {5:F0} |", side.Name, charges,
                Median(rows.Select(r => r.Total)), Median(rows.Select(r => r.Database)), Median(rows.Select(r => r.Total - r.Database)),
                Median(rows.Select(r => (double)r.Commands.Length))));
            lists.AppendLine().AppendLine("## Commands of one charge, in order: " + side.Name);
            foreach (var command in rows[^1].Commands) lists.AppendLine(command);
        }
        string report = text.ToString() + lists;
        Console.WriteLine(report);
        System.IO.File.WriteAllText(Path.Combine(output, "split.md"), report);
    }

    private static async Task<string> Profile(MongoClient client, string database, ISide side, string[] users, int atOnce)
    {
        var db = client.GetDatabase(database);
        await db.RunCommandAsync<BsonDocument>(new BsonDocument("profile", 0));
        await db.DropCollectionAsync("system.profile");
        await db.CreateCollectionAsync("system.profile", new CreateCollectionOptions { Capped = true, MaxSize = 200_000_000 });
        await db.RunCommandAsync<BsonDocument>(new BsonDocument("profile", 2));
        var cpu = Process.GetCurrentProcess().TotalProcessorTime;
        long allocated = GC.GetTotalAllocatedBytes(), paused = GC.GetTotalPauseDuration().Ticks;
        long contentions = Monitor.LockContentionCount, queued = 0;
        using var sampling = new CancellationTokenSource();
        var sampler = Task.Run(async () =>
        {
            while (!sampling.IsCancellationRequested) { queued = Math.Max(queued, ThreadPool.PendingWorkItemCount); await Task.Delay(10); }
        });
        var watch = Stopwatch.StartNew();
        await Task.WhenAll(Enumerable.Range(0, atOnce).Select(i => side.Charge(users[i % users.Length])));
        double wall = watch.Elapsed.TotalMilliseconds;
        double client_cpu = (Process.GetCurrentProcess().TotalProcessorTime - cpu).TotalMilliseconds / atOnce;
        double busy = (Process.GetCurrentProcess().TotalProcessorTime - cpu).TotalMilliseconds / wall;
        contentions = Monitor.LockContentionCount - contentions;
        sampling.Cancel();
        await sampler;
        await db.RunCommandAsync<BsonDocument>(new BsonDocument("profile", 0));
        var rows = await db.GetCollection<BsonDocument>("system.profile").Find(FilterDefinition<BsonDocument>.Empty).ToListAsync();
        var text = new StringBuilder($"{side.Name}, {atOnce} at once: {wall:F0} ms wall, {client_cpu:F0} ms client CPU per charge, {rows.Count / (double)atOnce:F1} commands and {rows.Sum(r => r.GetValue("millis", 0).ToDouble()) / atOnce:F1} server ms per charge\n");
        var groups = rows.GroupBy(r => r.GetValue("ns", "").AsString.Split('.', 2).Last() + " " + r.GetValue("op", "").AsString + " " +
            (r.TryGetValue("command", out var c) && c.IsBsonDocument && c.AsBsonDocument.ElementCount > 0 ? c.AsBsonDocument.GetElement(0).Name : "") + " " + r.GetValue("planSummary", "").AsString);
        foreach (var g in groups.OrderByDescending(g => g.Count()).Take(30))
            text.AppendLine($"  {g.Count() / (double)atOnce,6:F1}x {g.Sum(r => r.GetValue("millis", 0).ToDouble()) / atOnce,8:F1} ms {g.Sum(r => r.GetValue("docsExamined", 0).ToInt64()) / atOnce,8} docs  {g.Key}");
        text.AppendLine($"  allocated {(GC.GetTotalAllocatedBytes() - allocated) / 1048576.0 / atOnce:F1} MB per charge; GC pauses {TimeSpan.FromTicks(GC.GetTotalPauseDuration().Ticks - paused).TotalMilliseconds:F0} ms; server GC {System.Runtime.GCSettings.IsServerGC}");
        text.AppendLine($"  cores busy {busy:F1} of {Environment.ProcessorCount}; lock contentions {contentions}; most thread pool items waiting {queued}; " +
            $"server write conflicts {rows.Sum(x => x.GetValue("writeConflicts", 0).ToInt64())}; server lock waits {rows.Count(x => x.ToJson().Contains("timeAcquiringMicros"))}");
        // A record that many charges update is a queue: every transaction touching it conflicts with the others.
        foreach (var g in rows.Where(x => x.GetValue("op", "").AsString == "update").GroupBy(x => x.GetValue("ns", "").AsString.Split('.', 2).Last()))
            text.AppendLine($"  updates of {g.Key}: {g.Count()} on {g.Select(Target).Distinct().Count()} different records");
        if (atOnce == 1)
        {
            text.AppendLine("  In order (ms from the first call; client = time since the previous call ended; server ms; * = in a transaction):");
            var ordered = rows.OrderBy(x => x["ts"].ToUniversalTime()).ToList();
            var previous = ordered.Count > 0 ? ordered[0]["ts"].ToUniversalTime() : DateTime.UtcNow;
            var first = previous;
            foreach (var row in ordered)
            {
                var at = row["ts"].ToUniversalTime();
                var server = row.GetValue("millis", 0).ToDouble();
                var command = row.TryGetValue("command", out var c) && c.IsBsonDocument ? c.AsBsonDocument : new BsonDocument();
                text.AppendLine(string.Format(CultureInfo.InvariantCulture, "  {0,6:F0} client {1,4:F0} server {2,3:F0} {3} {4} {5} {6} {7} {8}",
                    (at - first).TotalMilliseconds, Math.Max(0, (at - previous).TotalMilliseconds - server), server,
                    command.Contains("autocommit") ? "*" : " ", row.GetValue("op", "").AsString, row.GetValue("ns", "").AsString.Split('.', 2).Last(),
                    command.ElementCount > 0 ? command.GetElement(0).Name : "", row.GetValue("planSummary", "").AsString, Asked(command)));
                previous = at;
            }
        }
        return text.ToString();
    }

    /// <summary>What a command asked for (its filter or pipeline), so each read can be told apart.</summary>
    private static string Asked(BsonDocument command)
    {
        foreach (var name in new[] { "filter", "pipeline", "q", "query" })
            if (command.TryGetValue(name, out var value))
            {
                var asked = value.ToString();
                return asked.Length > 260 ? asked[..260] + "..." : asked;
            }
        return "";
    }

    private static string Target(BsonDocument row) =>
        row.TryGetValue("command", out var c) && c.IsBsonDocument && c.AsBsonDocument.TryGetValue("q", out var q) ? q.ToString() : "";

    /// <summary>The billing check for legacy operations, on a grown events collection, without and with its index.</summary>
    private static async Task<string> LegacyCheckCost(MongoClient client, string database)
    {
        var events = client.GetDatabase(database).GetCollection<BsonDocument>("subscription_usage_events");
        var filter = new BsonDocument("RequestFingerprint", BsonNull.Value);
        var text = new StringBuilder("| Events | Check without index ms | Check with index ms | Index build s | Index MB | Data MB |\n|---|---|---|---|---|---|\n");
        var payload = new string('x', 900);
        int held = 0;
        try
        {
            async Task<double> Median()
            {
                var times = new List<double>();
                for (int i = 0; i < 9; i++)
                {
                    var watch = Stopwatch.StartNew();
                    await events.Find(filter).Limit(1).AnyAsync();
                    times.Add(watch.Elapsed.TotalMilliseconds);
                }
                return Percentile(times, 0.5);
            }
            foreach (var size in new[] { 1_000, 100_000, 1_000_000 })
            {
                for (; held < size; held += 1000)
                    await events.InsertManyAsync(Enumerable.Range(0, 1000).Select(_ => new BsonDocument
                    { { "RequestFingerprint", Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N") }, { "Payload", payload } }));
                double without = await Median();
                var build = Stopwatch.StartNew();
                await events.Indexes.CreateOneAsync(new CreateIndexModel<BsonDocument>(new BsonDocument("RequestFingerprint", 1), new CreateIndexOptions { Name = "ix_request_fingerprint" }));
                double seconds = build.Elapsed.TotalSeconds;
                var stats = await client.GetDatabase(database).RunCommandAsync<BsonDocument>(new BsonDocument("collStats", events.CollectionNamespace.CollectionName));
                text.AppendLine(string.Format(CultureInfo.InvariantCulture, "| {0} | {1:F1} | {2:F2} | {3:F1} | {4:F0} | {5:F0} |", size, without, await Median(),
                    seconds, stats["indexSizes"]["ix_request_fingerprint"].ToDouble() / 1048576, stats["size"].ToDouble() / 1048576));
                await events.Indexes.DropOneAsync("ix_request_fingerprint");
            }
        }
        finally { await client.DropDatabaseAsync(database); }
        return text.ToString();
    }

    private static double Percentile(List<double> values, double q)
    {
        if (values.Count == 0) return double.NaN;
        var sorted = values.OrderBy(v => v).ToArray();
        return sorted[Math.Max(0, (int)Math.Ceiling(q * sorted.Length) - 1)];
    }

    /// <summary>Fills HyperDrive's in-memory records as a node that has run for seven days would have them.</summary>
    private static void LoadHistory(int records)
    {
        var start = DateTime.UtcNow.AddDays(-6.9);
        var step = TimeSpan.FromTicks(TimeSpan.FromDays(6.9).Ticks / records);
        for (int i = 0; i < records; i++)
        {
            var at = start + step * i;
            NextGenSoftware.OASIS.API.Core.Managers.OASISHyperDrive.AIOptimizationEngine.Instance.RecordPerformanceData(ProviderType.MongoDBOASIS,
                new NextGenSoftware.OASIS.API.Core.Managers.OASISHyperDrive.PerformanceDataPoint { Success = true, Duration = TimeSpan.FromMilliseconds(5), Timestamp = at });
            NextGenSoftware.OASIS.API.Core.Managers.AdvancedAnalyticsEngine.Instance.RecordAnalyticsData(ProviderType.MongoDBOASIS,
                new NextGenSoftware.OASIS.API.Core.Managers.AnalyticsDataPoint { Success = true, Timestamp = at });
        }
    }

    private static int IntArg(string[] args, string name, int fallback) =>
        int.Parse(StringArg(args, name, fallback.ToString(CultureInfo.InvariantCulture)), CultureInfo.InvariantCulture);

    private static string StringArg(string[] args, string name, string fallback)
    {
        int at = Array.IndexOf(args, name);
        return at >= 0 && at + 1 < args.Length ? args[at + 1] : fallback;
    }

    private interface ISide
    {
        string Name { get; }
        Task Charge(string userId);
    }

    private sealed class Policy : ISubscriptionUsagePolicyProvider
    {
        public SubscriptionUsagePolicy GetPolicy(string plan, int karma) =>
            new() { MonthlyRequestLimit = -1, DailyCallLimit = 0, DailyTokenLimit = 0, MonthlyBudgetUsd = 1_000_000m };
    }

    private sealed class RawSide : ISide
    {
        private readonly MongoSubscriptionUsageRepository repo;
        private readonly SubscriptionService service;
        private readonly Dictionary<string, string> grants = new();
        private RawSide(MongoSubscriptionUsageRepository repo) { this.repo = repo; service = new SubscriptionService(null, repo, repo); }
        public string Name => "raw collections (current)";

        public static async Task<RawSide> Create(MongoClient client, string database, string[] users)
        {
            var db = client.GetDatabase(database);
            await db.GetCollection<BsonDocument>("subscription_usage_migrations").InsertOneAsync(new BsonDocument
            { { "_id", "v1-opening-balance" }, { "InitializationMode", "benchmark" }, { "Actor", "benchmark" }, { "CompletedAtUtc", DateTime.UtcNow } });
            foreach (string user in users)
                await db.GetCollection<SubscriptionRecord>("subscription_records").InsertOneAsync(new() { UserId = user, PlanId = "enterprise", Status = "free" });
            var side = new RawSide(new MongoSubscriptionUsageRepository(client, database, TimeProvider.System, new Policy(), initializeEmptyLedger: true));
            foreach (string user in users)
                side.grants[user] = (await side.repo.CreateGrantAsync(user, new CreateDelegatedUsageGrantRequest
                {
                    ConsumingService = Service, Scope = "benchmark", Endpoints = new() { Endpoint },
                    MonthlyBudgetUsd = 100_000m, MaxOperationCostUsd = 10m, ExpiresAtUtc = DateTime.UtcNow.AddDays(30)
                }, default)).GrantId;
            return side;
        }

        public async Task Charge(string userId)
        {
            string op = Guid.NewGuid().ToString("D");
            var decision = await service.AuthorizeUsageAsync(userId, 0, new UsageAuthorizationRequest
            {
                OperationId = op, ConsumingService = Service, Endpoint = Endpoint, MeterCategory = "api.request", RequestedUnits = 1,
                EstimatedCostUsd = 0.001m, RequestFingerprint = new string('a', 64), GrantId = grants[userId]
            }, default);
            if (!decision.Allowed) throw new InvalidOperationException("Denied: " + decision.Code + " " + decision.Message);
            await repo.StartAsync(new() { OperationId = op, UserId = userId, ConsumingService = Service }, default);
            await service.SettleUsageAsync(userId, new UsageSettlementRequest
            {
                OperationId = op, UserId = userId, ConsumingService = Service, Outcome = "succeeded", Provider = "benchmark", Model = "benchmark",
                ProviderRequestId = op, PromptTokens = 1, ActualCostUsd = 0.001m, EstimatedCostUsd = 0.001m, Units = 1,
                CostSource = "benchmark-measurement", PricingCatalogueVersion = "benchmark-v1",
                ProviderReceipts = new() { new() { Provider = "benchmark", Model = "benchmark", ProviderRequestId = op, PromptTokens = 1, Units = 1,
                    ActualCostUsd = 0.001m, CostSource = "benchmark-measurement", PricingCatalogueVersion = "benchmark-v1" } }
            }, default);
        }
    }

    private sealed class Row
    {
        public string Id { get; set; }
        public string UserId { get; set; }
        public string Status { get; set; }
        public long Count { get; set; }
        public decimal Reserved { get; set; }
        public decimal Settled { get; set; }
        public string Payload { get; set; }
    }

    private sealed class HolonSide : ISide
    {
        private static LedgerKind<Row> Kind(string name) => new(name, row => row.Id, (fields, row) => fields.Text("UserId", row.UserId).Text("Status", row.Status));
        private static readonly LedgerKind<Row> Events = Kind("subscription_usage_events"), Audit = Kind("subscription_usage_audit"),
            Buckets = Kind("subscription_usage_buckets"), Subscriptions = Kind("subscription_records"),
            Grants = Kind("subscription_usage_grants"), GrantBuckets = Kind("subscription_usage_grant_buckets");
        private static readonly string Payload = new('x', 600);
        private readonly LedgerStore ledger;
        // Lean: the day's counters live on the month's counter holon and the audit trail on the operation's own holon.
        private readonly bool lean;
        private HolonSide(LedgerStore ledger, string uri, string database, bool lean) { this.ledger = ledger; this.lean = lean; profiled = new MongoClient(uri).GetDatabase(database); }
        private readonly IMongoDatabase profiled;
        private int retries;
        public int Retries => retries;
        public string Name => lean ? "holons (lean records)" : "holons (same records)";

        public static async Task<HolonSide> Create(string uri, string database, string[] users, bool lean = false)
        {
            var provider = new MongoSource(uri, database);
            var activated = await provider.ActivateProviderAsync();
            if (activated.IsError) throw new InvalidOperationException(activated.Message);
            var dna = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS {
                HyperDriveMode = HyperDriveModes.V2, StorageProviders = new StorageProviderSettings { LogSwitchingProviders = false } } };
            var registry = new ProviderManager(null, dna) { IsAutoFailOverEnabled = false, IsAutoReplicationEnabled = false, IsAutoLoadBalanceEnabled = false };
            var ledger = new LedgerStore(new OurWorldHolonStore(new HolonManager(provider, dna, registry), provider, Guid.NewGuid(),
                Convert.ToBase64String(Guid.NewGuid().ToByteArray()) + Convert.ToBase64String(Guid.NewGuid().ToByteArray())));
            await ledger.RunAsync(async (s, ct) =>
            {
                s.Insert(Subscriptions, new Row { Id = "preload-check", UserId = "preload-check", Status = "free" });
                return await Task.FromResult(true);
            }, default);
            await ledger.RunAsync(async (s, ct) =>
            {
                await s.PreloadAsync(ct, (Subscriptions, "preload-check"), (Grants, "preload-check"), (Subscriptions, "never-written"));
                if ((await s.GetAsync(Subscriptions, "preload-check", ct))?.Status != "free" ||
                    await s.GetAsync(Grants, "preload-check", ct) != null || await s.GetAsync(Subscriptions, "never-written", ct) != null)
                    throw new InvalidOperationException("Preloading changed what a read returns.");
                return true;
            }, default);
            foreach (string user in users)
                await ledger.RunAsync((s, ct) =>
                {
                    s.Insert(Subscriptions, new Row { Id = user, UserId = user, Status = "free" });
                    s.Insert(Grants, new Row { Id = "grant:" + user, UserId = user, Status = "active" });
                    return Task.FromResult(true);
                }, default);
            return new HolonSide(ledger, uri, database, lean);
        }

        public async Task Charge(string userId)
        {
            string op = Guid.NewGuid().ToString("D");
            string month = DateTime.UtcNow.ToString("yyyy-MM", CultureInfo.InvariantCulture);
            string day = DateTime.UtcNow.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

            await Unit(async (s, ct) =>
            {
                var records = new List<(ILedgerKind, string)> { (Events, op), (Subscriptions, userId), (Grants, "grant:" + userId),
                    (Buckets, userId + ":m:" + month), (GrantBuckets, userId + ":" + month) };
                if (!lean) records.Add((Buckets, userId + ":d:" + day));
                await s.PreloadAsync(ct, records.ToArray());
                if (await s.GetAsync(Events, op, ct) != null) throw new InvalidOperationException("Duplicate operation.");
                var subscription = await s.GetAsync(Subscriptions, userId, ct);
                s.Replace(Subscriptions, subscription);
                await s.GetAsync(Grants, "grant:" + userId, ct);
                await Add(s, Buckets, userId + ":m:" + month, userId, 1, 0.001m, 0, ct);
                if (!lean) await Add(s, Buckets, userId + ":d:" + day, userId, 1, 0.001m, 0, ct);
                await Add(s, GrantBuckets, userId + ":" + month, userId, 1, 0.001m, 0, ct);
                s.Insert(Events, new Row { Id = op, UserId = userId, Status = "authorized", Reserved = 0.001m, Payload = Payload });
                if (!lean) s.Insert(Audit, new Row { Id = op + ":authorized", UserId = userId, Status = "authorized", Payload = Payload });
                return true;
            });

            await Unit(async (s, ct) =>
            {
                var operation = await s.GetAsync(Events, op, ct);
                operation.Status = "started";
                if (lean) operation.Payload += Payload;
                s.Replace(Events, operation);
                if (!lean) s.Insert(Audit, new Row { Id = op + ":started", UserId = userId, Status = "started", Payload = Payload });
                return true;
            });

            await Unit(async (s, ct) =>
            {
                var records = new List<(ILedgerKind, string)> { (Events, op), (Buckets, userId + ":m:" + month), (GrantBuckets, userId + ":" + month) };
                if (!lean) records.Add((Buckets, userId + ":d:" + day));
                await s.PreloadAsync(ct, records.ToArray());
                var operation = await s.GetAsync(Events, op, ct);
                await Add(s, Buckets, userId + ":m:" + month, userId, 0, -0.001m, 0.001m, ct);
                if (!lean) await Add(s, Buckets, userId + ":d:" + day, userId, 0, -0.001m, 0.001m, ct);
                await Add(s, GrantBuckets, userId + ":" + month, userId, 0, -0.001m, 0.001m, ct);
                operation.Status = "succeeded";
                operation.Settled = 0.001m;
                if (lean) operation.Payload += Payload;
                s.Replace(Events, operation);
                if (!lean) s.Insert(Audit, new Row { Id = op + ":succeeded", UserId = userId, Status = "succeeded", Payload = Payload });
                return true;
            });
        }

        private Task<bool> Unit(Func<LedgerSession, CancellationToken, Task<bool>> work) =>
            ledger.RunAsync(work, default, () => Interlocked.Increment(ref retries));

        private static async Task Add(LedgerSession session, LedgerKind<Row> kind, string key, string userId, long count, decimal reserved, decimal settled, CancellationToken token)
        {
            var bucket = await session.GetOrCreateAsync(kind, key, () => new Row { Id = key, UserId = userId, Status = "open" }, token);
            bucket.Count += count;
            bucket.Reserved += reserved;
            bucket.Settled += settled;
            session.Replace(kind, bucket);
        }
    }
}
