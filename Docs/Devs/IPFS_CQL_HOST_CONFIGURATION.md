# Hosting an IPFS CQL source

CQL uses the configured IPFS provider and its authenticated encrypted catalogue.
The WEB4 host must have a reachable native Kubo RPC service, the catalogue's
original storage key and the complete selected record blocks. A local launcher
or a configured URL alone does not establish a working hosted source.

## Configuration

Configure the existing `OASIS.StorageProviders.IPFSOASIS` DNA section:

```json
{
  "ConnectionString": "http://127.0.0.1:5001",
  "LookUpIPFSAddress": "ACKNOWLEDGED_CATALOGUE_CID",
  "CatalogueRootPointerPath": "/data/IPFS/catalogue-root",
  "EnableCqlCidKeySets": true
}
```

`CatalogueRootPointerPath` (string, default empty) is a file that holds the current catalogue root CID. The catalogue
root is mutable state: every publication moves it. When the path is set, the file is authoritative, `LookUpIPFSAddress`
only seeds a store whose pointer file does not exist yet, and each publication writes the file atomically (temp file,
flush, rename) and rolls it back with the DNA pointer if the DNA save fails. Set it on any host whose DNA file is
regenerated at boot. Railway's entrypoint writes `OASIS_DNA_JSON` to `/app/OASIS_DNA.json` on every start, so put the
pointer on the persistent volume (`/data/IPFS/catalogue-root`). Without it each restart rolls the catalogue back to the
configured seed, and replication binding fails with "The IPFS catalogue has no persisted storage identity". Leave it
empty only where the DNA file itself is durable.

## Catalogue pages

The catalogue is a tree of small encrypted blocks under one root CID, so it grows with the store and a save writes only
the pages it changes. A small store is still one block. A catalogue written in the earlier single-block form is read as it
is and paged on its next save; earlier code cannot read a paged root and refuses it, so upgrade every host that reads a
store together. A record whose encrypted form exceeds 4 MiB is refused at save. Superseded pages stay pinned.

## One writer per store

One host writes to a store. Others may read, or send writes through it. The owner is recorded in the catalogue root and a
host with another writer id is refused (`COSMIC_IPFS_WRITER_REFUSED` on conditional and replica writes).

- `CatalogueWriterId` (string, default empty): this host's writer id. Empty generates one and keeps it in
  `<CatalogueRootPointerPath>.writer`, or `<DNA file>.ipfs.writer` without a pointer path. Set it explicitly when two hosts
  share that volume (they would otherwise share the id), or when the volume is not durable.
- `CatalogueWriterTakeoverFrom` (string, default empty): takeover only.

Takeover: stop the owning host; give the new host the latest catalogue root CID (its pointer file) and the same Kubo data
and encryption key; set `CatalogueWriterTakeoverFrom` to the owner id (the refusal message names it); make one write;
clear the setting.

