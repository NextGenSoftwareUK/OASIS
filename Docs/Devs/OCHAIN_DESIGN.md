# OCHAIN: the OASIS holon chain (design)

Status: stages 1 and 2 in progress on `work/ochain` since 23 December 2026. Track 13 on the master roadmap, owner Olly (Claude). First proposed 16 December 2026; revised 23 December 2026 (see "Settled design"). Stages 3 and 4 are not started and need David's decisions.

## Why

OASIS stores everything as holons: versioned, nested (holons inside holons), linked in any direction, and replicated by HyperDrive across many databases and chains. OCHAIN makes that graph tamper-evident and publicly provable, so anyone can verify that a holon and its whole history and children have not been altered, without trusting a single database. It is a multi-dimensional, fractal chain (a Merkle DAG over the holon graph), not a single line of blocks, and it sits across every existing provider instead of competing with them.

## Value proposition

Every piece of data in OASIS can be checked for tampering, including its stored history and everything inside it, with no extra work for developers. What a check proves, and what it cannot, is in "What each layer detects": `Verified` is only answered to someone who kept an earlier root or commitment outside the database.

- **Automatic:** developers save holons as normal and the proof comes for free; most tamper-proofing needs special code or a separate blockchain.
- **Works everywhere:** the proof of a holon as it is now holds whether the data lives in MongoDB, IPFS, Holochain or any other provider.
- **Fractal:** prove one small item, or a whole app or avatar, with one root.
- **Cheap:** anchor one root hash now and then, instead of putting every record on-chain and paying a fee for each.
- **A chain of chains:** each holon has its own version chain, its children's chains feed into it, and the roots are anchored across many public chains at once, using them as independent witnesses rather than competing with them.

Honest positioning: Merkle trees and anchoring services (for example OpenTimestamps) already exist. What is new is doing it automatically across every provider on the fractal holon model. Lead with that, not with a claim that hash chains are new.

## What makes it unique

Most tamper-proof systems only store and prove. OCHAIN on OASIS also replicates, heals and queries the proven data.

1. **Proven data that heals itself (HyperDrive):** HyperDrive copies each holon across many providers, and every copy carries its proof. If a copy is corrupted or carelessly edited, OASIS finds it by its broken stamp, ignores it and repairs it from a good copy when that copy provably follows on. Against someone who can write to a database and knows the format, the keyed seal or an anchor is needed (see "What each layer detects").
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
- **Identity and reputation:** avatar karma and history where a quiet edit can be found.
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

Content stamps on each covered save, subtree roots computed when asked for, subtree verification that reports the first mismatch, `GetHolonProofAsync(id, version)`, HyperDrive rejection and repair of a broken replica, and proofs in CQL results. The exact rules are in "Settled design" below.

### Stage 2: anchoring

Hourly and on-demand batches of changed holons, one 32-byte root per batch, written to one or more chains through the existing chain providers and recorded as a holon. Test networks only. Mainnet needs David's approval and a funded wallet.

### Stage 3: ONODE validators

- ONODE operators recompute and sign holon roots, and publish signatures as holons. A root counts as confirmed when a configurable number of independent ONODEs have signed it.
- This is OASIS's own network consensus, built on stages 1 and 2. Design the signing, key handling and threshold rules in a separate reviewed document before building (keys and crypto get an Opus review).

### Stage 4: token (optional)

- Only if David decides to. It needs legal and regulatory advice before any design or code.

## Settled design (23 December 2026)

The 16 December version put child seals inside the parent's seal in the same save. That is replaced: one child save would have rewritten every ancestor up to the root. The rules below are what stages 1 and 2 build.

### 1. A save writes only its own stamp

A covered save adds two metadata entries to the holon being saved, in the same write:

| Key | Content | Size |
|---|---|---|
| `oasis_ochain` | the stamp: `1.<seq>.<at>.<by>.<salt>.<prev>.<commitment>` | about 185 bytes |
| `oasis_ochain_window` | the UTC hour of the stamp, `yyyyMMddHH`, so the anchor job can find changed holons with an equality lookup | 10 bytes |

