using System.Text.Json;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription.Ledger;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.SubscriptionReconciliation;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests.Subscription;

public sealed class UsageReconciliationTests
{
    private static readonly string Avatar = Guid.NewGuid().ToString("D");
    private static readonly TimeProvider ClosedPeriod = new TestTimeProvider(new DateTimeOffset(2026, 10, 1, 0, 0, 0, TimeSpan.Zero));
    private static UsageExternalReceipt Receipt() => new()
    {
        Source = "provider", UserId = Avatar, Month = "2026-09", OperationId = Guid.NewGuid().ToString("D"),
        ConsumingService = "WEB6", Provider = "test-provider", ProviderRequestId = "req-1", ExternalId = "receipt-1",
        AmountUsd = 0.012345m, EvidenceSha256 = new string('a', 64), Actor = "auditor"
    };

    [Theory]
    [InlineData("2026-09", true)] [InlineData("2026-13", false)] [InlineData("2026-9", false)]
    [InlineData("", false)] [InlineData("2026-09-01", false)] [InlineData(null, false)]
    public void MonthIsExact(string month, bool expected) => Assert.Equal(expected, UsageReconciliationMath.IsMonth(month));

    [Fact]
    public void DecimalAuditPreservesPrecisionAndChecksOverflow()
    {
        var a = new UsageLedgerTotals(1, 20, 0, 0.012345m, 0);
        var b = new UsageLedgerTotals(0, -20, 12, -0.012345m, 0.009876m);
        Assert.Equal(new UsageLedgerTotals(1, 0, 12, 0, 0.009876m), a + b);
        Assert.Throws<OverflowException>(() => new UsageLedgerTotals(long.MaxValue, 0, 0, 0, 0) + a);
    }

    [Theory]
    [InlineData("negative")] [InlineData("avatar")] [InlineData("service")] [InlineData("operation")]
    [InlineData("provider")] [InlineData("request")] [InlineData("sha")] [InlineData("actor")]
    public void InvalidEvidenceRejected(string field)
    {
        var r = Receipt();
        switch (field)
        {
            case "negative": r.AmountUsd = -1; break;
            case "avatar": r.UserId = "forged"; break;
            case "service": r.ConsumingService = "WEB11"; break; // WEB4 is valid local evidence since e1af896e7; an unknown service is not.
            case "operation": r.OperationId = "1"; break;
            case "provider": r.Provider = ""; break;
            case "request": r.ProviderRequestId = ""; break;
            case "sha": r.EvidenceSha256 = new string('z', 64); break;
            case "actor": r.Actor = ""; break;
        }
        Assert.Throws<ArgumentException>(r.Validate);
    }

    private static JsonDocument Invoice(string status = "paid", string currency = "usd", string customer = "cus_test", string basis = StripeUsageEvidenceReader.CostBasis) =>
        JsonDocument.Parse(JsonSerializer.Serialize(new
        {
            id = "in_test", status, currency, customer, subtotal = 123,
            metadata = new { oasis_avatar_id = Avatar, oasis_usage_month = "2026-09", oasis_usage_cost_basis = basis }
        }));

