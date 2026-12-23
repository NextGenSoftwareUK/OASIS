using System.Diagnostics;
using System.Globalization;
using System.Text;
using MongoDB.Bson;
using MongoDB.Driver;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription.Ledger;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription.Leases;
using New = NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription;
using NewReconciliation = NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.SubscriptionReconciliation;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Benchmarks;

/// <summary>The billed request with block leases on, measured per traffic shape on its own fresh database.</summary>
public static partial class Program
{
    private const double LeasedCommandBudget = 10, LeasedBytesBudget = 10 * 1024;   // per billed request, over the stated mix

    private sealed record Traffic(string Name, int BusyAccounts, int RequestsPerBusyAccount, int QuietAccounts);

    // The mix is 90% of requests from busy accounts and 10% from accounts that make one request and go quiet.
    private static readonly Traffic[] Shapes =
    {
        new("busy", 10, 100, 0), new("quiet", 0, 0, 100), new("mix (90% busy, 10% quiet)", 10, 90, 100)
    };

    private sealed record LeasedRun(string Traffic, int Requests, double CommandsPerRequest, double BytesPerRequest, Percentiles Latency, int Findings);

    private static async Task<List<LeasedRun>> MeasureLeases(MongoClient client, string uri)
    {
        var runs = new List<LeasedRun>();
        foreach (var shape in Shapes)
        {
            // One pass times the requests and weighs the data; an identical second pass counts commands, so profiling
            // distorts neither.
            var timed = await RunLeased(client, uri, shape, profile: false);
            var counted = await RunLeased(client, uri, shape, profile: true);
            runs.Add(timed with { CommandsPerRequest = counted.CommandsPerRequest });
            Console.WriteLine($"Leased {shape.Name}: {counted.CommandsPerRequest:F1} commands, {timed.BytesPerRequest:F0} bytes per request");
        }
        return runs;
    }

    private static async Task<LeasedRun> RunLeased(MongoClient client, string uri, Traffic shape, bool profile)
    {
        string database = "bench_lease_" + Guid.NewGuid().ToString("N");
        var users = Enumerable.Range(0, shape.BusyAccounts + shape.QuietAccounts).Select(_ => Guid.NewGuid().ToString("D")).ToArray();
        // Busy accounts interleave; quiet accounts' single requests are spread through the run.
        var order = Enumerable.Range(0, shape.RequestsPerBusyAccount).SelectMany(_ => users.Take(shape.BusyAccounts)).ToList();
        for (int i = 0; i < shape.QuietAccounts; i++)
            order.Insert((int)((long)i * order.Count / Math.Max(1, shape.QuietAccounts)), users[shape.BusyAccounts + i]);
        try
        {
            var side = await LeasedSide.Create(uri, database, users);
            var db = client.GetDatabase(database);
            long before = (await Storage(client, database)).DataSize;
            if (profile)
            {
                await db.CreateCollectionAsync("system.profile", new CreateCollectionOptions { Capped = true, MaxSize = 256L * 1024 * 1024 });
                await db.RunCommandAsync<BsonDocument>(new BsonDocument { { "profile", 2 }, { "slowms", 0 } });
            }
            var latency = new double[order.Count];
            var sweep = Stopwatch.StartNew();
            for (int i = 0; i < order.Count; i++)
            {
                latency[i] = await side.BilledRequest(order[i]);
                if (sweep.Elapsed.TotalSeconds >= 1) { await side.Node.SweepAsync(default); sweep.Restart(); }
            }
            var (unsettled, failure) = await side.Node.SettleAllAsync(default);
            if (failure != null || unsettled != 0) throw new InvalidOperationException($"{unsettled} leased requests did not settle.", failure);

            double commands = 0;
            if (profile)
            {
                await db.RunCommandAsync<BsonDocument>(new BsonDocument("profile", 0));
                var entries = await db.GetCollection<BsonDocument>("system.profile").Find(FilterDefinition<BsonDocument>.Empty).ToListAsync();
                commands = entries.Count(e => !e.GetValue("ns", "").AsString.EndsWith(".system.profile", StringComparison.Ordinal)
                    && !CommandProfiler.IsHousekeeping(e)) / (double)order.Count;
                await db.DropCollectionAsync("system.profile");
            }
            double bytes = ((await Storage(client, database)).DataSize - before) / (double)order.Count;

            var month = DateTime.UtcNow.ToString("yyyy-MM", CultureInfo.InvariantCulture);
            int findings = 0;
            foreach (var user in users) findings += (await side.Reconciler.ReconcileAsync(user, month, default)).Findings.Count;
            return new LeasedRun(shape.Name, order.Count, commands, bytes, Pct(latency), findings);
        }
        finally { await client.DropDatabaseAsync(database); }
    }