- `seq`: this holon's own sequence number, starting at 1. `at`: Unix milliseconds. `by`: the avatar that saved it. `salt`: 32 random bytes. `prev`: the previous stamp's commitment (32 zero bytes at the start). Binary values are base64url without padding.
- **No ancestor is touched.** Subtree roots are computed when someone verifies, asks for a proof, or anchors a subtree. They are not stored on the holons.

| Per save | Before | After, holon covered | After, holon not covered |
|---|---|---|---|
| Extra holons written | 0 | 0 | 0 |
| Extra writes | 0 | 0 (the 16 December design: one per ancestor) | 0 |
| Extra reads | 0 | 0 when the saved holon carries its stored stamp; 1 when it does not | 0 |
| Extra bytes | 0 | about 240, including key names | 0 |

These are design figures. The measured before and after numbers go in the work log once the benchmark has run in CI.

**Where the previous stamp comes from.** A loaded holon carries it. Saves made for an outside caller (`SaveHolonForCallerAsync`) already load the stored record for the ownership check, so the stored stamp replaces whatever the caller sent. In any other case, when an existing holon arrives without a stamp, Core reads the stored record once.

### 2. Which links are hashed

- **Containment is the primary parent only** (`ParentHolonId`). Each holon has one, so the hashed structure is a tree and each holon is counted once.
- **Every other link is hashed as a value, not followed:** `ParentHolonId2`, `ParentHolonId3`, `ParentHolonIds` and the celestial parent ids. Changing such a link changes the holon's own hash. Changing the holon at the other end does not.
- **Cycles:** a walk that meets a holon twice stops with `OCHAIN_CYCLE` and names the holon. It never returns a partial root as if it were complete.
- **Moved child:** its `ParentHolonId` changes, so its own hash changes and the roots of both the old and the new parent change when next computed. Older anchored proofs stay valid for the state they recorded.
- **Deleted child:** a soft-deleted child leaves the tree, so the parent's root changes. Earlier proofs still verify.
- **A deleted or current-only child** is not part of the root, but the check still reads it and compares its stamp, so marking a child like that in the database does not hide it. A mismatch is `Broken`; a current-only holon that still has a stamp is `Suspect`, because OASIS never stamps one. Children below it are not followed. MongoDB and SQLite return such children; other providers may leave deleted ones out. A child whose record was removed, or moved to another parent, can only be found by comparing with an earlier root.
- **Child without a stamp:** it is included as a node with a zero commitment, so adding or removing one changes the root, and the result is `Partial` with a count. Current-only holons (`oasis_revision_history` = `current-only`) are left out of the root, because they change constantly.
- **Versions from before OCHAIN was on:** they have no stamp and cannot be checked, so the result is `Partial` with a count, never `Verified`.
- **Limits:** a walk stops with a clear error above `MaxSubtreeHolons` (default 10,000). It never truncates.

### 3. What is hashed

The hash must be the same on every provider and after a JSON or BSON round trip. Many providers reassign `Version`, `VersionId`, `PreviousVersionId`, `CreatedDate` and `ModifiedDate` inside their own transaction, after Core has prepared the save. Those fields therefore cannot be in the hash. The stamp's own `seq`, `at`, `by` and `prev` do that job and are hashed.

**Covered:** `Id`, `Name`, `Description`, `HolonType` (by name), `CustomHolonType`, `CustomKey`, `IsPublic`, `CreatedByAvatarId`, all parent ids listed above, `DimensionLevel`, `SubDimensionLevel`, whether the holon is deleted, and all `MetaData` except the two OCHAIN keys and the `cosmic.type-concrete.route.v1` routing key, which providers add. Encrypted metadata is hashed as stored (the ciphertext), so checking needs no decryption key.

**Not covered, and reported that way:** the provider-owned fields above, the deletion date and `DeletedByAvatarId`, provider keys and provider metadata, `Nodes`, `GlobalHolonData`, cached child lists, and any typed property that is not stored in metadata.