    [Fact]
    public void OverageEvidenceUsesCustomerChargesAndTheExactLedgerScope()
    {
        using var json=JsonDocument.Parse(JsonSerializer.Serialize(new {id="in_overage",status="paid",currency="usd",customer="cus_test",subtotal=123,
            metadata=new{oasis_avatar_id=Avatar,oasis_usage_month="2026-09",oasis_usage_cost_basis=StripeUsageEvidenceReader.PaidOverageCostBasis,oasis_ledger_scope="ledger-test"}}));
        var receipt=StripeUsageEvidenceReader.ParseFinalizedInvoice(json.RootElement,"cus_test",Avatar,"2026-09","worker","ledger-test");
        Assert.Equal(1.23m,receipt.AmountUsd);Assert.Equal(StripeUsageEvidenceReader.PaidOverageCostBasis,receipt.BillingCostBasis);
        Assert.Throws<InvalidOperationException>(()=>StripeUsageEvidenceReader.ParseFinalizedInvoice(json.RootElement,"cus_test",Avatar,"2026-09","worker","different-ledger"));
    }
    [Fact]
    public void SignedOverageCreditEvidenceMayBeNegativeWithoutPermittingNegativeProviderReceipts()
    {
        var receipt=new UsageExternalReceipt {Source="stripe",BillingCostBasis=StripeUsageEvidenceReader.PaidOverageCostBasis,ExternalId="in_credit",UserId=Avatar,Month="2026-09",AmountUsd=-.1m,EvidenceSha256=new string('a',64),Actor="test"};
        receipt.Validate();receipt.BillingCostBasis=StripeUsageEvidenceReader.CostBasis;Assert.Throws<ArgumentException>(receipt.Validate);
    }
    [Fact]
    public void StripePaymentStatusDoesNotChangeImmutableAccountingEvidence()
    {
        using var open = Invoice("open"); using var paid = Invoice();
        var a = StripeUsageEvidenceReader.ParseFinalizedInvoice(open.RootElement, "cus_test", Avatar, "2026-09", "worker");
        var b = StripeUsageEvidenceReader.ParseFinalizedInvoice(paid.RootElement, "cus_test", Avatar, "2026-09", "admin");
        Assert.True(UsageReconciliationMath.SameReceipt(a, b)); Assert.Equal(1.23m, a.AmountUsd);
    }

    [Theory]
    [InlineData("draft", "usd", "cus_test", StripeUsageEvidenceReader.CostBasis)]
    [InlineData("void", "usd", "cus_test", StripeUsageEvidenceReader.CostBasis)]
    [InlineData("paid", "eur", "cus_test", StripeUsageEvidenceReader.CostBasis)]
    [InlineData("paid", "usd", "cus_other", StripeUsageEvidenceReader.CostBasis)]
    [InlineData("paid", "usd", "cus_test", "plan-fee")]
    public void StripeEvidenceBoundToFinalizedUsageCost(string status, string currency, string customer, string basis)
    {
        using var invoice = Invoice(status, currency, customer, basis);
        Assert.Throws<InvalidOperationException>(() => StripeUsageEvidenceReader.ParseFinalizedInvoice(invoice.RootElement, "cus_test", Avatar, "2026-09", "worker"));
    }

    private static Dictionary<string, object> CacheMeasurement(string operationId) => new()
    {
        ["Provider"] = "WEB6-cache", ["Model"] = "semantic-cache", ["ProviderRequestId"] = operationId + ":cache",
        ["ClientRequestId"] = operationId + ":cache", ["CostSource"] = "semantic-cache", ["PricingCatalogueVersion"] = "web6-cache-v1",
        ["PromptTokens"] = 0L, ["CompletionTokens"] = 0L, ["Units"] = 0L, ["ActualCostUsd"] = 0m
    };

    [Theory]
    [InlineData("Provider", "external-provider")] [InlineData("Model", "other-model")]
    [InlineData("ProviderRequestId", "other-request")] [InlineData("ClientRequestId", "other-request")]
    [InlineData("CostSource", "other-source")] [InlineData("PricingCatalogueVersion", "other-version")]
    [InlineData("PromptTokens", 1L)] [InlineData("CompletionTokens", 1L)] [InlineData("Units", 1L)] [InlineData("ActualCostUsd", 1L)]
    public void CacheLabelCannotHideExternalOrNonzeroMeasurements(string field, object value)
    {
        string operation = Guid.NewGuid().ToString("D");
        var receipt = CacheMeasurement(operation); receipt[field] = value;
        using var json = JsonDocument.Parse(JsonSerializer.Serialize(receipt));
        Assert.False(UsageReconciliationMath.IsInternalReceipt(json.RootElement, "WEB6", operation, "succeeded"));
    }

