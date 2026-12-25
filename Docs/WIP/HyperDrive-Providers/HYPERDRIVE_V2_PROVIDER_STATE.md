> 25 December 2026, Warp (Claude). Read from the repository only; no deployed configuration was read.

# Legacy HyperDrive providers against V2 (branch work/warp-two-way)

## Sources and differences
- Files: every tracked OASIS_DNA*.json incl. submodules (26; OASIS_DNA_SYSTEM.json did not parse as JSON, excluded).
- Legacy keys: `OASIS.StorageProviders.` `AutoReplicationProviders` (R), `AutoFailOverProviders` (F), `AutoLoadBalanceProviders` (L).
- V2 keys: `OASIS.OASISHyperDriveConfig.` `AutoReplicationProviders`, `AutoFailoverProviders`, `LoadBalancingProviders`.
- **All three V2 lists are `[]` in every copy that has them**, so every provider below is missing from all three.
- Reference lists: API.DNA `Default/OASIS_DNA.json` and `OASIS_DNA.Development.json`. PolygonOASIS and RootstockOASIS are in R and L only.
- Copy differences: Pinata is absent from the STARDNA `DNA/Default` and OAPP Console NuGet template lists. The Native EndPoint,
  Core `OASIS_DNA_Override`, COSMOS, IPFS and Pinata harness copies hold shorter lists (subsets of the table).
- `HyperDriveMode` is `Legacy` everywhere except the STARDNA Default and NuGet template (`OASISHyperDrive2`). Those two have
  empty V2 lists with the V2 features enabled; `ApplyHyperDriveConfiguration` rejects that (ProviderManager.RuntimePolicy.cs). Not run.
- Not a DNA copy: the code default in OASISHyperDriveConfigManager.cs has V2 lists (failover Mongo, SQLite; replication Ethereum,
  IPFS; balancing all four). `ProviderConfigs` in the DNA names those four only.

## The nine receivers (`IBoundCommittedHolonReplicaStorageProvider`)
MongoDB, SQLite, Neo4j, SQL Server, Oracle, DynamoDB (AWSOASIS inherits it), Google Cloud, Supabase, IPFS.
All nine also implement `IBoundHolonReplicationOutboxSource` (durable source). Five of them are in no Legacy list:
SQL Server, Oracle, DynamoDB, Google Cloud, Supabase.

## Table (R/F/L = Legacy lists; V2 column: lists lacking)
"Outage test" = stop-the-main-store test in OutageReplicationTests.cs (replication-outage.yml).

| Provider | Legacy | V2 lacks | Receiver | Durable source | Outage test | Still needs |
|---|---|---|---|---|---|---|
| MongoDBOASIS | R F L | all 3 | yes | yes | yes | V2 list entries |
| SQLLiteDBOASIS | R F L | all 3 | yes | yes | yes | V2 list entries |
| Neo4jOASIS | R F L | all 3 | yes | yes | no | outage test; no caught-up store; V2 entries |
| IPFSOASIS | R F L | all 3 | yes | yes | no | outage test; no caught-up store; V2 entries |
| HoloOASIS | R F L | all 3 | no | no | no | receiver, outbox source, zome support, test (holo.md) |
| ArbitrumOASIS | R F L | all 3 | no | no | no | legacy-only class: V2 implementation, then receiver, source, test |
| PolygonOASIS | R L | all 3 | no | no | no | receiver, source, test |
| RootstockOASIS | R L | all 3 | no | no | no | receiver, source, test |
| LocalFileOASIS | R F L | all 3 | no | no | no | receiver, source, test |
| PinataOASIS | R F L | all 3 | no | no | no | receiver, source, test |
| SOLANAOASIS (`SolanaOASIS`) | R F L | all 3 | no | no | no | receiver, source, test |
| TelosOASIS | R F L | all 3 | no | no | no | receiver, source, test |
| EOSIOOASIS | R F L | all 3 | no | no | no | receiver, source, test |
| EthereumOASIS | R F L | all 3 | no | no | no | receiver, source, test |
| ThreeFoldOASIS | R F L | all 3 | no | no | no | receiver, source, test |

## How checked
- "no" for receiver/source: no reference to the replica, outbox-source or atomic-replication interfaces in that provider's folder.
- Caught-up store (`IHolonReplicaCaughtUpStore`, needed to serve from a copy in an outage): MongoDB and SQLite only.
- Refill: MongoDB is the only refill source, SQLite the only refill target.
- Not checked: whether each receiver passes against its real engine today; whether the names parse in V2 for every provider;
  outage behaviour of any pair other than MongoDB with SQLite; deployed configuration.

# Plan: HoloOASIS straight after stage 1 (two-way replication, MongoDB and SQLite)