**Deleted state.** `IsDeleted` is hashed only when the holon is deleted, so it changes nothing for other holons. Core stamps a delete, and a provider that marks the record itself inside its transaction stamps that change. The date is left out because providers choose it. Deleting a holon, or bringing one back, directly in a database is therefore a mismatch. PocketBase and ScyllaDB use a native delete flag and do not store a new stamp with it, so a deletion they made themselves is reported as a mismatch.

**`IsActive`** is stored by many providers as the metadata value `Active`, which is hashed. A check also compares the two on a holon that is not deleted.

**Canonical bytes, format 1.** All integers are big-endian. `str(x)` is a 4-byte length and then UTF-8 bytes. Guids are the 16 bytes in the order of the printed hex.

- Fields are written in ordinal name order as `str(name)` and `value`. A field that is null, an empty string, an empty Guid or an empty list is left out.
- Values start with a type byte: `s` string, `n` number, `b` boolean, `t` time, `a` array (4-byte count, then values), `o` object (4-byte count, then `str(name)` and value in ordinal name order).
- **Null** object members and metadata entries are left out, because some providers drop them. A null inside a list keeps its place, as type byte `z`.
- **Numbers** use one decimal form, coefficient and exponent with trailing zeros removed (`1`, `1.0` and `1e0` are the same). A non-whole double that is exactly a 32-bit float uses the float's shortest text, because BSON widens floats and JSON does not.
- **Times**, and strings that are exactly an ISO 8601 date and time, become UTC Unix milliseconds, because MongoDB keeps only milliseconds and JSON providers return text.
- Guids become lower-case text, enums become their number, and bytes become base64 text.

**Hashes**, all SHA-256, each with its own prefix so one kind can never pass as another:

```
contentHash = H("OASIS-OCHAIN/1/content\0" || salt || by(16) || content)
commitment = H("OASIS-OCHAIN/1/leaf\0"  || contentHash || prev || seq(8) || at(8))
node       = H("OASIS-OCHAIN/1/node\0"  || commitment || children)
children   = Merkle root of the child nodes sorted by holon id; H("OASIS-OCHAIN/1/empty\0") when there are none
pair       = H("OASIS-OCHAIN/1/pair\0"  || left || right)
batch leaf = H("OASIS-OCHAIN/1/batch\0" || commitment or node)
```

The two-step commitment lets a proof walk from one version to the next without showing any content. The stamp keys are also left out of the fingerprints that recognise a repeated save, so a retry of the same operation is still recognised.

Merkle trees split at the largest power of two below the count, as in RFC 6962. No leaf is ever duplicated. `OChainHashVersion` is 1 and is the first part of the stamp. A future format gets a new number, and old stamps keep verifying with the old rules.

### 4. Privacy and erasure

- **Guessing:** each version has its own 32-byte random salt inside the hash, so a published commitment cannot be matched against guessed content.
- **The salt is only shown to someone who may read the whole holon.** Readers who receive a reduced view (field-level permissions) do not get the stamp, or they could guess the hidden fields. A proof contains hashes only; the content and salt are added only when asked for by a reader with full access.
- **What goes on a public chain:** the format name and one 32-byte batch root. No ids, names, counts or avatars.
- **What an anchor holon stores:** the sorted batch leaves, with no holon or avatar ids.
- **Erasure:** purging a holon removes its content and its salt. What remains in the anchor record and on chain is a random-looking hash that cannot be linked back to the person or the data. Proofs for other holons in the batch keep working, because the leaves are kept.

### 5. Which holons are covered

DNA section `OASIS.OChain`, everything off by default. A holon is covered when `Enabled` is true and any of these holds: `CoverAllHolons`, its owner is in `CoveredAvatarIds`, the calling app is in `CoveredAppIds`, its type is in `CoveredHolonTypes`, or it already has a stamp (so its chain does not get gaps).

Never covered: current-only holons, and OCHAIN's own anchor and claim records. When OCHAIN is off, a save removes any old stamp from the version it writes, because a stamp that no longer matches would look like tampering. Those versions are `Suspect` once OCHAIN is on again, so do not switch it off and on casually. While it is off, checks and proofs answer `OCHAIN_OFF` without reading anything.