    [Theory]
    [InlineData("WEB5")] [InlineData("WEB6")] [InlineData("WEB7")] [InlineData("WEB8")] [InlineData("WEB9")] [InlineData("WEB10")]
    public void IncludedServiceAndKnownUnexecutedReceiptsNeedNoVendorInvoice(string service)
    {
        string operation = Guid.NewGuid().ToString("D");
        var receipt = new Dictionary<string, object>
        {
            ["Provider"] = service, ["ProviderRequestId"] = operation, ["PromptTokens"] = 0L, ["CompletionTokens"] = 0L,
            ["Units"] = 1L, ["ActualCostUsd"] = 0m, ["CostSource"] = "service-catalogue", ["PricingCatalogueVersion"] = "included-request-v1"
        };
        using var included = JsonDocument.Parse(JsonSerializer.Serialize(receipt));
        Assert.True(UsageReconciliationMath.IsInternalReceipt(included.RootElement, service, operation, "succeeded"));
        receipt["CostSource"] = "not-executed"; receipt["PricingCatalogueVersion"] = "no-provider-execution-v1"; receipt["Units"] = 0L;
        using var rejected = JsonDocument.Parse(JsonSerializer.Serialize(receipt));
        Assert.True(UsageReconciliationMath.IsInternalReceipt(rejected.RootElement, service, operation, "failed"));
        Assert.True(UsageReconciliationMath.IsInternalReceipt(rejected.RootElement, service, operation, "cancelled"));
        Assert.False(UsageReconciliationMath.IsInternalReceipt(rejected.RootElement, service, operation, "succeeded"));
    }

    // ----------------------------------------------------------------- holon ledger (real MongoDB replica set, throwaway database)

    private static DateTime Sep22 => new(2026, 9, 22, 0, 0, 0, DateTimeKind.Utc);

    private static SubscriptionUsageAuditEntry AuditRow(string userId, string month, string day, long requests, long reservedUnits, long settledUnits,
        decimal reservedCost, decimal settledCost, string operationId = null) => new()
    {
        Id = Guid.NewGuid().ToString("D"), UserId = userId, Month = month, Day = day, OperationId = operationId, Kind = "authorize",
        RequestsDelta = requests, ReservedUnitsDelta = reservedUnits, SettledUnitsDelta = settledUnits,
        ReservedCostDeltaUsd = reservedCost, SettledCostDeltaUsd = settledCost, OccurredAtUtc = Sep22
    };

    /// <summary>The stored month bucket of a period that saw all of its activity on one day: the month counters and that day's counters.</summary>
    private static SubscriptionUsageBucket MonthBucket(string userId, string month, string day, long requests, long reservedUnits, long settledUnits,
        decimal reservedCost, decimal settledCost) => new()
    {
        Id = userId + ":month:" + month, UserId = userId, PeriodType = "month", Period = month, Requests = requests,
        ReservedUnits = reservedUnits, SettledUnits = settledUnits, ReservedCostUsd = reservedCost, SettledCostUsd = settledCost, UpdatedAtUtc = Sep22,
        Days = new SortedDictionary<string, SubscriptionUsageDay>(StringComparer.Ordinal)
        {
            [day] = new SubscriptionUsageDay { Requests = requests, ReservedUnits = reservedUnits, SettledUnits = settledUnits,
                ReservedCostUsd = reservedCost, SettledCostUsd = settledCost, UpdatedAtUtc = Sep22 }
        }
    };

    private static async Task SeedPeriodAsync(TestLedger ledger, long requests, long reservedTokens, decimal reservedCost, decimal settledCost, long settledUnits = 0)
    {
        await ledger.Insert(LedgerKinds.UsageAudit, AuditRow(Avatar, "2026-09", "2026-09-22", requests, reservedTokens, settledUnits, reservedCost, settledCost));
        await ledger.Insert(LedgerKinds.UsageBuckets,
            MonthBucket(Avatar, "2026-09", "2026-09-22", requests, reservedTokens, settledUnits, reservedCost, settledCost));
    }

