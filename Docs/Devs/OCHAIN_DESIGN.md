# OCHAIN: the OASIS holon chain (design)

Status: proposed, 16 December 2026. Track 13 on the master roadmap, owner Olly (GPT). Starts after the current tracks (holon conversion, sandboxes, OPORTAL, STARNET, Our World) land.

## Why

OASIS stores everything as holons: versioned, nested (holons inside holons), linked in any direction, and replicated by HyperDrive across many databases and chains. OCHAIN makes that graph tamper-evident and publicly provable, so anyone can verify that a holon and its whole history and children have not been altered, without trusting a single database. It is a multi-dimensional, fractal chain (a Merkle DAG over the holon graph), not a single line of blocks, and it sits across every existing provider instead of competing with them.

## Value proposition

Every piece of data in OASIS can prove it has not been tampered with, including its full history and everything inside it, on any database or chain, with no extra work for developers.

- **Automatic:** developers save holons as normal and the proof comes for free; most tamper-proofing needs special code or a separate blockchain.
- **Works everywhere:** the proof holds whether the data lives in MongoDB, IPFS, Holochain or any other provider.
- **Fractal:** prove one small item, or a whole app or avatar, with one root.
- **Cheap:** anchor one root hash now and then, instead of putting every record on-chain and paying a fee for each.
- **A chain of chains:** each holon has its own version chain, its children's chains feed into it, and the roots are anchored across many public chains at once, using them as independent witnesses rather than competing with them.

Honest positioning: Merkle trees and anchoring services (for example OpenTimestamps) already exist. What is new is doing it automatically across every provider on the fractal holon model. Lead with that, not with a claim that hash chains are new.

## What makes it unique

Most tamper-proof systems only store and prove. OCHAIN on OASIS also replicates, heals and queries the proven data.

1. **Proven data that heals itself (HyperDrive):** HyperDrive copies each holon across many providers, and every copy carries its proof. If one database is hacked or corrupted, OASIS detects the bad copy by its broken seal, ignores it and repairs it from a good copy automatically. A normal blockchain only tells you something is wrong; OASIS fixes it.
2. **Queryable proven data (CQL):** blockchains are hard to query and usually need a separate indexer that loses the proof. With OCHAIN, SQL-like or plain-English CQL queries over any provider return verified results, each holon able to carry its proof.
3. **One proof across every chain and database:** the same holon keeps the same proof whether it is read from MongoDB, IPFS, Holochain, Solana or any other provider.
4. **Fractal proofs:** prove a single item, or an entire app, world or avatar, with one root, and query at any level of the tree with CQL.
5. **Zero effort for developers:** save and query as normal; integrity, replication and healing come built in.

In one line: data that is tamper-proof, self-healing across every database and blockchain, and fully queryable, all at once, automatically.

Build implications (stages 1-2): HyperDrive replica reads and repair must check the seal and treat a broken seal as a bad replica; CQL results gain an option to include each holon's proof.

## Use cases

- **Piper:** proof that records have not been altered (why holon sealing was built).
- **Audit and compliance:** health, finance and legal records with provable history.
- **Supply chain and provenance:** where a product came from, at every step.
- **Games and the metaverse (Our World, STARNET):** proof of ownership of items, quests and achievements across games.
- **NFTs and digital assets:** the asset's data, not just its token, is provably unchanged.
- **AI:** proof of which data an AI used or produced.
- **Identity and reputation:** avatar karma and history that cannot be quietly edited.
- **Science and research:** datasets with provable integrity.

## What already exists (build on it, do not duplicate it)

- **Holon sealing (built for Piper): the version chain already exists.** `Holons/HolonSealing.cs` seals each holon version (keyed, `IHolonSealPolicy`, `HolonSealKey`), every version stores `PreviousVersionSeal`, and `HolonSealVerification` reports intact, broken or partly sealed history and the latest seal. Stage 1 extends this; it does not replace or duplicate it.
- Holon versions and revision-checked atomic saves: `HolonManager.UpdateSystemRecordAsync`, `ConditionalHolonUnitOfWorkRequest` through `OASISHyperDrive.ExecuteConditionalUnitOfWorkAsync`.
- Transactions with unique claims: `CosmicSession`.
- Replication, failover and load balancing across providers: HyperDrive.
- Chain providers that can write data: Solana, Ethereum and the EVM family, and the others in `Providers/Blockchain`.
- Node network: ONODE/ONET; peer-to-peer and agent-centric data: HoloOASIS (Holochain).

## Stages

### Stage 1: holon hash-chain (Merkle DAG)

The per-version chain (each version sealed over its previous version's seal) already exists in holon sealing. Stage 1 adds what it lacks:

- **Children:** extend the seal input with the seals of the holon's child holons (sorted by id), so changing any child changes every seal above it up to the root. That turns the version chain into a Merkle DAG over the whole fractal holon graph.
- **Public verifiability:** today's seals are keyed (secret key), so only key holders can verify. Add an unkeyed SHA-256 content hash alongside the seal (or as a seal mode) so anyone can verify a proof against an anchor. Keep the keyed seal for its existing uses.
- **Always on for OCHAIN:** sealing is off by default (`ShouldSeal` returns false). OCHAIN needs a policy that covers the holons being anchored, configured in DNA.
- **Subtree verification and proofs:** extend `HolonSealVerification` to verify a holon's subtree and report the first mismatch; add `GetHolonProofAsync(id, version)` returning the hashes needed to prove one holon against a root.
- Everything stays holon metadata saved in the same atomic save, versioned (`OChainHashVersion`) so the format can evolve. No new database, collection or side table (AGENTS.md RED LINE).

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