    private sealed class LeasedSide
    {
        private readonly New.ISubscriptionUsageRepository repository;
        private readonly New.SubscriptionService service;
        public BlockLeaseNode Node { get; }
        public NewReconciliation.MongoUsageReconciler Reconciler { get; }

        private LeasedSide(New.ISubscriptionUsageRepository repository, New.SubscriptionService service, BlockLeaseNode node,
            NewReconciliation.MongoUsageReconciler reconciler)
        { this.repository = repository; this.service = service; Node = node; Reconciler = reconciler; }

        public static async Task<LeasedSide> Create(string uri, string database, string[] users)
        {
            var (ledger, provider, perOperation, billing) = await NewSide.CreateLedger(uri, database, users);
            var node = new BlockLeaseNode(new BlockLeaseLedger(ledger, provider), new NewPolicy(), TimeProvider.System);
            var repository = new BlockLeaseUsageRepository(perOperation, node, TimeProvider.System);
            return new LeasedSide(repository, new New.SubscriptionService(null, repository, billing), node,
                new NewReconciliation.MongoUsageReconciler(ledger, TimeProvider.System));
        }

        /// <summary>Authorize, start and settle, as the per-operation side does; returns milliseconds.</summary>
        public async Task<double> BilledRequest(string userId)
        {
            string op = Guid.NewGuid().ToString("D");
            var watch = Stopwatch.StartNew();
            var decision = await service.AuthorizeUsageAsync(userId, 0, AuthorizationRequest(op), default);
            if (!decision.Allowed) throw new InvalidOperationException("Leased path denied the benchmark request: " + decision.Code + " " + decision.Message);
            await repository.StartAsync(new() { OperationId = op, UserId = userId, ConsumingService = "WEB4" }, default);
            await service.SettleUsageAsync(userId, SettlementRequest(userId, op), default);
            return Ms(watch);
        }
    }

    private static bool LeasedPass(IReadOnlyList<LeasedRun> runs, double oldP95)
    {
        var mix = runs[^1];
        return mix.CommandsPerRequest < LeasedCommandBudget && mix.BytesPerRequest < LeasedBytesBudget
            && mix.Latency.P95 - oldP95 < LatencyBudgetMs && runs.All(x => x.Findings == 0);
    }

    private static string LeasedMarkdown(IReadOnlyList<LeasedRun> runs, double oldP95)
    {
        var sb = new StringBuilder();
        sb.AppendLine("### Block leases (the pass gate)");
        sb.AppendLine();
        sb.AppendLine($"Targets over the mix: under {LeasedCommandBudget} commands and {LeasedBytesBudget / 1024:F0} KiB of uncompressed data per billed request, " +
            $"p95 within {LatencyBudgetMs:F0} ms of the raw path ({oldP95:F1} ms), no reconciliation findings. Receipt expiry is not switched on, so these are the figures before it.");
        sb.AppendLine();
        sb.AppendLine("| Traffic | Requests | Commands / request | Bytes / request | p95 ms | Findings |");
        sb.AppendLine("|---|---|---|---|---|---|");
        foreach (var run in runs)
            sb.AppendLine(string.Create(CultureInfo.InvariantCulture,
                $"| {run.Traffic} | {run.Requests} | {run.CommandsPerRequest:F1} | {run.BytesPerRequest:F0} | {run.Latency.P95:F1} | {run.Findings} |"));
        sb.AppendLine();
        sb.AppendLine("Result: " + (LeasedPass(runs, oldP95) ? "**pass**" : "**fail**"));
        return sb.ToString();
    }
}