    private static SubscriptionUsageEvent EventRow(string operationId, string status, string service = "WEB6", string outcome = null,
        string receiptsJson = null, DateTime? authorized = null, DateTime? expires = null) => new()
    {
        OperationId = operationId, UserId = Avatar, Status = status, ConsumingService = service, Outcome = outcome, ProviderReceiptsJson = receiptsJson,
        AuthorizedAtUtc = authorized ?? Sep22, ExpiresAtUtc = expires ?? default
    };

    private static MongoUsageReconciler Reconciler(TestLedger ledger, TimeProvider time = null,
        StripeUsageInvoiceContract contract = StripeUsageInvoiceContract.IncludedInPlan) => new(ledger.Store, time ?? ClosedPeriod, contract);

    private static UsageExternalReceipt StripeReceipt(string externalId, decimal amount, string userId = null, string month = "2026-09") => new()
    {
        Source = "stripe", UserId = userId ?? Avatar, Month = month, ExternalId = externalId, AmountUsd = amount,
        EvidenceSha256 = new string('b', 64), Actor = "stripe-worker"
    };

    [OurWorldNativeFact]
    public async Task RepeatedReconciliationStatesShareOneReportAndKeepTheLatestCheck()
    {
        await using var ledger = await TestLedger.Create("reconciliation_reports");
        var first = new DateTimeOffset(2026, 11, 1, 0, 0, 0, TimeSpan.Zero);
        var earlier = Reconciler(ledger, new TestTimeProvider(first));
        var later = Reconciler(ledger, new TestTimeProvider(first.AddMinutes(5)));
        await Task.WhenAll(Enumerable.Range(0, 8).Select(index =>
            (index % 2 == 0 ? earlier : later).RecordFailedCheckAsync(Avatar, "2026-10", "Timeout", default)));
        await earlier.RecordFailedCheckAsync(Avatar, "2026-10", "Timeout", default);
        await later.RecordFailedCheckAsync(Avatar, "2026-10", "Unavailable", default);
        await earlier.RecordFailedCheckAsync(Avatar, "2026-09", "Timeout", default);

        var reports = await earlier.GetReportsAsync(Avatar, "2026-10", default);
        Assert.Equal(2, reports.Count);
        var repeated = Assert.Single(reports, report => report.Findings[0].Detail.EndsWith("Timeout"));
        Assert.Equal(first.AddMinutes(5).UtcDateTime, repeated.CheckedAtUtc);
        Assert.Single(await earlier.GetReportsAsync(Avatar, "2026-09", default));
    }

    [OurWorldNativeFact]
    public async Task ExactCacheReceiptBalancesWithoutPhantomProviderEvidence()
    {
        await using var ledger = await TestLedger.Create("reconciliation_cache");
        var store = Reconciler(ledger);
        string operationId = Guid.NewGuid().ToString("D");
        await SeedPeriodAsync(ledger, 1, 0, 0m, 0m);
        await ledger.Insert(LedgerKinds.UsageEvents, EventRow(operationId, "settled", "WEB6", "succeeded",
            JsonSerializer.Serialize(new[] { CacheMeasurement(operationId) })));
        var report = await store.ReconcileAsync(Avatar, "2026-09", default);
        Assert.True(report.Balanced); Assert.True(report.ProviderEvidenceComplete);
        using var json = JsonDocument.Parse(JsonSerializer.Serialize(CacheMeasurement(operationId)));
        Assert.False(UsageReconciliationMath.IsInternalReceipt(json.RootElement, "WEB5", operationId, "succeeded"));
    }