### 6. History, existing holons and existing seals

- **Version records:** the stamp is part of the holon's metadata, so it is archived with each version whether versions sit inside the document (today) or in separate records (PR 727). History is read through the existing provider interfaces, so OCHAIN does not depend on either layout.
- **Existing holons** are never stamped in the background. That would certify content that may already have been changed. The chain starts at the next save, and earlier versions are reported as unprotected.
- **Earlier versions can only be checked or proved if the provider keeps them.** MongoDB always does. SQLite and most others do only with `IsVersionControlEnabled`, which is off by default. Without it the current version is still verified, and `HistoryStartsAtSequence` says where the stored history begins.
- **Reading a tree:** one query for each level, by the stored parent id, never from the children saved inside a parent's record, because those can miss holons that were saved on their own. MongoDB gets an index on the parent id on a node that has OCHAIN on. Other providers than MongoDB and SQLite are read one parent at a time.
- **Pruned or purged history:** missing oldest versions are reported as "history starts at sequence N". A gap in the middle, a missing stamp after a stamped version, or a history that starts again is `Suspect`. A gap is what a provider has after it was down while another took the saves; the answer names the missing versions and suggests `includeReplicas`. A version that does not follow the one stored straight before it is `Broken`.
- **Two saves at the same moment** on a provider without a revision check can both follow the same version. That is reported as a fork, not as tampering. MongoDB re-links the stamp inside its compare-and-swap, so it does not fork.
- **Existing keyed seals (used by Piper) do not change.** They keep their fields, keys, switches and verification. MongoDB makes the keyed seal after the OCHAIN stamp, so on a holon with both, the seal also covers the stamp.
- **Rolling back to an older version** by deleting the newest ones, or rewriting the whole history, cannot be seen from the holon alone, and an anchor does not show it either: an anchor proves that a version existed, not that a later one was removed, and it holds no holon ids. The caller has to say what they saw before. `knownCommitment` on the verify call must be in the history that leads to the current version, or the answer is `Broken`. `knownRoot` only says whether the tree changed, because ordinary saves change it too.

### 7. HyperDrive and CQL

- When OCHAIN is enabled, HyperDrive checks the stamp of every stamped holon it reads. The check is CPU only. A mismatch gives `OCHAIN_REPLICA_BROKEN`, and the read moves to the next provider.
- HyperDrive repairs a broken copy only from a good copy that is the very version the broken copy's stamp names, or the direct successor of it (`seq` one higher and `prev` equal to it). It writes once and reports the repair in the result.
- The repair replaces only the exact record that was read as broken. The provider compares it inside the same atomic write (`OChainRepair.Require`), so a save that arrives in between is never undone; the repair is skipped and reported. Only MongoDB and SQLite can do this today (`IOChainRepairStorageProvider`). On any other provider a broken copy stays out of use, is reported, and is replaced by the holon's next save.
- After a repair the broken record stays in the version archive beside the good one. History checks and proofs use the good one, and a broken record with an intact twin is not a break.
- Any other good copy may belong to a different history. HyperDrive then changes nothing and reports `OCHAIN_REPLICA_CONFLICT`.
- **Two copies that both match their stamps but differ** at the same `seq`, or where the later one does not link back to the other, are a conflict. Nothing is ever healed from either. `includeReplicas` on the verify call reports it, and names a trusted provider only when exactly one copy has a valid keyed seal. From stage 2 an anchor can decide it too.
- A holon that also has a keyed version seal may refuse the repair write, because the seal protects its history. The repair is then reported as failed and the broken copy stays out of use.
- A read pinned to one provider returns the error. It does not switch silently.
- CQL gets an `includeProofs` option, off by default. It works for queries that return whole holons and adds each row's status and proof with no extra read.

### 7a. What each layer detects

The stamp has no key and its salt is stored beside it. Anyone who can write to a database and knows this document can make a new valid stamp or remove one.

