# Frozen raw-MongoDB billing baseline

Copy of `Services/Subscription` and `Services/SubscriptionReconciliation` at commit `7d394d8166` (the last billing code that
used raw MongoDB collections and builders, before the holon ledger port), plus `VerifiedMongoIndexes` from Core commit `ba4d9c3`.

It exists only as the "old" side of `Scripts/Benchmarks/run_holon_billing_benchmark.sh`. Never reference it from production
code and do not edit it: it is a measurement baseline, not a code path. Edits made when copying: namespace
(`...Benchmarks.FrozenRawMongoBaseline`), `MongoSubscriptionUsageRepository` -> `FrozenRawMongoUsageRepository`,
`MongoUsageReconciler` -> `FrozenRawMongoUsageReconciler`, the `Purge.PurgeChoice` reference fully qualified in
`AppUsageSettingsPatch.cs`, and two files dropped because they depend on the live controller and are off the billed-request
path (`UsageWarningReader.cs`, `UsageWarningEmailService.cs`).

Usage-record collections it writes (old layout): `subscription_usage_events`, `subscription_usage_buckets`,
`subscription_usage_audit`, plus `subscription_records` and the reconciler's own collections. The benchmark drops its throwaway
database when it finishes.