    [OurWorldNativeFact]
    public async Task ReceiptConcurrencyAndConflictAreDurable()
    {
        await using var ledger = await TestLedger.Create("reconciliation_receipts");
        var stores = Enumerable.Range(0, 12).Select(_ => Reconciler(ledger)).ToArray();
        var original = Receipt();
        string json = JsonSerializer.Serialize(original);
        await Task.WhenAll(stores.Select(s => s.RecordReceiptAsync(JsonSerializer.Deserialize<UsageExternalReceipt>(json), default)));
        Assert.Equal(1, await ledger.Count(LedgerKinds.UsageExternalReceipts));
        original.AmountUsd++;
        await Assert.ThrowsAsync<InvalidOperationException>(() => stores[0].RecordReceiptAsync(original, default));
        var report = await stores[0].ReconcileAsync(Avatar, "2026-09", default);
        Assert.Contains(report.Findings, x => x.Code == "ORPHAN_PROVIDER_RECEIPT");
        Assert.False(report.Balanced);
    }

    [OurWorldNativeFact]
    public async Task MultiProviderReceiptsAndStripeMustIndependentlyBalance()
    {
        await using var ledger = await TestLedger.Create("reconciliation_multi");
        var store = Reconciler(ledger, null, StripeUsageInvoiceContract.PassThroughUsd);
        string operationId = Guid.NewGuid().ToString("D");
        await SeedPeriodAsync(ledger, 1, 0, 0m, 0.03m, 5);
        string receiptsJson = JsonSerializer.Serialize(new[]
        {
            new { Provider = "provider-a", ProviderRequestId = "a1", CostSource = "provider", ActualCostUsd = 0.01m },
            new { Provider = "provider-b", ProviderRequestId = "b1", CostSource = "provider", ActualCostUsd = 0.02m }
        });
        await ledger.Insert(LedgerKinds.UsageEvents, EventRow(operationId, "settled", "WEB6", null, receiptsJson));
        var report = await store.ReconcileAsync(Avatar, "2026-09", default);
        Assert.Equal(2, report.Findings.Count(x => x.Code == "MISSING_PROVIDER_RECEIPT"));
        Assert.False(report.ProviderEvidenceComplete); Assert.False(report.StripeEvidenceComplete);
        foreach (var (provider, request, amount) in new[] { ("provider-a", "a1", 0.01m), ("provider-b", "b1", 0.02m) })
        {
            var r = Receipt(); r.OperationId = operationId; r.Provider = provider; r.ProviderRequestId = request; r.AmountUsd = amount;
            await store.RecordReceiptAsync(r, default);
        }
        await store.RecordReceiptAsync(StripeReceipt("in_usage", 0.03m), default);
        report = await store.ReconcileAsync(Avatar, "2026-09", default);
        Assert.True(report.Balanced);
        string expiredId = Guid.NewGuid().ToString("D");
        await ledger.Insert(LedgerKinds.UsageEvents, EventRow(expiredId, "expired", null));
        var impossible = Receipt(); impossible.OperationId = expiredId; impossible.ExternalId = "unexpected";
        await store.RecordReceiptAsync(impossible, default);
        report = await store.ReconcileAsync(Avatar, "2026-09", default);
        Assert.Contains(report.Findings, x => x.Code == "PROVIDER_WORK_AFTER_UNUSED_EXPIRY");
        Assert.False(report.Balanced);
    }

    [OurWorldNativeFact]
    public async Task DetectsProjectionDriftMissingEvidenceAndUnsettledExposure()
    {
        await using var ledger = await TestLedger.Create("reconciliation_drift");
        var store = Reconciler(ledger, new TestTimeProvider(new DateTimeOffset(2026, 10, 1, 0, 0, 0, TimeSpan.Zero)));
        await ledger.Insert(LedgerKinds.UsageAudit, AuditRow(Avatar, "2026-09", "2026-09-22", 1, 10, 0, 0.2m, 0m));
        var report = await store.ReconcileAsync(Avatar, "2026-09", default);
        Assert.Equal(2, report.Findings.Count(x => x.Code == "MISSING_BUCKET"));
        await ledger.Insert(LedgerKinds.UsageBuckets, MonthBucket(Avatar, "2026-09", "2026-09-22", 1, 10, 0, 0.2m, 0m));
        await ledger.Insert(LedgerKinds.UsageEvents, EventRow(Guid.NewGuid().ToString("D"), "recovery-required"));
        report = await store.ReconcileAsync(Avatar, "2026-09", default);
        Assert.DoesNotContain(report.Findings, x => x.Code == "LEDGER_PROJECTION_DRIFT" || x.Code == "MISSING_BUCKET");
        Assert.Equal(1, report.UnsettledOperations); Assert.False(report.Balanced);
        Assert.False(report.ProviderEvidenceComplete);
        await ledger.Update(LedgerKinds.UsageBuckets, Avatar + ":month:2026-09", bucket => bucket.Requests++);
        report = await store.ReconcileAsync(Avatar, "2026-09", default);
        Assert.Contains(report.Findings, x => x.Code == "LEDGER_PROJECTION_DRIFT");
    }

