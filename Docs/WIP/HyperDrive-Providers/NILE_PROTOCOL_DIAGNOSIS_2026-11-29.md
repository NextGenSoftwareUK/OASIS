# Nile driver startup diagnosis and repair

29 November2026. Previous official-engine CI46204722388/46205454787 failed before storage receipts with Npgsql9.0.3 ParseComplete/RowDescription ordering. The pre-suite observer opened Npgsql before provider activation, so the original symptom did not locate a CRUD defect.

## Verified diagnosis

CI46232593279 on fd20370a succeeds1/1 with actual official image83735c90. Default type discovery fails at connection open (NpgsqlException); the documented explicit builtin-type profile opens and passes SELECT1 plus real parameterized UUID/text/bool/int round trips. No OASIS tables were created. Artifact15298497169/642B/SHA256df570733c16cf4c98562d7fa75ee93decc2db978931cdc4abc6db2d878891ad0 verified in RAM. Owned container/volumes/image-if-new/cache/build outputs and fixture removed; no local runtime or download retained. This is diagnosis, not52-check/native-hosted acceptance.

## Shipping repair in qualification

Invariant: every Nile connection uses its mandatory supported builtin-type data source. Shared PostgreSQL now acquires connections through one protected virtual factory (all12existing internal sites); its default still constructs the same Npgsql connection with unchanged settings/SQL. Nile owns one reusable lazily built NpgsqlDataSource configured with ConfigureTypeLoading(options=>options.EnableTypeLoading(false)); deactivation closes its pool and permits reactivation, final disposal closes it and rejects reuse. No error-driven profile switch, retry, legacy API, plaintext alternate store or disabling of caller TLS settings. Physical storage columns use builtin UUID/text/bool/int/timestamptz; application metadata remains canonical JSON. The observer uses its own explicitly configured real driver and never substitutes for the public constructor. Full52-check suite plus2native-key modes and independent empty native tables remain required before acceptance. Native baseline130/163 unchanged pending CI. Current peer Coref282f4fc retained; no new DNA setting/deployed variable, shared Atlas call, owner action or local environment.

[Npgsql9 supported configuration](https://www.npgsql.org/doc/release-notes/9.0.html), [type-loading API](https://www.npgsql.org/doc/api/Npgsql.NpgsqlTypeLoadingOptionsBuilder.html). Hosted Nile/tenant isolation/retained data/other interfaces remain separate.

## First native write failure

CI46233119612/sourcecf1e7286 passes activation in both modes but fails avatar-save acknowledgement(1/26each); no native credit. Artifact15298399838/1759B/SHA256e8375383b0d7b23aa7e9f963442647961fc98ddb8ad0a2879864998323acf12d retained. The generic conformance failure does not carry the original provider exception. One bounded diagnostic now observes the real public-constructor save outcome, independent exact-ID native row count, and first query/isolation readback within a real serializable transaction. Capture only error type/SQLState/method names, never message/SQL/parameters/credentials. Do not guess a transaction downgrade, retry an uncertain original write or claim diagnosis as native acceptance. Every attempt uses a new explicitly disposable owned CI engine, not retained/user data.

## Verified transaction/write control; pooled-session variable isolated

CI46233678970/source3a7eef1a succeeds1/1: the real public constructor saves an avatar (IsErrorfalse/IsSavedtrue/SavedCount1), independent native row count1, and the real serializable transaction/isolation readback/rollback succeed. Artifact15299365600/634B/SHA2569e9f2585f4a0f81ae70465abd9f7ac9e9ab53876b39f13bd232062b4557a6cc1 verified in RAM; all owned cleanup true. Thus there is no evidence for weakening isolation. This control used Poolingfalse and a smaller avatar shape, unlike the failed full suite. Neither difference can be guessed away.

Next single diagnostic uses the exact conformance avatar shape under three explicit, independent caller session profiles: normal pooled reset, fresh sessions, and dedicated no-reset. Each uses the actual public constructor, one unique write, optional same-provider read and independent exact-ID row count. No failure triggers another profile on the same operation, no previous52suite is replayed, and none of these probes is storage acceptance. Shipping defaults remain unchanged until the causal difference is established. All data remain in one disposable owned CI engine; no shared/hosted operations or local runtime.
