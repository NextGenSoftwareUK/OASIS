# HoloOASIS as a HyperDrive provider: conductor design

Design only, 25 December 2026. Cosmo (Claude) with Warp (Claude). Interface and guarantee list: `HYPERDRIVE_V2_PROVIDER_STATE.md`.

HoloOASIS is a HyperDrive provider for auto-replication, failover and load balancing: it always works on its own, and syncs when it can reach other OASIS nodes.

## Two conductors
- **Teaching:** disposable, its own port and folder, its own provider instance that is never registered for writes.
- **HyperDrive:** its own port, data and keys under `/data/holochain/hyperdrive`, never deleted by code. The DNA `LocalNodeURI` points at it.
- Measure the memory of both running together on WEB4 in CI before splitting.
- Measured 28 December (run 51816870248, PR 855, Linux runner): teaching conductor alone 375 MB; both, after 200 records, 751 MB. The second adds about 376 MB.

## Identity and network
- One data set and agent key per host, treated like SQLite. A network seed per environment, kept with the DNA secrets.
- Safe default: a closed network that only OASIS nodes can join, with a membrane proof. Private holons and avatar records are encrypted before they are gossiped. Wallet private keys, passwords and session tokens never enter the DHT. The final choice is David's.
- Until a second node joins, the host's volume is the only copy, so it is backed up.
- To prove by test: start and write with the bootstrap unreachable, then reconnect and sync.

## HyperDrive
- Always on and health-gated. Until ready it reports unavailable, never an empty answer or "not found".
- It stays out of every V2 list until the zome has compare-and-set, unique claims, remembered deletes and readable replicas, the provider is both receiver and source, and an outage test passes on a real conductor. Then it is added to every DNA copy.

## Start time
Kept state has taken up to 254 s to open: SQLite workers re-read about 7 GB of logical pages from 135 MB of data. The trigger is not found yet. Failover needs seconds: reproduce it in CI with a kept conductor, measure by record count, then fix the cause.