    [OurWorldNativeFact]
    public async Task CurrentMonthSupplierInvoicesArePendingUntilThePeriodCloses()
    {
        await using var ledger = await TestLedger.Create("reconciliation_pending");
        var time = new TestTimeProvider(new DateTimeOffset(2026, 9, 22, 12, 0, 0, TimeSpan.Zero));
        var store = Reconciler(ledger, time);
        await SeedPeriodAsync(ledger, 1, 0, 0, .05m);
        await ledger.Insert(LedgerKinds.UsageEvents, EventRow(Guid.NewGuid().ToString("D"), "settled", "WEB6", "succeeded",
            JsonSerializer.Serialize(new[] { new { Provider = "fixture-provider", ProviderRequestId = "fixture-request", ActualCostUsd = .05m } }), time.Now.UtcDateTime));
        var pending = await store.ReconcileAsync(Avatar, "2026-09", default);
        Assert.True(pending.AwaitingProviderEvidence); Assert.False(pending.Balanced); Assert.False(pending.ActionRequired);
        time.Now = new DateTimeOffset(2026, 10, 1, 0, 0, 0, TimeSpan.Zero);
        var closed = await store.ReconcileAsync(Avatar, "2026-09", default);
        Assert.Contains(closed.Findings, x => x.Code == "MISSING_PROVIDER_RECEIPT"); Assert.True(closed.ActionRequired);
    }

    [OurWorldNativeFact]
    public async Task ActiveLeaseIsPendingUntilPersistedExpiryAndMissingExpiryIsActionable()
    {
        await using var ledger = await TestLedger.Create("reconciliation_lease");
        var time = new TestTimeProvider(new DateTimeOffset(2026, 9, 22, 12, 0, 0, TimeSpan.Zero));
        var store = Reconciler(ledger, time);
        string operationId = Guid.NewGuid().ToString("D");
        await SeedPeriodAsync(ledger, 1, 10, 0.02m, 0m);
        await ledger.Insert(LedgerKinds.UsageEvents, EventRow(operationId, "executing", "WEB6", null, null, time.Now.UtcDateTime, time.Now.AddMinutes(5).UtcDateTime));
        var pending = await store.ReconcileAsync(Avatar, "2026-09", default);
        Assert.False(pending.Balanced); Assert.False(pending.ActionRequired); Assert.True(pending.AwaitingPeriodClose);
        Assert.False(pending.ProviderEvidenceComplete); Assert.False(pending.StripeEvidenceComplete); Assert.Equal(1, pending.UnsettledOperations);
        time.Now = time.Now.AddMinutes(5);
        var expired = await store.ReconcileAsync(Avatar, "2026-09", default);
        Assert.True(expired.ActionRequired); Assert.Contains(expired.Findings, x => x.Code == "UNSETTLED_OPERATION");
        await ledger.Update(LedgerKinds.UsageEvents, operationId, operation => operation.ExpiresAtUtc = default);
        var invalid = await store.ReconcileAsync(Avatar, "2026-09", default);
        Assert.True(invalid.ActionRequired); Assert.Contains(invalid.Findings, x => x.Code == "INVALID_OPERATION_EXPIRY");
    }

