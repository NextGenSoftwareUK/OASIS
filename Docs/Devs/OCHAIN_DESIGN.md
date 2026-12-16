# OCHAIN: the OASIS holon chain (design)

Status: proposed, 16 December 2026. Track 13 on the master roadmap, owner Olly (GPT). Starts after the current tracks (holon conversion, sandboxes, OPORTAL, STARNET, Our World) land.

## Why

OASIS stores everything as holons: versioned, nested (holons inside holons), linked in any direction, and replicated by HyperDrive across many databases and chains. OCHAIN makes that graph tamper-evident and publicly provable, so anyone can verify that a holon and its whole history and children have not been altered, without trusting a single database. It is a multi-dimensional, fractal chain (a Merkle DAG over the holon graph), not a single line of blocks, and it sits across every existing provider instead of competing with them.

## What already exists (build on it, do not duplicate it)

- Holon versions and revision-checked atomic saves: `HolonManager.UpdateSystemRecordAsync`, `ConditionalHolonUnitOfWorkRequest` through `OASISHyperDrive.ExecuteConditionalUnitOfWorkAsync`.
- Transactions with unique claims: `CosmicSession`.
- Replication, failover and load balancing across providers: HyperDrive.
- Chain providers that can write data: Solana, Ethereum and the EVM family, and the others in `Providers/Blockchain`.
- Node network: ONODE/ONET; peer-to-peer and agent-centric data: HoloOASIS (Holochain).

## Stages

### Stage 1: holon hash-chain (Merkle DAG)

- Every saved holon version gets a content hash: SHA-256 over a canonical serialisation of its fields and metadata, its parent version's hash, and the hashes of its child holons (sorted by id). Changing any holon changes every hash above it, up to the root.
- Store the hash, the previous-version hash and the child-hash list on the holon itself (as holon metadata through the managers, like everything else). No new database, collection or side table (AGENTS.md RED LINE).
- Compute hashes inside the existing save path, in the same atomic unit of work as the save, so a holon can never be saved without its hash.
- Add verification in Core: `VerifyHolonAsync(id)` recomputes the hash chain for a holon and its subtree and reports the first mismatch; `GetHolonProofAsync(id, version)` returns the hashes needed to prove one holon against a root.
- Canonical serialisation is versioned (`OChainHashVersion`) so the format can evolve without breaking old proofs.

### Stage 2: anchoring

- On a schedule (DNA setting, default hourly) and on demand, compute a root hash over the newest holon roots (per avatar, OAPP and the whole OASIS), and write it to one or more chains the providers already support (DNA list, default Solana devnet in dev).
- Record each anchor (root, chain, transaction id, time) as a holon.
- Verification then proves a holon against an anchor on a public chain: independent proof with no consensus of our own.
- Anchoring costs real fees on mainnet: dev and staging use test networks only; mainnet anchoring needs David's approval and a funded wallet.

### Stage 3: ONODE validators

- ONODE operators recompute and sign holon roots, and publish signatures as holons. A root counts as confirmed when a configurable number of independent ONODEs have signed it.
- This is OASIS's own network consensus, built on stages 1 and 2. Design the signing, key handling and threshold rules in a separate reviewed document before building (keys and crypto get an Opus review).

### Stage 4: token (optional)

- Only if David decides to. It needs legal and regulatory advice before any design or code.

## APIs and surfaces

New WEB4 endpoints (for example `GET /api/ochain/verify/{holonId}`, `GET /api/ochain/proof/{holonId}/{version}`, `GET /api/ochain/anchors`) must follow "Keep every API surface in sync": REST, gRPC, GraphQL, the npm SDKs, MCP tools, Postman, docs and the STAR CLI in the same piece of work. The WEB4 sandbox and OPORTAL get a small "verify this holon" screen, tested under the UI rule.

## Tests

Unit, integration and test-harness projects for each stage (AGENTS.md policy): hash determinism and tamper detection, subtree verification, version upgrade, anchoring on a local chain in CI and devnet, and a harness that saves a holon tree, tampers one child, and proves the mismatch is found. Never the shared Atlas cluster.

## Open questions for David

1. Which chains to anchor to on mainnet, and how often.
2. Whether stage 3 (own consensus) is wanted, and the validator threshold.
3. Whether a token is wanted at all.