## Steps
1. Conductor side (below): guarantees in the zome, data kept across restarts, offline and online behaviour.
2. Receiver: HoloOASIS applies committed holon replicas (upsert and delete) as holons its normal loads return.
3. Source: a save or delete and its queue entry commit together; delivery is leased and survives a restart.
4. Outage test against a real conductor on GitHub Actions: add Holo to OutageReplicationTests. Stop MongoDB mid-run; saves and
   deletes land on HoloOASIS; restart MongoDB; deliver; both stores equal (ids, versions, content, deletions). Also restart
   the conductor with entries queued. Note: today's Holo jobs run on windows-latest, the outage job on ubuntu (Docker MongoDB),
   so either run the conductor on ubuntu or MongoDB natively on Windows.
5. Add HoloOASIS to the V2 lists in every DNA copy once 4 passes. All data is holons: queue entries, claims, receipts included.

Open decision: `HolonReplicationRoutes.IsPerHostStore` is SQLite only. If each host has its own conductor data, Holo needs the
same per-host treatment (destination set, refill); if hosts share one DHT, define one stable identity and one queue owner.

## Interfaces (paths under `OASIS Architecture/NextGenSoftware.OASIS.API.Core/Interfaces/Providers/` unless shown)
| Interface (file = name.cs) | Members | Holo today |
|---|---|---|
| ICosmicStorageIdentityProvider | CaptureStorageIdentityAsync | none |
| ICommittedHolonReplicaStorageProvider, IBound... | Apply[Bound]CommittedHolonReplica[Async] | none |
| ICommittedHolonReplicaReceiptStorageProvider | ReadCommittedHolonReplicaReceiptAsync | none |
| ICommittedHolonReplicaInitialization[Recovery]StorageProvider | InitializeCommittedHolonReplica[Async], ReadReplicaInitializationOutcomeAsync | none |
| IHolonReplicaHeadAuditStorageProvider | ReadHolonReplicaHeadsAsync | none |
| IAtomicHolonReplicationStorageProvider, IBound... | ExecuteReplicatingHolonWrite[Async] | none |
| IConditionalHolonStorageProvider | ExecuteConditionalHolonWrite[Async] | none |
| IHolonWritePreparationStorageProvider | ClaimHolonWritePreparation[Async] and its other members | none |
| IHolonReplicationOutboxSource, IBound... | GetHolonReplicationOutbox, GetBoundHolonReplicationOutbox | none |
| IHolonReplicationOutbox | ClaimNextAsync, RenewAsync, FinishAsync | none |
| IHolonReplicationRecoveryOutbox (+ Readiness, same file) | FinishWithRecoveryAsync, InspectAsync, PeekNextAsync | none |
| IHolonReplicationRouteInventoryOutbox | ReadRouteHeadsAsync (plus the operation/lineage inventory interfaces SQLite adds) | none |
| IHolonReplicationDestinationCatalogue (+ Approver, SetCatalogue, Lifecycle) | ReadDestinationBinding(s)Async, ApproveDestinationsAsync, RenewDestinationAsync | none |
| IHolonReplicaCaughtUpStore (+ IHolonReplicationUnfinishedRecords) | ConfirmCaughtUpAsync, ReadCaughtUpMarkAsync, ReadUnfinishedRecordsAsync | none |
| `Providers/Shared/...KeyValueStorage/HolonReplicaRefill.cs` (only if per host) | IHolonReplicaRecordListing, RefillSource, RefillTarget, RefillSession | none |

## Guarantees needed from the zome and conductor (as SQLite and MongoDB provide)
| Guarantee | Today (`OASIS-Holochain-hApp` 9204b3f, coordinator zome) |
|---|---|
| Atomic compare-and-set on holon version/revision; a stale write changes nothing | `update_holon` takes a previous action hash and links it; no expected-version check |
| Unique claim: one owner per key or operation, also under concurrent calls | operation index looked up before create; concurrent-call behaviour not tested here |
| Record change and queue entry commit together or not at all | no queue entry type |
| Same operation replayed returns the original receipt; different content under one id is refused | replay returns the original; content is not compared |
| Order per record by version; an older delivery never overwrites a newer one | `get_latest_hyperdrive_entity` picks by link timestamp |
| Deletion is remembered, so a late or unseen delete or save cannot revive a record | delete is a logged mutation (kind 1); not applied to Holon entries |
| Applied replicas are readable as holons | stored as `HyperDriveMutation` entries, a separate type from `Holon` |
| Delivery leases with a fencing token and expiry; attempts and next-attempt time persisted | none |
| Stable storage identity across restart and reinstall of the app, new identity for new data | not found in HoloOASIS; `network_seed` is unset in workdir/dna.yaml |
| Data and agent keys kept across conductor restarts; offline writes durable, synced when online | not checked |
| Lease and queue state churn kept bounded (the source chain is append-only) | no design yet |

## What HoloOASIS has today
- `HoloOASIS.HyperDriveReplication.cs`: `ReplicationTargetId` and `ApplyReplicatedMutationAsync` calling `apply_hyperdrive_mutation`
  with a receipt check. That is the hosted-sync path, not the committed-holon replica interfaces above.
- `DeleteHolon[Async]` by id and provider key (HoloOASIS.AvatarDetail.cs); conductor-backed CI (holo-desktop-provider-build.yml).
- The bundled `oasis.happ` was built from commit 7e7051bc (build-manifest.json); differences from 9204b3f not checked.