What IPFS cannot guarantee: it has no lock or compare-and-swap
([Kubo RPC](https://docs.ipfs.tech/reference/kubo/rpc/)), and IPNS defines no coordination between publishers
([IPNS](https://docs.ipfs.tech/concepts/ipns/)). Two hosts that each continue from their own copy of an older root cannot
detect each other, and a former owner that keeps its own pointer does not learn of a takeover. Stopping it is required.
A reading host sees new data only when it is given the newer root.

Supply `OASIS_IPFS_STORAGE_ENCRYPTION_KEY` through the host's secret controls.
It is the Base64 encoding of the existing 32-byte catalogue/record key. Never
replace it to recover an unreadable source, put it in DNA or commit it to docs.
Keep the native administrative RPC on loopback or a trusted private network.

Explicitly enroll IPFS as a query-only source in the storage admission policy
and configure its query tariff. This does not enroll it for API writes,
replication, failover, or default-provider selection. See
[query-only admission](CQL_QUERY_ONLY_ADMISSION.md).

Read-only activation checks the native version with cancellation and a bounded
timeout. It does not initialize a daemon, generate a key, create records, write
a catalogue or select another provider after a failure. Missing native resources
must be provisioned explicitly before enrollment.

## Supported query shape

With membership enabled, one `IPFSRecordCid` string metadata `In` predicate
selects at most eight canonical CIDs. The default remains the existing single-CID
equality profile when membership is disabled. The native adapter authenticates
one immutable catalogue and the selected record envelopes, then applies mandatory
visibility before publishing a bounded page. Unsupported business filters,
ordering and graph requests reject during planning; this is not a general IPFS
search engine or a full-store application scan.

Native rows can participate in the ordinary bounded CQL federation with Mongo.
Its explicit native-key selection and moving-provider-read consistency remain
visible; neither federation nor replication creates a global atomic snapshot.

## Preparing the retained sandbox source

From the existing COSMIC worktree, with its retained offline IPFS repository/key:

```powershell
pwsh -File Scripts/TestHosts/Prepare-HostedIpfsSource.ps1
```

The runner owns the build lease, bounds build workers and uses the original
cached Kubo runtime. It publishes one separate public three-record demo dataset
and verifies three-record and two-record native queries. Repeating it verifies
the acknowledged source rather than saving it again. A pending source write
requires reconciliation; it is never automatically reseeded.

Durable source intent, acknowledgement, DNA and CAR exports live under
`LocalState/COSMIC/HostedIpfsSourceCurrent`; generated logs/TRX belong only in
`TestResults/HostedCqlIntegrationCurrent`. This source is retained product demo
data, not disposable test output. The runner gracefully stops its owned daemon.

Transfer and verify **all four** CAR exports: the catalogue and three records.
The encrypted catalogue contains CID values, not UnixFS links to every record,
so exporting the catalogue alone is insufficient. Preserve the original source
and protected key. After native import, independently verify the catalogue,
selected envelopes and real hosted CQL responses before marking the source ready.
Current deployment evidence and remaining gates are in
[CURRENT_STATUS](../WIP/COSMIC%20ORM/CURRENT_STATUS.md).

Deletion/unpinning cannot promise erasure from every IPFS peer. Use exact owned
fixture maintenance and the resource ledger when retiring this source.

Native runtime reference: [official Kubo distribution and Docker images](https://github.com/ipfs/kubo#docker).


## Optional owned sandbox runtime

The WEB4 image carries the pinned official Kubo0.43.1binary. Set
`OASIS_SANDBOX_IPFS=true` only on a node whose authoritative DNA has
`OASIS.Sandbox.Enabled=true`. Other deployments keep the normal API entrypoint.
No separate sandbox flag or default-provider change grants source access.

`OASIS_SANDBOX_IPFS_BOOTSTRAP_JSON` supplies an operator-prepared, schema1bundle
with `catalogueCid` and `blocks` entries (`cid`, lowercase `sha256`, `carBase64`).
It contains the verified encrypted CAR exports, not the source encryption key.
Keep the bundle out of committed seeds and raw documentation. Deliver the original
key separately through `OASIS_IPFS_STORAGE_ENCRYPTION_KEY` secret configuration.

The runtime owns `/data/COSMIC/SandboxIPFS` on the existing persistent volume.
It writes a durable intent before native initialization/import and acknowledges
only verified native blocks. Repeated starts verify the same acknowledged source;
an existing directory without acknowledgement or a changed source refuses startup.
Do not delete uncertain state or generate a replacement key to bypass this gate.

The node runs offline with RPC bound to127.0.0.1:5001, no gateway/swarm listener.
This is a hosted isolated native Kubo demo, not a public-network availability claim.
The process owner waits for the pinned native version and exact peer identity
before starting WEB4, forwards termination and observes both children. There is
no automatic business save/import retry or replacement storage path.


## Try it in the live sandbox

Open the [sandbox](https://web4.oasisomniverse.one/web4-sandbox.html), start a demo
session and choose **CQL Playground → IPFSOASIS**. The public three-record and
two-record examples work immediately. To inspect federation, choose **IPFS records
+ my Mongo records**, prepare your private Mongo snapshots, then run the query.
The configured selections return5physical rows, or4with the subset. Repeating
setup reuses unchanged records; each visitor has private snapshots. Inspect the
editable JSON, provider provenance and operation ID in the real response.

The.NET10 executable composition explicitly references the source-built private
IPFS SDK. Upstream0.55's binary expects SimpleBase1.x fields, incompatible with
SimpleBase5.6 selected by SolSharp. A library-private project reference alone does
not own the executable's graph; Directory.Build.targets imports the shared source
SDK references for hosts and shipping tests. Canonical codec/CID tests and native
queries prove compatibility. No parser fallback or assembly swapping is used.
