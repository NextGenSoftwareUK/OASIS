using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Linq;
using System.Linq.Expressions;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription.Ledger;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.SubscriptionReconciliation;

public enum StripeUsageInvoiceContract { IncludedInPlan, PassThroughUsd }

/// <summary>Read-only verification of ledger projections and external evidence. Never repairs balances. Its own records
/// (external receipts and reconciliation reports) are holons on the subscription ledger
/// (<see cref="LedgerKinds.UsageExternalReceipts"/>, <see cref="LedgerKinds.ReconciliationReports"/>). The class name is
/// historical, like <c>MongoSubscriptionUsageRepository</c>: it no longer touches MongoDB directly.</summary>
public sealed class MongoUsageReconciler
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = false };
    private readonly LedgerStore _ledger;
    private readonly TimeProvider _time;
    private readonly StripeUsageInvoiceContract _invoiceContract;
    private static readonly Meter Meter = new("OASIS.Subscription.Reconciliation", "1.0.0");
    private static readonly Counter<long> Drift = Meter.CreateCounter<long>("oasis.subscription.reconciliation.findings");
    private static readonly Histogram<double> Latency = Meter.CreateHistogram<double>("oasis.subscription.reconciliation.duration", "s");
    private static long _lastSuccess;
    private static readonly ObservableGauge<long> LastSuccess = Meter.CreateObservableGauge("oasis.subscription.reconciliation.last_success_unixtime", () => Interlocked.Read(ref _lastSuccess), "s");

    public MongoUsageReconciler(LedgerStore ledger, TimeProvider timeProvider = null,
        StripeUsageInvoiceContract invoiceContract = StripeUsageInvoiceContract.IncludedInPlan)
    {
        _ledger = ledger ?? throw new ArgumentNullException(nameof(ledger));
        _time = timeProvider ?? TimeProvider.System;
        _invoiceContract = invoiceContract;
    }

    public async Task<UsageExternalReceipt> RecordReceiptAsync(UsageExternalReceipt receipt, CancellationToken ct)
    {
        receipt.Validate();
        receipt.RecordedAtUtc = _time.GetUtcNow().UtcDateTime;
        return await _ledger.RunAsync(async (session, token) =>
        {
            var original = await session.GetAsync(LedgerKinds.UsageExternalReceipts, receipt.Id, token);
            if (original == null) return session.Insert(LedgerKinds.UsageExternalReceipts, receipt);
            if (!UsageReconciliationMath.SameReceipt(original, receipt))
                throw new InvalidOperationException("RECEIPT_ID_CONFLICT: immutable evidence already exists with different accounting fields.");
            return original;
        }, ct);
    }

    public async Task<UsageReconciliationReport> ReconcileAsync(string userId, string month, CancellationToken ct)
    {
        if (!Guid.TryParseExact(userId, "D", out _) || !UsageReconciliationMath.IsMonth(month))
            throw new ArgumentException("A canonical avatar UUID and yyyy-MM month are required.");
        var watch = Stopwatch.StartNew();
        // One read-only unit of work: nothing is written, so it is never retried for a conflict.
        var report = await _ledger.RunAsync((session, token) => CheckAsync(session, userId, month, token), ct);
        await SaveReportAsync(report, ct);
        Interlocked.Exchange(ref _lastSuccess, _time.GetUtcNow().ToUnixTimeSeconds());
        foreach (var finding in report.Findings) Drift.Add(1, new KeyValuePair<string, object>("code", finding.Code));
        Latency.Record(watch.Elapsed.TotalSeconds);
        return report;
    }

    private async Task<UsageReconciliationReport> CheckAsync(LedgerSession session, string userId, string month, CancellationToken token)
    {
        var result = new UsageReconciliationReport { UserId = userId, Month = month, CheckedAtUtc = _time.GetUtcNow().UtcDateTime,
            RequiresStripeUsageInvoice = _invoiceContract == StripeUsageInvoiceContract.PassThroughUsd };
        var expected = new Dictionary<string, UsageLedgerTotals>(StringComparer.Ordinal);
        var providerCorrections = new Dictionary<(string OperationId, string Provider, string RequestId), decimal>();
        await foreach (var entry in session.StreamAsync(LedgerKinds.UsageAudit,
            row => CosmicQueryMetadata.Value<string>(row, LedgerKeys.UserId) == userId && CosmicQueryMetadata.Value<string>(row, LedgerKeys.Month) == month,
            q => q.OrderBy(row => CosmicQueryMetadata.Value<string>(row, LedgerKeys.Id)), 500, token))
        {
            var delta = UsageReconciliationMath.ReadAudit(entry);
            if (entry.Kind == "correction" && entry.CorrectionKind == "provider-measurement")
            {
                var key = (entry.OperationId, entry.Provider, entry.ProviderRequestId);
                providerCorrections[key] = checked(providerCorrections.GetValueOrDefault(key) + delta.SettledCostUsd);
            }
            foreach (var bucket in new[] { userId + ":month:" + month, userId + ":day:" + entry.Day })
                expected[bucket] = expected.GetValueOrDefault(bucket) + delta;
        }

<<<<<<< ../m4/x.ours
            var start = DateTime.SpecifyKind(DateTime.ParseExact(month, "yyyy-MM", System.Globalization.CultureInfo.InvariantCulture), DateTimeKind.Utc);
            result.AwaitingPeriodClose = result.CheckedAtUtc < start.AddMonths(1);
            var eventFilter = new BsonDocument { { "UserId", userId }, { "AuthorizedAtUtc", new BsonDocument { { "$gte", start }, { "$lt", start.AddMonths(1) } } } };
            var events = _database.GetCollection<BsonDocument>("subscription_usage_events");
            bool providerComplete = true;
            using (var cursor = await events.FindAsync(tx, eventFilter, cancellationToken: token))
                while (await cursor.MoveNextAsync(token))
                    foreach (var operation in cursor.Current)
                    {
                        string operationId = operation["OperationId"].AsString;
                        if (operation["Status"].AsString == "expired") continue; // No execution was claimed; exposure was released by WEB4.
                        if (operation["Status"].AsString is not ("settled" or "platform-settled"))
                        {
                            providerComplete = false;
                            result.UnsettledOperations++;
                            if (!operation.TryGetValue("ExpiresAtUtc", out var expiry) || expiry.BsonType != BsonType.DateTime)
                                Add(result, "INVALID_OPERATION_EXPIRY", operationId, "An unsettled operation has no valid persisted lease expiry.");
                            else if (expiry.ToUniversalTime() <= result.CheckedAtUtc)
                                Add(result, "UNSETTLED_OPERATION", operationId, "The execution lease expired without a definitive provider outcome.");
                            continue;
                        }
                        var evidence = await _receipts.Find(tx, x => x.Source == "provider" && x.OperationId == operationId).ToListAsync(token);
                        using var persistedReceipts = JsonDocument.Parse(operation["ProviderReceiptsJson"].AsString);
                        if (persistedReceipts.RootElement.GetArrayLength() == 0)
                        {
                            providerComplete = false;
                            string fingerprint = operation.GetValue("SettlementFingerprint", "").AsString;
                            bool historical = fingerprint.StartsWith("legacy:", StringComparison.Ordinal);
                            Add(result, historical ? "HISTORICAL_PROVIDER_EVIDENCE_REQUIRED" : "MISSING_PROVIDER_MEASUREMENT",
                                historical ? operationId + ":" + fingerprint : operationId,
                                historical ? "Opening balances preserve accounting totals but do not establish per-provider measurements; reconcile the retained legacy source evidence."
                                    : "A settled operation has no immutable provider or service measurement.");
                        }
                        var expectedReceipts = persistedReceipts.RootElement.EnumerateArray().Where(x =>
                            !UsageReconciliationMath.IsInternalReceipt(x, operation["ConsumingService"].AsString,
                                operationId, operation.GetValue("Outcome", "").AsString)).ToList();
                        foreach (var measurement in expectedReceipts)
                        {
                            string provider = measurement.GetProperty("Provider").GetString();
                            string requestId = measurement.GetProperty("ProviderRequestId").GetString();
                            decimal expectedCost = checked(measurement.GetProperty("ActualCostUsd").GetDecimal() +
                                providerCorrections.GetValueOrDefault((operationId, provider, requestId)));
                            var matched = evidence.Where(x => x.Provider == provider && x.ProviderRequestId == requestId).ToList();
                            if (matched.Count == 0)
                            {
                                providerComplete = false;
                                if(result.AwaitingPeriodClose)result.AwaitingProviderEvidence=true;
                                else Add(result, "MISSING_PROVIDER_RECEIPT", operationId + ":" + requestId, "Provider cost remains independently unverified.");
                            }
                            else if (matched.Count != 1 || matched[0].UserId != userId || matched[0].Month != month ||
                                matched[0].ConsumingService != operation["ConsumingService"].AsString ||
                                matched[0].AmountUsd != expectedCost)
                                Add(result, "PROVIDER_RECEIPT_DRIFT", operationId + ":" + requestId, "Provider receipt identity, count or cost differs from settlement.");
                        }
                        if (evidence.Any(x => !expectedReceipts.Any(r => r.GetProperty("Provider").GetString() == x.Provider && r.GetProperty("ProviderRequestId").GetString() == x.ProviderRequestId)))
                            Add(result, "UNEXPECTED_PROVIDER_RECEIPT", operationId, "External evidence contains a provider call absent from settlement.");
                    }
            // Detect evidence with no ledger operation, not only ledger entries missing evidence.
            var providerReceipts = _receipts.Find(tx, x => x.UserId == userId && x.Month == month && x.Source == "provider");
            using (var cursor = await providerReceipts.ToCursorAsync(token))
                while (await cursor.MoveNextAsync(token))
                    foreach (var receipt in cursor.Current)
                    {
                        var owned = await events.Find(tx, new BsonDocument { { "OperationId", receipt.OperationId }, { "UserId", userId } }).FirstOrDefaultAsync(token);
                        if (owned == null)
                            Add(result, "ORPHAN_PROVIDER_RECEIPT", receipt.Id, "Provider evidence has no owned ledger operation.");
                        else if (owned["Status"].AsString == "expired")
                            Add(result, "PROVIDER_WORK_AFTER_UNUSED_EXPIRY", receipt.Id, "Provider evidence exists for an authorization that never acknowledged execution.");
                    }
=======
        // The month bucket holds that month's day counters; its logical month and day buckets are what the audit deltas must sum to.
        var buckets = new List<SubscriptionUsageBucket>();
        await foreach (var bucket in session.StreamAsync(LedgerKinds.UsageBuckets,
            row => CosmicQueryMetadata.Value<string>(row, LedgerKeys.UserId) == userId &&
                CosmicQueryMetadata.Value<string>(row, LedgerKeys.PeriodType) == "month" && CosmicQueryMetadata.Value<string>(row, LedgerKeys.Period) == month,
            q => q.OrderBy(row => CosmicQueryMetadata.Value<string>(row, LedgerKeys.Period)), 500, token))
            buckets.AddRange(UsageBucketViews.Expand(bucket));
        foreach (var bucket in buckets)
        {
            var actual = UsageReconciliationMath.ReadBucket(bucket);
            if (!expected.Remove(bucket.Id, out var sum) || actual != sum)
                Add(result, "LEDGER_PROJECTION_DRIFT", bucket.Id, "Bucket differs from immutable audit deltas.");
        }
        foreach (string missing in expected.Keys) Add(result, "MISSING_BUCKET", missing, "Audit exists without its projection.");
>>>>>>> ../m4/x.theirs

        var start = DateTime.SpecifyKind(DateTime.ParseExact(month, "yyyy-MM", System.Globalization.CultureInfo.InvariantCulture), DateTimeKind.Utc);
        result.AwaitingPeriodClose = result.CheckedAtUtc < start.AddMonths(1);
        long fromTicks = LedgerFields.Ticks(start), toTicks = LedgerFields.Ticks(start.AddMonths(1));
        bool providerComplete = true;
        await foreach (var operation in session.StreamAsync(LedgerKinds.UsageEvents,
            row => CosmicQueryMetadata.Value<string>(row, LedgerKeys.UserId) == userId &&
                CosmicQueryMetadata.Value<long>(row, LedgerKeys.AuthorizedAtUtc) >= fromTicks && CosmicQueryMetadata.Value<long>(row, LedgerKeys.AuthorizedAtUtc) < toTicks,
            q => q.OrderBy(row => CosmicQueryMetadata.Value<string>(row, LedgerKeys.OperationId)), 500, token))
        {
            string operationId = operation.OperationId;
            if (operation.Status == "expired") continue; // No execution was claimed; exposure was released by WEB4.
            if (operation.Status != "settled")
            {
                providerComplete = false;
                result.UnsettledOperations++;
                if (operation.ExpiresAtUtc == default)
                    Add(result, "INVALID_OPERATION_EXPIRY", operationId, "An unsettled operation has no valid persisted lease expiry.");
                else if (operation.ExpiresAtUtc.ToUniversalTime() <= result.CheckedAtUtc)
                    Add(result, "UNSETTLED_OPERATION", operationId, "The execution lease expired without a definitive provider outcome.");
                continue;
            }
            var evidence = await session.FindAsync(LedgerKinds.UsageExternalReceipts,
                row => CosmicQueryMetadata.Value<string>(row, LedgerKeys.Source) == "provider" && CosmicQueryMetadata.Value<string>(row, LedgerKeys.OperationId) == operationId,
                null, LedgerSession.DefaultMaximumRows, false, token);
            using var persistedReceipts = JsonDocument.Parse(operation.ProviderReceiptsJson);
            if (persistedReceipts.RootElement.GetArrayLength() == 0)
            {
                providerComplete = false;
                string fingerprint = operation.SettlementFingerprint ?? "";
                bool historical = fingerprint.StartsWith("legacy:", StringComparison.Ordinal);
                Add(result, historical ? "HISTORICAL_PROVIDER_EVIDENCE_REQUIRED" : "MISSING_PROVIDER_MEASUREMENT",
                    historical ? operationId + ":" + fingerprint : operationId,
                    historical ? "Opening balances preserve accounting totals but do not establish per-provider measurements; reconcile the retained legacy source evidence."
                        : "A settled operation has no immutable provider or service measurement.");
            }
            var expectedReceipts = persistedReceipts.RootElement.EnumerateArray().Where(x =>
                !UsageReconciliationMath.IsInternalReceipt(x, operation.ConsumingService, operationId, operation.Outcome ?? "")).ToList();
            foreach (var measurement in expectedReceipts)
            {
                string provider = measurement.GetProperty("Provider").GetString();
                string requestId = measurement.GetProperty("ProviderRequestId").GetString();
                decimal expectedCost = checked(measurement.GetProperty("ActualCostUsd").GetDecimal() +
                    providerCorrections.GetValueOrDefault((operationId, provider, requestId)));
                var matched = evidence.Where(x => x.Provider == provider && x.ProviderRequestId == requestId).ToList();
                if (matched.Count == 0)
                {
                    providerComplete = false;
                    // The month may still be accumulating supplier statements; pending is not drift.
                    if (result.AwaitingPeriodClose) result.AwaitingProviderEvidence = true;
                    else Add(result, "MISSING_PROVIDER_RECEIPT", operationId + ":" + requestId, "Provider cost remains independently unverified.");
                }
                else if (matched.Count != 1 || matched[0].UserId != userId || matched[0].Month != month ||
                    matched[0].ConsumingService != operation.ConsumingService || matched[0].AmountUsd != expectedCost)
                    Add(result, "PROVIDER_RECEIPT_DRIFT", operationId + ":" + requestId, "Provider receipt identity, count or cost differs from settlement.");
            }
            if (evidence.Any(x => !expectedReceipts.Any(r => r.GetProperty("Provider").GetString() == x.Provider && r.GetProperty("ProviderRequestId").GetString() == x.ProviderRequestId)))
                Add(result, "UNEXPECTED_PROVIDER_RECEIPT", operationId, "External evidence contains a provider call absent from settlement.");
        }

        // Detect evidence with no ledger operation, not only ledger entries missing evidence.
        await foreach (var receipt in session.StreamAsync(LedgerKinds.UsageExternalReceipts,
            row => CosmicQueryMetadata.Value<string>(row, LedgerKeys.UserId) == userId && CosmicQueryMetadata.Value<string>(row, LedgerKeys.Month) == month &&
                CosmicQueryMetadata.Value<string>(row, LedgerKeys.Source) == "provider",
            q => q.OrderBy(row => CosmicQueryMetadata.Value<string>(row, LedgerKeys.Id)), 500, token))
        {
            var owned = await session.GetAsync(LedgerKinds.UsageEvents, receipt.OperationId, token);
            if (owned == null || owned.UserId != userId)
                Add(result, "ORPHAN_PROVIDER_RECEIPT", receipt.Id, "Provider evidence has no owned ledger operation.");
            else if (owned.Status == "expired")
                Add(result, "PROVIDER_WORK_AFTER_UNUSED_EXPIRY", receipt.Id, "Provider evidence exists for an authorization that never acknowledged execution.");
        }

        var stripe = await session.FindAsync(LedgerKinds.UsageExternalReceipts,
            row => CosmicQueryMetadata.Value<string>(row, LedgerKeys.UserId) == userId && CosmicQueryMetadata.Value<string>(row, LedgerKeys.Month) == month &&
                CosmicQueryMetadata.Value<string>(row, LedgerKeys.Source) == "stripe",
            null, LedgerSession.DefaultMaximumRows, false, token);
        var monthBuckets = buckets.Where(x => x.PeriodType == "month").ToList();
        decimal ledgerCost = monthBuckets.Sum(x => x.SettledCostUsd);
        decimal customerOverages = monthBuckets.Sum(x => x.SettledOverageUsd);
        decimal roundedOverages = decimal.Round(customerOverages, 2, MidpointRounding.AwayFromZero);
        result.RequiresStripeUsageInvoice |= roundedOverages > 0;
        var usageInvoices = stripe.Where(x => x.BillingCostBasis == StripeUsageEvidenceReader.CostBasis).ToList();
        var overageInvoices = stripe.Where(x => x.BillingCostBasis == StripeUsageEvidenceReader.PaidOverageCostBasis).ToList();
        // Current-month costs are still accumulating. Invoice completeness can only
        // be asserted after the UTC period closes; pending is not a balanced report.
        if (!result.AwaitingPeriodClose)
        {
            // Included usage is funded by the fixed monthly plan. Its USD provider cost
            // is not a second customer invoice. An explicit pass-through contract requires one.
            bool providerInvoiceRequired = _invoiceContract == StripeUsageInvoiceContract.PassThroughUsd && ledgerCost > 0;
            result.StripeEvidenceComplete = (!providerInvoiceRequired || usageInvoices.Count > 0) && (roundedOverages == 0 || overageInvoices.Count > 0);
            if (!result.StripeEvidenceComplete) Add(result, "MISSING_STRIPE_RECEIPT", month, "No finalized USD invoice evidence for the required billing contract.");
            if (usageInvoices.Count > 0 && usageInvoices.Sum(x => x.AmountUsd) != decimal.Round(ledgerCost, 2, MidpointRounding.AwayFromZero))
                Add(result, "STRIPE_USAGE_DRIFT", month, "Pass-through invoice subtotal differs from provider costs rounded once.");
            if (overageInvoices.Sum(x => x.AmountUsd) != roundedOverages)
                Add(result, "STRIPE_OVERAGE_DRIFT", month, "USD overage invoice subtotals differ from customer charges rounded once; included provider costs are not extra charges.");
            var statements = await session.FindAsync(LedgerKinds.OverageStatements, UserMonth(userId, month), null, LedgerSession.DefaultMaximumRows, false, token);
            if (statements.Any(x => x.State != "paid")) Add(result, "OVERAGE_COLLECTION_PENDING", month, "One or more overage statements have not been paid or require operator resolution.");
        }
        result.ProviderEvidenceComplete = providerComplete;
        return result;
    }

    private static Expression<Func<Holon, bool>> UserMonth(string userId, string month) =>
        row => CosmicQueryMetadata.Value<string>(row, LedgerKeys.UserId) == userId && CosmicQueryMetadata.Value<string>(row, LedgerKeys.Month) == month;

    /// <summary>Stores the derived state once: the id is the hash of every result field except the check time, so repeated
    /// passes over an unchanged account share one report and only advance its latest <c>CheckedAtUtc</c> (never backwards).</summary>
    private Task SaveReportAsync(UsageReconciliationReport report, CancellationToken ct)
    {
        var state = new UsageReconciliationReport
        {
            Id = null, UserId = report.UserId, Month = report.Month, CheckedAtUtc = default,
            RequiresStripeUsageInvoice = report.RequiresStripeUsageInvoice, ProviderEvidenceComplete = report.ProviderEvidenceComplete,
            StripeEvidenceComplete = report.StripeEvidenceComplete, AwaitingPeriodClose = report.AwaitingPeriodClose,
            AwaitingProviderEvidence = report.AwaitingProviderEvidence, UnsettledOperations = report.UnsettledOperations,
            Findings = report.Findings
                .OrderBy(finding => finding.Code, StringComparer.Ordinal)
                .ThenBy(finding => finding.Reference, StringComparer.Ordinal)
                .ThenBy(finding => finding.Detail, StringComparer.Ordinal).ToList()
        };
        report.Id = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(state, Json))));
        state.Id = report.Id;
        state.CheckedAtUtc = report.CheckedAtUtc;
        return _ledger.RunAsync(async (session, token) =>
        {
            var stored = await session.GetAsync(LedgerKinds.ReconciliationReports, state.Id, token);
            if (stored == null) { session.Insert(LedgerKinds.ReconciliationReports, state); return true; }
            if (state.CheckedAtUtc > stored.CheckedAtUtc)
            {
                stored.CheckedAtUtc = state.CheckedAtUtc;
                session.Replace(LedgerKinds.ReconciliationReports, stored);
            }
            return true;
        }, ct);
    }

    private static void Add(UsageReconciliationReport report, string code, string reference, string detail) =>
        report.Findings.Add(new UsageReconciliationFinding { Code = code, Reference = reference, Detail = detail });

    public Task<IReadOnlyList<UsageReconciliationReport>> GetReportsAsync(string userId, string month, CancellationToken ct) =>
        _ledger.RunAsync(async (session, token) => (IReadOnlyList<UsageReconciliationReport>)await session.FindAsync(LedgerKinds.ReconciliationReports, UserMonth(userId, month),
            q => q.OrderByDescending(row => CosmicQueryMetadata.Value<long>(row, LedgerKeys.CheckedAtUtc))
                .ThenByDescending(row => CosmicQueryMetadata.Value<string>(row, LedgerKeys.Id)).Take(100), 100, false, token), ct);

    public async Task RecordFailedCheckAsync(string userId, string month, string failureType, CancellationToken ct)
    {
        var report = new UsageReconciliationReport { UserId = userId, Month = month, CheckedAtUtc = _time.GetUtcNow().UtcDateTime };
        Add(report, "RECONCILIATION_FAILED", userId + ":" + month, "The check did not complete: " + failureType);
        await SaveReportAsync(report, ct);
        Drift.Add(1, new KeyValuePair<string, object>("code", "RECONCILIATION_FAILED"));
    }

    public async Task<IReadOnlyList<(string Id, string UserId, string Month)>> GetWorkAsync(string afterId, int limit, CancellationToken ct)
    {
        string afterUser = null, afterMonth = null;
        if (!string.IsNullOrEmpty(afterId))
        {
            var parts = afterId.Split(":month:", StringSplitOptions.None);
            if (parts.Length != 2 || !Guid.TryParseExact(parts[0], "D", out _) || !UsageReconciliationMath.IsMonth(parts[1]))
                throw new ArgumentException("A canonical account-month reconciliation cursor is required.");
            (afterUser, afterMonth) = (parts[0], parts[1]);
        }
        int pageSize = Math.Clamp(limit, 1, 100);
        // Each independent accounting source contributes its first N distinct keys after the cursor.
        // Their sorted union contains the first N keys globally, even if a projection
        // was lost or an external receipt has no corresponding ledger activity.
        return await _ledger.RunAsync(async (session, token) =>
        {
            var pages = new[]
            {
                await ReadWorkSourceAsync(session, LedgerKinds.UsageBuckets, row => CosmicQueryMetadata.Value<string>(row, LedgerKeys.PeriodType) == "month",
                    q => q.OrderBy(row => CosmicQueryMetadata.Value<string>(row, LedgerKeys.UserId)).ThenBy(row => CosmicQueryMetadata.Value<string>(row, LedgerKeys.Period)),
                    x => (x.UserId, x.Period), afterUser, afterMonth, pageSize, token),
                await ReadWorkSourceAsync(session, LedgerKinds.UsageAudit, null,
                    q => q.OrderBy(row => CosmicQueryMetadata.Value<string>(row, LedgerKeys.UserId)).ThenBy(row => CosmicQueryMetadata.Value<string>(row, LedgerKeys.Month))
                        .ThenBy(row => CosmicQueryMetadata.Value<string>(row, LedgerKeys.Id)),
                    x => (x.UserId, x.Month), afterUser, afterMonth, pageSize, token),
                await ReadWorkSourceAsync(session, LedgerKinds.UsageExternalReceipts, null,
                    q => q.OrderBy(row => CosmicQueryMetadata.Value<string>(row, LedgerKeys.UserId)).ThenBy(row => CosmicQueryMetadata.Value<string>(row, LedgerKeys.Month))
                        .ThenBy(row => CosmicQueryMetadata.Value<string>(row, LedgerKeys.Id)),
                    x => (x.UserId, x.Month), afterUser, afterMonth, pageSize, token)
            };
            return (IReadOnlyList<(string Id, string UserId, string Month)>)pages.SelectMany(x => x).DistinctBy(x => x.Id)
                .OrderBy(x => x.Id, StringComparer.Ordinal).Take(pageSize).ToList();
        }, ct);
    }

    private static async Task<List<(string Id, string UserId, string Month)>> ReadWorkSourceAsync<T>(LedgerSession session, LedgerKind<T> kind,
        Expression<Func<Holon, bool>> filter, Func<IQueryable<Holon>, IOrderedQueryable<Holon>> order, Func<T, (string User, string Month)> identity,
        string afterUser, string afterMonth, int limit, CancellationToken token) where T : class
    {
        // Streamed in (user, month) order; rows at or before the cursor are skipped and each distinct key counts once.
        var keys = new List<(string Id, string UserId, string Month)>();
        await foreach (var row in session.StreamAsync(kind, filter, order, 500, token))
        {
            var (user, month) = identity(row);
            if (afterUser != null)
            {
                int byUser = string.CompareOrdinal(user, afterUser);
                if (byUser < 0 || (byUser == 0 && string.CompareOrdinal(month, afterMonth) <= 0)) continue;
            }
            if (!Guid.TryParseExact(user, "D", out _) || !UsageReconciliationMath.IsMonth(month))
                throw new InvalidOperationException("Reconciliation source contains an invalid account-month identity: " + kind.Name);
            string id = user + ":month:" + month;
            if (keys.Count > 0 && keys[^1].Id == id) continue;
            keys.Add((id, user, month));
            if (keys.Count == limit) break;
        }
        return keys;
    }
}
