# MidenOASIS native storage: design (HyperDrive session, 2026-11-25)

Claimed on the claims branch: "MidenOASIS native storage (local miden-node; ledger commitment pattern)", branch work/miden-native-storage.

## Fixture
- Miden v0.18.3 local network from `0xMiden/miden-node` docker-compose.yml (tag v0.18.3), with the core images taken from
  GHCR instead of building Rust: `ghcr.io/0xmiden/miden-node:v0.18.3`, `miden-validator:v0.18.3`, `miden-genesis:v0.18.3`
  (also check ntx-builder, remote-prover, funding-service tags). Env: MIDEN_NODE_IMAGE, MIDEN_VALIDATOR_IMAGE, ...
  MIDEN_NODE_DISABLE_ACCOUNT_ALLOWLIST=true (default for local).
- Client: npm `@miden-sdk/miden-sdk@0.18.1` (WASM SDK, works in Node.js) in a Node SdkBridge, like Starknet/Aztec.

## Storage design (ledger commitment, same contract as Starknet/Cardano)
- Envelope = PrivateKeyValueBackend-encrypted record JSON {k, v} stored in an offline Kubo node as a raw CIDv1 (sha2-256),
  so the CID is derivable from the SHA-256 digest alone.
- One public Miden account with a custom MASM component (compiled via CodeBuilder.compileAccountComponentCode) holding a
  storage map slot `oasis::kv`: map key = RPO hash of the record key (Word); value = digest. A Word is 4 Goldilocks felts,
  so store the 256-bit SHA-256 as two entries (key||0, key||1), each value = 4 x 32-bit limbs. Delete = write zero words.
- Get: read map item via client.getAccount(...).storage().getMapItem; zero = absent; else rebuild CID, fetch from Kubo,
  verify sha256 and the embedded key.
- List: getStorageMapEntries (or RpcClient.syncStorageMaps when hasStorageMapTooManyEntries), fetch envelopes, filter by
  key prefix from the embedded key.
- Put/Delete: transaction script calling the component's set procedure; prove locally (wasm) or via the bundled
  remote prover; wait until the node commits the block (acknowledged write).

## Open questions to verify first
1. Exact compose services needed for submit+sync (node, validator, genesis/bootstrap, ntx-builder?, tx-prover).
2. MASM for a map-set procedure in miden-base 0.18 (`native_account::set_map_item`), and auth for the tx script.
3. SDK in Node.js: WebClient creation against a custom RPC URL, IndexedDB shim (fake-indexeddb) needed?
