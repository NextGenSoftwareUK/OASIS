// ONE-OFF, REMOVE IN THE RELEASE AFTER BILLING MOVES TO HOLONS.
// This file reads the old raw MongoDB billing collections directly. That direct read is allowed ONLY to move the data out
// of them into holons. It never writes to, changes or deletes anything in the old collections.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using MongoDB.Bson;
using MongoDB.Bson.Serialization.Conventions;
using MongoDB.Driver;
using NextGenSoftware.OASIS.API.Core.Services.Subscriptions;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription.Ledger;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription
{
    public sealed partial class MongoSubscriptionUsageRepository
    {
        /// <summary>Brings one old operation across with its audit entries, applying their movements to the month and day
        /// counters, in one transaction. An operation already here is left alone, so a repeat run adds nothing twice.</summary>
        public Task<bool> ImportOldOperationAsync(SubscriptionUsageEvent operation, IReadOnlyList<SubscriptionUsageAuditEntry> audit,
            IReadOnlyList<UsageReceiptRecord> receipts, CancellationToken cancellationToken) =>
            TransactAsync(async (session, ct) =>
            {
                // Creates the ledger's opening marker while it is still empty; authorisation refuses a ledger without one.
                await EnsureOpeningBalanceAsync(session, ct);
                if (await session.GetAsync(LedgerKinds.UsageEvents, operation.OperationId, ct) != null) return false;
                // The unit of work may re-run, and applying a settlement assigns a sequence: work on a copy.
                var copy = JsonSerializer.Deserialize<SubscriptionUsageEvent>(JsonSerializer.Serialize(operation));
                foreach (var movement in audit.OrderBy(x => x.OccurredAtUtc))
                {
                    await ApplyDeltaAsync(session, copy, movement, ct);
                    session.Insert(LedgerKinds.UsageAudit, movement);
                }
                foreach (var receipt in receipts)
                    if (await session.GetAsync(LedgerKinds.UsageReceipts, receipt.Id, ct) == null)
                        session.Insert(LedgerKinds.UsageReceipts, receipt);
                session.Insert(LedgerKinds.UsageEvents, copy);
                return true;
            }, cancellationToken);
    }

    /// <summary>
    /// Runs in WEB4 only while OASIS_IMPORT_OLD_BILLING is true: once a minute for half an hour, so it also picks up what the
    /// old instance wrote while this one was starting. Imports (1) this month's operations and every unfinished older one,
    /// and (2) every outbox entry that is not settled, with the same operation id, for the normal worker to settle.
    /// </summary>
    public sealed class OldBillingImport : BackgroundService
    {
        public const string EnabledSetting = "OASIS_IMPORT_OLD_BILLING";
        private static readonly string[] Services = { "WEB4", "WEB5", "WEB6", "WEB7", "WEB8", "WEB9", "WEB10" };
        private static readonly string[] Finished = { "settled", "released", "expired", "cancelled" };
        private readonly IConfiguration _configuration;
        private readonly MongoSubscriptionUsageRepository _ledger;
        private readonly ILogger<OldBillingImport> _logger;

        public OldBillingImport(IConfiguration configuration, MongoSubscriptionUsageRepository ledger, ILogger<OldBillingImport> logger)
        { _configuration = configuration; _ledger = ledger; _logger = logger; }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            ConventionRegistry.Register("old-billing-import", new ConventionPack { new IgnoreExtraElementsConvention(true) },
                type => type == typeof(SubscriptionUsageEvent) || type == typeof(SubscriptionUsageAuditEntry)
                    || type == typeof(UsageReceiptRecord) || type == typeof(UsageOutboxOperation));
            for (int run = 0; run < 30 && !stoppingToken.IsCancellationRequested; run++)
            {
                try { await RunOnceAsync(stoppingToken); }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
                catch (Exception ex) { _logger.LogError(ex, "OLD_BILLING_IMPORT_FAILED: run {Run}; it runs again in a minute", run + 1); }
                await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken);
            }
        }

        public async Task RunOnceAsync(CancellationToken ct)
        {
            var client = new MongoClient(SubscriptionMongoConfiguration.ConnectionString(_configuration));
            var main = client.GetDatabase(SubscriptionMongoConfiguration.DatabaseName(_configuration));
            var events = main.GetCollection<SubscriptionUsageEvent>("subscription_usage_events");
            var audit = main.GetCollection<SubscriptionUsageAuditEntry>("subscription_usage_audit");
            var receipts = main.GetCollection<UsageReceiptRecord>("subscription_usage_receipts");
            var now = DateTime.UtcNow;
            var month = new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc);
            var filter = Builders<SubscriptionUsageEvent>.Filter.Gte(x => x.AuthorizedAtUtc, month)
                | Builders<SubscriptionUsageEvent>.Filter.Nin(x => x.Status, Finished);
            int found = 0, imported = 0;
            using (var cursor = await events.Find(filter).SortBy(x => x.SettledAtUtc).ToCursorAsync(ct))
                while (await cursor.MoveNextAsync(ct))
                    foreach (var operation in cursor.Current)
                    {
                        found++;
                        var movements = await audit.Find(x => x.OperationId == operation.OperationId).ToListAsync(ct);
                        var claims = await receipts.Find(x => x.OperationId == operation.OperationId).ToListAsync(ct);
                        if (await _ledger.ImportOldOperationAsync(operation, movements, claims, ct)) imported++;
                    }
            _logger.LogInformation("OLD_BILLING_IMPORT ledger: found {Found}, imported {Imported}, skipped {Skipped}", found, imported, found - imported);

            foreach (var service in Services)
            {
                var database = _configuration["SUBSCRIPTION_OUTBOX_DATABASE"] is { Length: > 0 } configured
                    ? configured : $"oasis_{service.ToLowerInvariant()}_subscription_outbox";
                var queue = client.GetDatabase(database).GetCollection<UsageOutboxOperation>("subscription_usage_outbox_v1");
                var waiting = await queue.Find(x => x.Service == service && x.State != "settled").ToListAsync(ct);
                var store = new HolonUsageOutboxStore(UsageOutboxStorage.MainProvider(), service);
                await store.InitializeAsync(ct);
                int added = 0;
                foreach (var entry in waiting)
                    if (await store.TryBeginAsync(entry, ct)) added++;
                _logger.LogInformation("OLD_BILLING_IMPORT outbox {Service}: found {Found}, imported {Imported}, skipped {Skipped}",
                    service, waiting.Count, added, waiting.Count - added);
            }
        }
    }
}