| What happened | Stamp alone | With history or another copy | With the keyed seal | With an anchor (stage 2) |
|---|---|---|---|---|
| Corruption, or an edit that left the stamp alone | Found | Found | Found | Found |
| Deleted or brought back in the database | Found | Found | Found | Found |
| Stamp removed | Not found | Found (`Suspect`) | Found | Found |
| Stamp recalculated after an edit | Not found | Found where the next version or another copy still links to the old one (`Broken` or `Conflict`) | Found, unless the key is stolen too | Found for anything anchored before the edit |
| Whole history rewritten on every provider | Not found | Not found | Found, unless the key is stolen too | Found for a version that keeps its old hour. Not found when the times are new: the next run anchors the false history |
| Newest versions removed and an older one put back, everywhere | Not found | Not found | Not found | Not found |
| A child marked deleted or current-only in the database, and changed | Found (MongoDB, SQLite) | Found | Found | Found |
| An anchor record removed | Not applicable | Not applicable | Not applicable | `Suspect` when a later hour was anchored, otherwise `Partial` |

The two rows for a rewritten history and a rollback are both found when the caller gives a `knownCommitment` from before.

**`Verified` and `Consistent`.** Those two rows cannot be found from stored data, so a check that only used stored data never answers `Verified`. It answers `Consistent`, and `notProven` says what is open. It becomes `Verified` when the caller's `knownRoot` is still the root, or their `knownCommitment` is still the current commitment and the holon was checked alone (`includeSubtree=false`). A commitment covers one holon, so it cannot show that a holon below was removed. Anchors do not turn it into `Verified`: they prove that a version existed, not that it is the newest. The verifier itself can only return `Consistent`; one last step (`OChainVerifier.Conclude`) decides `Verified`, so no other path can say it.

A covered holon that has lost its stamp is suspect, never simply unprotected, wherever its version history or another copy shows that it had one. A plain read of one copy without a stamp cannot tell; the verify call can. It searches the history of at most 100 unstamped holons in a subtree and counts the rest in `historiesNotChecked`.

### 8. Anchoring

