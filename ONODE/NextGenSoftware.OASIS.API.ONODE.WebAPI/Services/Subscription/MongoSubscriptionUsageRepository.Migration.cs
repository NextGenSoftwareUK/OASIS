using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription.Ledger;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription
{
    public sealed partial class MongoSubscriptionUsageRepository
    {
        // The v1 ledger (aggregates, un-fingerprinted operations, the legacy archive) lived in raw collections that no longer
        // exist: it is empty by definition, so its reviewed source is the canonical empty inventory.
        private const string EmptyLegacyJson = "[]";
        private static readonly string EmptyLegacyDigest = Hash(EmptyLegacyJson + "\n" + EmptyLegacyJson);

        private async Task EnsureOpeningBalanceAsync(LedgerSession session, CancellationToken ct)
        {
            // The marker is written once and never changed or deleted, so a committed read of it is final for this
            // repository (one ledger scope): later units of work do not ask again.
            if (Volatile.Read(ref _openingBalanceCommitted)) return;
            bool migrated = await session.GetAsync(LedgerKinds.UsageMigrations, UsageMigrationRecord.MarkerId, ct) != null;
            if (migrated) { Volatile.Write(ref _openingBalanceCommitted, true); return; }
            if (!migrated && _initializeEmptyLedger)
            {
                foreach (var kind in LedgerKinds.ProtectedFromEmptyInitialization)
                    if (await session.AnyAsync(kind, null, ct))
                        throw new SubscriptionUsageConflictException(
                            $"EMPTY_LEDGER_INITIALIZATION_REFUSED: {kind.Name} already contains data. " +
                            "Remove the empty-installation setting and use reviewed opening state.");

                session.Insert(LedgerKinds.UsageMigrations, new UsageMigrationRecord {
                    Id = UsageMigrationRecord.MarkerId, InitializationMode = SubscriptionMongoConfiguration.EmptyInstallation,
                    Actor = "deployment-configuration", CompletedAtUtc = _time.GetUtcNow().UtcDateTime
                });
                migrated = true;
            }
            if (!migrated)
                throw new SubscriptionUsageConflictException("LEGACY_OPENING_BALANCE_REQUIRED: freeze legacy writers and finish the reviewed, signed opening-balance batches before reserving new usage.");
        }

        public Task<UsageMigrationInventory> GetMigrationInventoryAsync(CancellationToken cancellationToken) =>
            TransactAsync(async (session, ct) => new UsageMigrationInventory {
                LegacyAggregatesJson = EmptyLegacyJson, LegacyOperationsJson = EmptyLegacyJson, SourceDigest = EmptyLegacyDigest,
                AlreadyImported = await session.GetAsync(LedgerKinds.UsageMigrations, UsageMigrationRecord.MarkerId, ct) != null
            }, cancellationToken);

        public Task<string> ImportOpeningBalanceAsync(string actor, UsageOpeningBalanceManifest manifest, CancellationToken cancellationToken)
        {
            if (manifest == null || actor != manifest.ApprovedBy || !Guid.TryParseExact(manifest.MigrationId, "D", out _) ||
                manifest.Balances == null || manifest.Subscriptions == null || manifest.Orders == null ||
                manifest.Balances.Count + manifest.Subscriptions.Count + manifest.Orders.Count > 1000 || string.IsNullOrWhiteSpace(manifest.EvidenceSha256) ||
                string.IsNullOrWhiteSpace(manifest.Signature) || manifest.BatchCount < 1 || manifest.BatchCount > 100000 ||
                manifest.BatchIndex < 0 || manifest.BatchIndex >= manifest.BatchCount)
                throw new ArgumentException("An approved migration id, valid zero-based batch index/count and up to 1000 daily opening balances per batch are required.");
            if (manifest.Balances.Any(x => x == null) || manifest.Balances.GroupBy(x => new { x.UserId, x.Day }).Any(x => x.Count() > 1))
                throw new ArgumentException("Opening balances must contain exactly one row per avatar/day.");
            foreach (var balance in manifest.Balances)
                if (!Guid.TryParseExact(balance.UserId, "D", out _) || !DateTime.TryParseExact(balance.Day, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _) ||
                    balance.Requests < 0 || balance.ReservedTokens < 0 || balance.SettledTokens < 0 || balance.ReservedCostUsd < 0 || balance.SettledCostUsd < 0)
                    throw new ArgumentException("Opening balances require canonical avatar/date values and nonnegative quantities.");
            string manifestJson = UsageMigrationSignature.CanonicalJson(manifest);
            return TransactAsync(async (session, ct) =>
            {
                string batchId = UsageMigrationRecord.BatchId(manifest.MigrationId, manifest.BatchIndex);
                var existing = await session.GetAsync(LedgerKinds.UsageMigrations, batchId, ct);
                if (existing != null)
                {
                    if (existing.ManifestJson != manifestJson)
                        throw new SubscriptionUsageConflictException("This migration batch was already imported with a different manifest.");
                    return manifest.MigrationId;
                }
                if (await session.GetAsync(LedgerKinds.UsageMigrations, UsageMigrationRecord.MarkerId, ct) != null)
                    throw new SubscriptionUsageConflictException("The opening-balance migration is already complete.");
                if (EmptyLegacyDigest != manifest.SourceDigest) throw new SubscriptionUsageConflictException("Legacy source changed after review; export and approve a fresh inventory.");
                var plan = await session.GetAsync(LedgerKinds.UsageMigrations, UsageMigrationRecord.PlanId, ct);
                if (plan != null && (plan.MigrationId != manifest.MigrationId || plan.SourceDigest != manifest.SourceDigest ||
                    plan.EvidenceSha256 != manifest.EvidenceSha256 || plan.Actor != actor || plan.BatchCount != manifest.BatchCount))
                    throw new SubscriptionUsageConflictException("A different reviewed migration plan is already in progress.");
                var now = _time.GetUtcNow().UtcDateTime;
                if (plan == null)
                    plan = session.Insert(LedgerKinds.UsageMigrations, new UsageMigrationRecord { Id = UsageMigrationRecord.PlanId, MigrationId = manifest.MigrationId,
                        SourceDigest = manifest.SourceDigest, EvidenceSha256 = manifest.EvidenceSha256, Actor = actor,
                        BatchCount = manifest.BatchCount, AppliedBatches = 0, StartedAtUtc = now });

                // Queries read committed data only; the periods and days this unit has already written are tracked here.
                var monthsWritten = new HashSet<string>(StringComparer.Ordinal);
                foreach (var balance in manifest.Balances)
                {
                    string month = balance.Day.Substring(0, 7);
                    string monthKey = balance.UserId + "|" + month;
                    var periodHistory = await session.FindAsync(LedgerKinds.UsageAudit, row =>
                        CosmicQueryMetadata.Value<string>(row, LedgerKeys.UserId) == balance.UserId
                        && CosmicQueryMetadata.Value<string>(row, LedgerKeys.Month) == month, track: false, token: ct);
                    if (periodHistory.Any(x => x.Kind != "opening-balance" || x.OperationId != manifest.MigrationId) ||
                        (periodHistory.Count == 0 && !monthsWritten.Contains(monthKey) &&
                            await session.GetAsync(LedgerKinds.UsageBuckets, balance.UserId + ":month:" + month, ct) != null))
                        throw new SubscriptionUsageConflictException("Opening balances cannot be imported into a period with v2 ledger activity.");
                    if (periodHistory.Any(x => x.Day == balance.Day))
                        throw new SubscriptionUsageConflictException("This avatar/day was already imported by another batch.");
                    monthsWritten.Add(monthKey);
                    var date = DateTime.SpecifyKind(DateTime.ParseExact(balance.Day, "yyyy-MM-dd", CultureInfo.InvariantCulture), DateTimeKind.Utc);
                    var operation = new SubscriptionUsageEvent { UserId = balance.UserId, AuthorizedAtUtc = date };
                    var entry = new SubscriptionUsageAuditEntry {
                        Id = "opening:" + manifest.MigrationId + ":" + balance.UserId + ":" + balance.Day,
                        UserId = balance.UserId, OperationId = manifest.MigrationId, ConsumingService = "WEB4", Kind = "opening-balance",
                        Actor = actor, Reason = "Reviewed v1 MongoDB and Holon opening balance", ExternalReference = manifest.EvidenceSha256,
                        Month = month, Day = balance.Day, OccurredAtUtc = now, RequestsDelta = balance.Requests,
                        ReservedUnitsDelta = balance.ReservedTokens, SettledUnitsDelta = balance.SettledTokens,
                        ReservedCostDeltaUsd = balance.ReservedCostUsd, SettledCostDeltaUsd = balance.SettledCostUsd,
                        PayloadJson = JsonSerializer.Serialize(balance)
                    };
                    await ApplyDeltaAsync(session, operation, entry, ct);
                    session.Insert(LedgerKinds.UsageAudit, entry);
                }
                foreach (var subscription in manifest.Subscriptions)
                {
                    ValidateSubscription(subscription);
                    if (await session.GetAsync(LedgerKinds.Subscriptions, subscription.UserId, ct) != null)
                        throw new SubscriptionUsageConflictException("A subscription opening snapshot already exists for this avatar; use canonical Stripe events for later changes.");
                    session.Insert(LedgerKinds.Subscriptions, subscription);
                    session.Insert(LedgerKinds.BillingAudit, LedgerDocument.Create("opening-subscription:" + subscription.UserId, "subscription-opening-balance",
                        ("UserId", subscription.UserId), ("OccurredAtUtc", now), ("Actor", actor), ("EvidenceSha256", manifest.EvidenceSha256),
                        ("PayloadJson", JsonSerializer.Serialize(subscription))));
                }
                foreach (var invoice in manifest.Orders) await InsertInvoiceAsync(session, invoice, ct);
                session.Insert(LedgerKinds.UsageMigrations, new UsageMigrationRecord { Id = batchId, MigrationId = manifest.MigrationId,
                    BatchIndex = manifest.BatchIndex, ManifestJson = manifestJson, SourceDigest = manifest.SourceDigest,
                    Actor = actor, ImportedAtUtc = now, Signature = manifest.Signature });
                // Every batch rewrites the same plan record, so the revision check serializes concurrent finalization.
                plan.AppliedBatches = checked(plan.AppliedBatches + 1);
                session.Replace(LedgerKinds.UsageMigrations, plan);
                if (plan.AppliedBatches == manifest.BatchCount)
                {
                    // With no legacy source there is no legacy operation day or avatar/month left to cover.
                    session.Insert(LedgerKinds.UsageMigrations, new UsageMigrationRecord { Id = UsageMigrationRecord.MarkerId, MigrationId = manifest.MigrationId,
                        SourceDigest = manifest.SourceDigest, EvidenceSha256 = manifest.EvidenceSha256, Actor = actor,
                        BatchCount = manifest.BatchCount, CompletedAtUtc = now });
                }
                return manifest.MigrationId;
            }, cancellationToken);
        }

        private static string Hash(string value) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    }
}