    [OurWorldNativeFact]
    public async Task InvoiceAbsenceIsPendingUntilUtcMonthCloses()
    {
        await using var ledger = await TestLedger.Create("reconciliation_invoice");
        var time = new TestTimeProvider(new DateTimeOffset(2026, 9, 30, 23, 59, 59, TimeSpan.Zero));
        var store = Reconciler(ledger, time, StripeUsageInvoiceContract.PassThroughUsd);
        await SeedPeriodAsync(ledger, 1, 0, 0m, 0.05m);
        var pending = await store.ReconcileAsync(Avatar, "2026-09", default);
        Assert.True(pending.AwaitingPeriodClose); Assert.False(pending.Balanced); Assert.False(pending.ActionRequired);
        Assert.False(pending.StripeEvidenceComplete); Assert.Empty(pending.Findings);
        time.Now = time.Now.AddSeconds(1);
        var closed = await store.ReconcileAsync(Avatar, "2026-09", default);
        Assert.False(closed.AwaitingPeriodClose); Assert.True(closed.ActionRequired);
        Assert.Contains(closed.Findings, x => x.Code == "MISSING_STRIPE_RECEIPT");
        await store.RecordReceiptAsync(StripeReceipt("in_period", 0.05m), default);
        Assert.True((await store.ReconcileAsync(Avatar, "2026-09", default)).Balanced);
    }

    [OurWorldNativeFact]
    public async Task IncludedPlanUsageDoesNotRequireAnExtraStripeCostInvoice()
    {
        await using var ledger = await TestLedger.Create("reconciliation_included");
        var store = Reconciler(ledger);
        await SeedPeriodAsync(ledger, 1, 0, 0m, 0.05m);
        var report = await store.ReconcileAsync(Avatar, "2026-09", default);
        Assert.False(report.RequiresStripeUsageInvoice); Assert.True(report.StripeEvidenceComplete);
        Assert.Empty(report.Findings); Assert.True(report.Balanced);
    }

    [OurWorldNativeFact]
    public async Task WorkDiscoveryUnionsAuditBucketsAndOrphanEvidenceWithDistinctBoundedPages()
    {
        await using var ledger = await TestLedger.Create("reconciliation_work");
        var store = Reconciler(ledger);
        await SeedPeriodAsync(ledger, 1, 0, 0m, 0m);
        // Losing the month projection must not remove its immutable audit from the scan.
        await ledger.Store.RunAsync(async (session, token) =>
        {
            session.Delete(LedgerKinds.UsageBuckets, await session.GetAsync(LedgerKinds.UsageBuckets, Avatar + ":month:2026-09", token));
            return true;
        }, default);
        var orphan = Receipt(); orphan.UserId = Guid.NewGuid().ToString("D");
        await store.RecordReceiptAsync(orphan, default);
        await store.RecordReceiptAsync(StripeReceipt("in_orphan", 0.01m, orphan.UserId, "2026-10"), default);
        string bucketOnly = Guid.NewGuid().ToString("D");
        await ledger.Insert(LedgerKinds.UsageBuckets, new SubscriptionUsageBucket { Id = bucketOnly + ":month:2026-09", UserId = bucketOnly, PeriodType = "month", Period = "2026-09" });
        // A duplicate source key must not consume a result slot or skip a later key.
        await ledger.Insert(LedgerKinds.UsageAudit, AuditRow(orphan.UserId, "2026-10", "2026-10-01", 0, 0, 0, 0m, 0m));
        var expected = new[] { Avatar + ":month:2026-09", orphan.UserId + ":month:2026-09", orphan.UserId + ":month:2026-10", bucketOnly + ":month:2026-09" }
            .OrderBy(x => x, StringComparer.Ordinal).ToArray();
        var first = await store.GetWorkAsync("", 2, default);
        var second = await store.GetWorkAsync(first[^1].Id, 2, default);
        var end = await store.GetWorkAsync(second[^1].Id, 2, default);
        Assert.Equal(expected, first.Concat(second).Select(x => x.Id)); Assert.Empty(end);
        Assert.Contains((await store.ReconcileAsync(Avatar, "2026-09", default)).Findings, x => x.Code == "MISSING_BUCKET");
        Assert.Contains((await store.ReconcileAsync(orphan.UserId, "2026-09", default)).Findings, x => x.Code == "ORPHAN_PROVIDER_RECEIPT");
    }