- **What is anchored:** for each finished UTC hour, the commitments of the holons whose newest stamp is in that hour. The cost follows the number of changes, not the size of OASIS. Because each stamp includes the previous one, anchoring the newest also proves the earlier ones. This replaces the separate roots per avatar, per OAPP and for the whole OASIS.
- **Finding the hour's changes:** the lookup is an equality on `oasis_ochain_window`. It runs on the primary store. MongoDB serves it from a partial index that holds only stamped holons, created when a node has OCHAIN on, and a test reads the query plan to prove it. SQLite reads its one local table. Both return only the stamps, deleted holons included. No other provider can be the anchor job's source yet: the job stops with `OCHAIN_ANCHORING_OFF` and says so.
- **Chains:** any EVM provider built on `Web3CoreOASIS` (its chain id must be in the DNA) and Solana. A node registers the providers named in `Anchoring.Providers` for anchoring alone. Do not add them to a replication or failover list for this: that would copy holons to the chain. Use a separate wallet that holds only fees. On Solana each anchor also adds a transaction to that wallet's history, which the storage provider has to read past.
- **On demand:** any holon's subtree root can be anchored as its own batch. Its id is made from the UTC day and a number, so the day's anchors can be found and counted.
- **Record:** one holon per batch with the root, the leaves (32 bytes each, at most 65,536 per batch), the hour, and for each chain the provider, network, transaction id, time and status. It names no holon and no avatar. Only OCHAIN can save one. Anybody can work out the id of a coming anchor, so those ids start with fixed bytes and every other save that uses one is refused. A failed chain is retried on its own without repeating the others: by the next run for an hourly batch, and by a Wizard with the anchor's id for an on-demand one, which reuses the record. Records older than `LookBackHours` are not sent again; an hourly one is judged by its hour.
- **Several nodes:** the record is its own claim, so there is no separate claim holon. The hour and part number give its id, and it is created only if absent, before anything is sent. A node then takes a ten-minute lease on each chain with an update that names the revision it read. That copy comes from the store that takes the writes, never from a replica, and without a revision nothing is sent. All parts of a busy hour are created in one write.
- **A send that could not be confirmed:** the transaction id is kept and looked up before anything is sent again. If the node does not know it, it stays `Sent` until ten minutes after the last send, because a node can lag; after that the same root is sent again. The same holds when the node fails straight after a send: the id is saved and the anchor is `Sent`. The worst case is the same root on the chain twice, which costs one extra fee and harms nothing.
- **Final, not just included:** a chain can replace its newest blocks. An EVM anchor stays `Sent` until the node reports its block as final (local development chains, which call every block final, also need two more blocks). Then it is `Anchored` and is not looked at again. A node that cannot report final blocks is refused before anything is sent. Solana memos are read only when finalized.
- **Limits on spending:** a batch is sent to one chain at most `MaxAttemptsPerAnchor` times (default 5), and at most `MaxTransactionsPerDay` transactions (default 48) are sent in any 24 hours, hourly and on-demand together. The count comes from the send times in the anchor records, so there is no separate counter. A node writes its send down first and counts after that, so two nodes cannot both take the last one. A node that is down or on the wrong network is not an attempt. A Wizard may retry past the attempt limit, never past the daily one. The limits are counted only from the store currently in charge, which is the one every write goes to and is never a fixed or named store; if it cannot be read, nothing is sent. When HyperDrive can hand the writes to another store, anchoring carries on there once HyperDrive knows that store has caught up.
- **Missing anchors:** with `includeAnchors` a version without a final anchor is never `Verified` or `Consistent`. It is `Partial` when its hour is not due, anchoring may have been off, or no chain could be asked; and `Suspect` when the record is missing although a later hour was anchored, was changed, does not hold the stamp, or is not on the chain.
- **Late saves:** the job waits five minutes after the hour ends. A save stored later than that is not in its hour's anchor. The next version of the holon covers it, and until then a check with `includeAnchors` reports it as `Suspect`.
- **What the check finds:** someone who can write to the database can make a new valid stamp, but cannot put it in an hour that is already anchored. Forging an anchor needs the node's own chain key, because both chains check who sent the transaction. An anchor proves that something existed by the time of its transaction, so a record that was removed and made again proves only the later time. In a conflict between providers, the copy whose stamp is anchored is named as the trusted one.
- **Chain text:** `oasis-ochain:1:<root as 64 hex characters>`, 79 bytes. It fits a Solana memo, EVM transaction data and a Bitcoin `OP_RETURN`.
- **Mainnet guard:** a provider must report which network it is connected to. Anything not recognised as a test or local network is refused unless `AllowMainnet` is true, which needs David's approval.
- **Main network fee limits:** `MainnetMaxFeePerTransaction` and `MainnetMaxFeePerDay`, in the chain's coin, both 0 by default, so `AllowMainnet` alone spends nothing. The most a send may cost is written in the anchor record before sending and lowered to the real fee afterwards, and the day's total is counted from those records. EVM sends use one fixed gas price, so gas limit times price is the most they can cost. Only chains where that is the whole fee are allowed; Base, Optimism and others that add a fee for the chain below them are refused. Someone who can delete anchor records can also lower this count, so keep only a small balance in the anchoring wallet.

## APIs and surfaces

New WEB4 endpoints (for example `GET /api/ochain/verify/{holonId}`, `GET /api/ochain/proof/{holonId}/{version}`, `GET /api/ochain/anchors`) must follow "Keep every API surface in sync": REST, gRPC, GraphQL, the npm SDKs, MCP tools, Postman, docs and the STAR CLI in the same piece of work. The WEB4 sandbox and OPORTAL get a small "verify this holon" screen, tested under the UI rule.

## Tests

Unit, integration and test-harness projects for each stage (AGENTS.md policy): hash determinism and tamper detection, subtree verification, version upgrade, anchoring on a local chain in CI and devnet, and a harness that saves a holon tree, tampers one child, and proves the mismatch is found. Never the shared Atlas cluster.

## Open questions for David

1. Which chains to anchor to on mainnet, and how often.
2. Whether stage 3 (own consensus) is wanted, and the validator threshold.
3. Whether a token is wanted at all.
