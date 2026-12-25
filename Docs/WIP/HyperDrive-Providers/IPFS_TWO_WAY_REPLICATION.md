# IPFS two-way replication: can IPFSOASIS provide it? (source read only; nothing built or run)

Sources: [IPNS] https://docs.ipfs.tech/concepts/ipns/ · [SPEC] https://specs.ipfs.tech/ipns/ipns-record/ · [PERSIST] https://docs.ipfs.tech/concepts/persistence/ · [RPC] https://docs.ipfs.tech/reference/kubo/rpc/

## Changed on 25 December 2026 (work/warp-two-way-providers)
- The catalogue is paged (a hash tree of encrypted blocks under one root), so the 4 MiB cap on the whole catalogue is gone and a save writes only changed pages. Single-block catalogues are read and upgraded on their next save. This covers the first two limits below; every operation still loads the whole catalogue, from a page cache after the first read, and nothing is pruned.
- **IPFS limit: one writer host per store.** The root records its owner and another writer is refused; takeover is an explicit setting. IPFS has no lock or compare-and-swap, so two hosts continuing from separate copies of an older root cannot detect each other ([Kubo RPC](https://docs.ipfs.tech/reference/kubo/rpc/)). See [IPFS host configuration](../../Devs/IPFS_CQL_HOST_CONFIGURATION.md).
- Not done: caught-up mark and refill. Build list items 1 (without pruning) and 2 (without refusing activation when there is no pointer path) are done.

The sections below describe the state before this change.

## Exists today
- Committed-replica receiver (IPFSOASIS.Replica.cs): bound apply, heads, receipts, lineage checks. Outbox source (IPFSOASIS.Outbox.cs): atomic enrol, claim/lease/finish, route and operation inventory.
- State is one encrypted catalogue blob; its root CID is kept in the DNA and an optional local pointer file (CatalogueRootPointerPath).
- Writers serialise on a process semaphore plus a FileShare.None lock file beside the DNA.

## Missing compared with MongoDB / SQLite
- IHolonReplicaCaughtUpStore; IHolonReplicationUnfinishedRecords (refill throws without the copy's queue).
- IHolonReplicaRecordListing and IHolonReplicaRefillTarget/Session (initialize + refresh).
- IBoundCommittedHolonReplicaInitializationRecoveryStorageProvider (copy-back, first copy).
- Source side: IHolonReplicationDestinationCatalogue/Lifecycle (Mongo; SQLite has Catalogue/Approver), ObligationReader, LineageInventory, PayloadAudit.
- IHolonReplicaRefillSource is Mongo only (SQLite does not implement it either).

## Part by part
| Need | Verdict |
|---|---|
| Atomic compare-and-set | Yes on ONE host only: check and publish the whole catalogue under gate + file lock. Kubo itself documents no CAS, lock or transaction [RPC]. |
| Unique claims | Same: a key in the locked catalogue. Not across hosts, not from Kubo. |
| List all records | Yes: every catalogue row. Sort by Guid, page after cursor. It is the catalogue's list, not the node's blocks. |
| Unfinished records / mark / refill state | Yes on one host: catalogue fields, published in the same root as the data (atomic by construction). |
| Pointer across restarts | Yes, only if the pointer file or DNA is on a persistent volume, and the Kubo repo too. Pins protect blocks from GC; unpinned data can be removed [PERSIST]. |
| Pointer across nodes | No, not with a safe write. Pointer file and lock are local. IPNS: the SPEC defines no conflict handling or locking for concurrent publishers [SPEC]; a custom sequence must only be higher than the current one, not a CAS [RPC]; resolution trades consistency for availability and DHT records expire after 48 h [IPNS]. |
| Deletion | Logical only: tombstone or removal from the catalogue. Old blobs, old catalogue roots and receipts remain. pin/rm and block/rm act on the local node [RPC]; copies on other nodes cannot be recalled ([PERSIST] makes persistence depend on who holds/pins; that they cannot be recalled is inference). Erasure means destroying the encryption key. |

## Limits that will bite (from the code)
- Catalogue is capped at 4 MiB (CqlMaximumEnvelopeBytes). replicaHeads holds a full snapshot per record, and receipts and completed deliveries are never pruned. Writes eventually fail; refill makes this happen sooner.
- Every operation reads, decrypts and rewrites the whole catalogue (O(n) per write, refill O(n²) over a run).
- Hard delete keeps the snapshot in replicaHeads, so content is still listed in the current catalogue.
- A lost or stale pointer silently rolls back data, marks, claims and receipts together.

## Build list (in order)
1. Scale first: move heads, receipts, deliveries and record index into sharded or linked encrypted blocks referenced by the single root; prune completed deliveries and old receipts under the existing retention rules (check what duplicate detection needs).
2. State in code and docs: IPFS store = one writer host per catalogue; pointer and Kubo repo on persistent storage. Refuse activation as a replica without CatalogueRootPointerPath. No IPNS failover. Multi-host needs an external CAS pointer, which would be a new design and David's decision.
3. IHolonReplicationUnfinishedRecords on CatalogueOutbox (one snapshot, bounded, IsComplete).
4. IHolonReplicaCaughtUpStore: mark + unfinished list in the catalogue, under gate + lease, target binding checked, older never replaces newer.
5. IHolonReplicaRecordListing over holon rows (include soft-deleted).
6. Initialization-recovery receiver (first copy of a record at version > 1, never replacing).
7. IHolonReplicaRefillTarget/Session: LoadHolonAsync (no children), InitializeAsync, RefreshAsync (only at replacesVersionId and with no unfinished own change, checked in the same locked publish).
8. Make unwritten "non-queued" writes (plain Save/Delete) visible to refill completeness, as Mongo's run clearing does.
9. Source side, only if IPFS is to be the main store being copied from or must approve files: destination catalogue + lifecycle, IHolonReplicaRefillSource, obligation reader, lineage inventory, payload audit.
10. Real tests on a real Kubo in CI: unit, integration (restart, two processes contending, >4 MiB of records, delete during refill) and harness.
11. Unpin superseded blobs/roots (after a retention window) if storage growth or erasure matters.