    private sealed class TestTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    [OurWorldNativeFact]
    public async Task ProviderCorrectionsAffectOnlyTheirBoundReceiptAndBillingAdjustmentsAffectOnlyInvoiceTotals()
    {
        await using var ledger = await TestLedger.Create("reconciliation_corrections");
        var store = Reconciler(ledger);
        await SeedPeriodAsync(ledger, 1, 0, 0m, 0.05m);
        string operation = Guid.NewGuid().ToString("D");
        await ledger.Insert(LedgerKinds.UsageEvents, EventRow(operation, "settled", "WEB6", "succeeded", JsonSerializer.Serialize(new[] {
            new { Provider = "provider-a", ProviderRequestId = "a1", ActualCostUsd = 0.01m },
            new { Provider = "provider-b", ProviderRequestId = "b1", ActualCostUsd = 0.04m }
        })));
        SubscriptionUsageAuditEntry Correction(string kind, string provider, string request, decimal amount)
        {
            var row = AuditRow(Avatar, "2026-09", "2026-09-22", 0, 0, 0, 0m, amount, operation);
            row.Kind = "correction"; row.CorrectionKind = kind; row.Provider = provider; row.ProviderRequestId = request;
            return row;
        }
        await ledger.Insert(LedgerKinds.UsageAudit, Correction("provider-measurement", "provider-a", "a1", 0.02m), Correction("billing-adjustment", "", "", -0.01m));
        // The month and its day are one stored bucket; both counters carry the corrections.
        await ledger.Update(LedgerKinds.UsageBuckets, Avatar + ":month:2026-09", bucket =>
        {
            bucket.SettledCostUsd += 0.01m;
            bucket.Days["2026-09-22"].SettledCostUsd += 0.01m;
        });
        foreach (var (provider, request, cost) in new[] { ("provider-a", "a1", 0.03m), ("provider-b", "b1", 0.04m) })
        {
            var evidence = Receipt(); evidence.OperationId = operation; evidence.Provider = provider; evidence.ProviderRequestId = request; evidence.AmountUsd = cost;
            await store.RecordReceiptAsync(evidence, default);
        }
        await store.RecordReceiptAsync(StripeReceipt("in_corrected", 0.06m), default);
        var report = await store.ReconcileAsync(Avatar, "2026-09", default);
        Assert.True(report.Balanced); Assert.Empty(report.Findings);
    }

    [OurWorldNativeFact]
    public async Task OpeningBalanceCannotFabricateCompleteHistoricalProviderEvidence()
    {
        await using var ledger = await TestLedger.Create("reconciliation_opening");
        var store = Reconciler(ledger);
        await SeedPeriodAsync(ledger, 1, 0, 0m, 0m);
        string operation = Guid.NewGuid().ToString("D"), sourceHash = new string('a', 64);
        var settled = EventRow(operation, "settled", "WEB6", null, "[]");
        settled.SettlementFingerprint = "legacy:" + sourceHash;
        await ledger.Insert(LedgerKinds.UsageEvents, settled);
        var report = await store.ReconcileAsync(Avatar, "2026-09", default);
        Assert.False(report.Balanced); Assert.False(report.ProviderEvidenceComplete); Assert.True(report.ActionRequired);
        Assert.Contains(report.Findings, x => x.Code == "HISTORICAL_PROVIDER_EVIDENCE_REQUIRED" && x.Reference == operation + ":legacy:" + sourceHash);
    }
}
