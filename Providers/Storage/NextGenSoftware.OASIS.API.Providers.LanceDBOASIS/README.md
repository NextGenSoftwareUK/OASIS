# LanceDB OASIS provider

The provider uses the shared OASIS key/value storage implementation for avatars, avatar details, holon graphs, indexes, versions, import/export and saved/read acknowledgement flags. Its physical table is **oasis_records_v2**, with exactly two non-null UTF8 columns: **key** and **value**. No dummy embedding/vector is written.

## Embedded database

Install Node22or newer and the locked SDK dependencies in the published LanceDbSdkBridge directory:

```sh
sh LanceDbSdkBridge/install-sdk.sh /absolute/publish/LanceDbSdkBridge
```

```csharp
using var provider = new LanceDBOASIS(Path.GetFullPath("persistent/lancedb"));
var active = await provider.ActivateProviderAsync();
if (active.IsError) throw new InvalidOperationException(active.Message);
```

The official @lancedb/lancedb0.41.0SDK owns the actual Lance dataset. The explicitly selected directory must persist across application restarts. Activation creates the named table only if absent, validates its key/value schema and never overwrites an existing table. Reads select the current committed table state. Deactivation/disposal closes the owned worker; it never deletes the database.

The worker and package lock are copied into build/publish output and NuGet content. Docker installs the locked SDK only when the publish graph includes the provider assembly. Missing SDK assets/native exports fail explicitly; no substitute backend or runtime dependency download is used.

## Managed cloud

The existing constructor shapes remain available:

```csharp
using var provider = new LanceDBOASIS(baseUrl, apiKey, project);
// A caller-supplied dedicated HttpClient remains caller-owned.
```

Supply secrets through the host's protected configuration. Provision oasis_records_v2 explicitly, with key/value UTF8 fields marked non-null. Managed activation only describes and validates this table. It never creates, replaces or implicitly migrates cloud data. Existing oasis_avatars, oasis_avatar_details and oasis_holons tables are untouched; moving legacy data into the new storage contract requires a separately reviewed migration. Cloud Arrow reads and mutation receipts remain bounded and validated.

The embedded SDK and cloud HTTP transport share the same storage semantics and codec. Transport selection is explicit in the constructor; failures never switch transports.

## Query and acceptance boundaries

Content CQL (Name and Description equality, inequality, contains, starts-with and ends-with; MetaData text, whole-number and true/false comparisons; NOT, AND, OR and paging) is filtered by LanceDB over the authorized identities (at most100). Each current holon record has a content row, key `~cql1/` + record key, in the same table and written in the same commit; the table schema is unchanged. A record saved before this, changed by an older writer, or whose content exceeds128KiB makes a content query fail with CQL_CONTENT_INDEX_INCOMPLETE until it is saved again; identity queries are unaffected. Result ordering, child graphs and history are refused. See [LanceDB filtering](https://docs.lancedb.com/search/filtering).

CQL retains bounded admitted current-record identity selection, read-authority checks, complete-page byte/row budgets and cancellation. It uses the same native keys and OASIS codec as ordinary storage. It publishes no partial page after a failure. Historical CQL selection remains outside that query contract.

The embedded constructor passes26sync+26async native storage checks and two persisted provider-key/fresh-instance modes in CI46230679032. Both native cases passed; obsolete unconfigured cloud examples made the enclosing job red and have been removed. Green focused CI46231538878 verifies derived Holon fields/type/exact decimals through a fresh real SDK instance,14write-ownership controls and owned cleanup. Accepted baseline checks were retained without replay. Managed-account/provisioning/legacy-data migration remain separate; controlled HTTP checks are not cloud acceptance. The scoped programme baseline is130/163.

No OASIS DNA default/deployed setting changed in this implementation. The embedded constructor takes its persistent directory explicitly. Keep caller permissions, retained data, signing keys and package/runtime/platform qualification separate from the core-storage suite.
