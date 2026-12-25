# OCHAIN API

OCHAIN stamps each covered save of a holon with a hash that includes the version before it. This API checks those stamps and gives proofs that can be checked without OASIS. Design and exact rules: [OCHAIN_DESIGN.md](../../OCHAIN_DESIGN.md).

OCHAIN is off by default (`OASIS.OChain` in `OASIS_DNA.json`). While it is off, every route here, and a CQL query that asks for proofs, answers 409 with `OCHAIN_OFF` and reads nothing. A holon saved while it was off is reported as `Unprotected`.

Every route needs a signed-in avatar. Checks and proofs need an avatar who may read the holon; a Wizard may check any holon.

## Check a holon

`GET /api/ochain/verify/{holonId}`

| Query | Default | Meaning |
|---|---|---|
| `includeSubtree` | `true` | Also check every holon below it. |
| `includeHistory` | `true` | Also check its saved versions. |
| `includeReplicas` | `false` | Also compare the copies on the other replication and failover providers. |
| `includeAnchors` | `false` | Also look for each version's stamp in the anchor of its hour, and ask the chain for that anchor. |
| `knownCommitment` | none | A `commitment` you saw in an earlier answer (64 hexadecimal characters). The holon's history must lead back to it. Needed for `Verified`. |
| `knownRoot` | none | A `root` you saw in an earlier answer. Sets `rootChanged`. Needed for `Verified` when holons below are checked too. Needs `includeSubtree`. |

`result.status` is one of:

| Status | Meaning |
|---|---|
| `Verified` | Everything checked matches its stamp, and it is exactly what you saw before: `knownRoot` is still the root, or `knownCommitment` is still the current commitment and `includeSubtree` is `false`. |
| `Consistent` | Everything stored agrees with itself, but nothing outside the database confirms it. `result.notProven` says in plain words what that leaves open. This is the best answer without a value you kept. |
| `Broken` | Content or a stamp was changed, or a holon was deleted or brought back, outside OASIS. Also when the history does not lead back to `knownCommitment`. |
| `Suspect` | A stamp is missing although an earlier version or another copy has one. OCHAIN was off for a while, or the stamp was removed. Also when versions are missing in the middle of the history, or an anchor that should exist is missing or not on the chain. |
| `Conflict` | Providers hold different versions that each match their own stamp. Nothing is repaired. |
| `Partial` | What has a stamp matches, but some holons or versions have none, or an anchor you asked about is not there yet. |
| `Unprotected` | The holon has no stamp and nothing shows that it ever had one. |
| `Unavailable` | It could not be checked; see `message`. |

`result.firstMismatch` names the first problem: `holonId`, `version`, `sequence`, `reason` and `path` (the holon ids from the holon you asked about down to that one). Holons you may not read are checked and decide the status, but they are never named or counted: `hiddenHolonsChecked` says that there are some. Deleted and current-only holons directly below a holon of the tree are not part of the root, but their stamps are checked on MongoDB and SQLite. `result.root` is the subtree root, and is null when anything is broken.

**A holon that was put back.** Someone who can write to the database can remove the newest versions and put an older one back. What is left is right in itself, and so is its anchor: an anchor proves that a version existed, not that a later one was removed. Only something you remember can show it. Someone who rewrites the whole history gets the same result, because a stamp has no secret key. So without a value you kept, the answer is `Consistent`, never `Verified`. Keep `result.commitment` outside the database and send it as `knownCommitment` next time:

- It is still the current one: `Verified` with `includeSubtree=false`, for this holon alone. For the holons below, including one that was removed, send `knownRoot`.
- The history leads back to it, with newer versions after it: `Consistent`. Nothing you saw was removed or changed, but `notProven` says that the newer versions are not confirmed.
- It does not: `Broken`.
- It is stored, but the current version does not follow it (two saves at the same moment, or a history that started again): `Suspect`.
- The stored versions do not go back far enough to tell: `Partial`.

The same `knownRoot` makes the whole tree `Verified`. A different one only means that something in the tree changed since, because ordinary saves change the root too.

**With `includeAnchors`,** a version that is not in a final anchor is never `Verified` or `Consistent`. It is `Partial` when its hour is not due yet, when anchoring may have been off, or when the chain could not be asked. It is `Suspect` when its hour's record is missing although a later hour was anchored, when the stamp is not in that record, or when the chain does not have the transaction. Anchors that are all present do not make the answer `Verified`: they show that those versions existed, not that nothing was removed since. A save that reached the store late, for example after a provider was down, is also `Suspect` until the holon is saved again.

With `includeReplicas`, `result.replicas` lists each provider with a `state`: `Same`, `Behind`, `Ahead`, `Conflict`, `Broken`, `StampMissing`, `OnlyThisHasStamp`, `Unprotected`, `Missing` or `Unavailable`. `result.trustedProvider` is set only when exactly one copy in a conflict has a valid keyed seal or is anchored.

With `includeAnchors`, `result.anchoredVersions` and `result.notAnchoredVersions` count the versions that are the newest of their hour. A stamp that is missing from the anchor of its hour makes the holon `Suspect`.

A stamp has no secret key. It finds corruption and careless edits, but someone who can write to the database and knows the format could make a new valid stamp. An anchor shows that a version existed by the time of its transaction, so a changed version no longer fits its anchored hour. It does not show that newer versions were removed, and a history made again with new times gets new anchors. The [keyed seal](Data-API.md) finds a changed version from the moment of the save, unless the key is stolen too, but not a holon that was put back. Only a value you kept finds both.

A check may walk at most `MaxSubtreeHolons` holons and 256 levels. Where a request is metered, each read a check makes is admitted and charged like any other holon read.

## Get a proof

`GET /api/ochain/proof/{holonId}/{version}`

`version` 0 is the current version.

An earlier version can only be checked or proved if the storage provider still has it. MongoDB always keeps earlier versions. SQLite and most other providers do so only when `IsVersionControlEnabled` is on for them, and it is off by default. A version that is not stored returns 404 with `OCHAIN_HISTORY_UNAVAILABLE`. When a verify call checks saved versions, `result.historyStartsAtSequence` gives the oldest stamp it found.

| Query | Default | Meaning |
|---|---|---|
| `rootHolonId` | the holon itself | A holon above it. The proof then ends at that holon's subtree root. |
| `includeContent` | `false` | Adds the hashed content, its author and its salt. Needs permission to read the whole holon. |

The proof holds hashes only unless you ask for the content. To check it, start from `commitment`, apply each of `steps` in order and compare the result with `root`:

| Step | New value |
|---|---|
| `Children` | `H(node tag, current, hash)` |
| `Left` | `H(pair tag, hash, current)` |
| `Right` | `H(pair tag, current, hash)` |
| `Parent` | `H(node tag, hash, current)` |
| `Next` | `H(leaf tag, hash, current, sequence, atUnixMilliseconds)` |
| `Batch` | `H(batch tag, current)` |

`H` is SHA-256 and the tags are in the design document. In .NET, `OChainProofs.Verify(proof)` does this.

## Anchors

When `OASIS.OChain.Anchoring` is on, each finished UTC hour's stamps are joined into one root, and `oasis-ochain:1:<root>` is written to each configured chain. Nothing else goes on the chain. Only test networks are accepted unless `AllowMainnet` is on.

Even then nothing is spent on a main network until both fee limits are raised from 0, in that chain's coin: `MainnetMaxFeePerTransaction` and `MainnetMaxFeePerDay` (any 24 hours, for each chain). The most a transaction could cost is checked before it is signed. This works on Solana, Ethereum, BNB Smart Chain, Polygon, Arbitrum One and Avalanche. Other main networks are refused, because their full fee is not known before sending.

| Route | Answer |
|---|---|
| `GET /api/ochain/anchors/{window}` | The anchors of one hour (`yyyyMMddHH`, UTC). Empty when there is none. |
| `GET /api/ochain/anchor/{anchorId}?checkChains=true` | One anchor. `checkChains` reads the transaction and compares the root. |
| `GET /api/ochain/anchor-proof/{holonId}/{version}` | A proof from that version to a root on a chain, with its anchor. Optional `anchorId` and `rootHolonId` select an on-demand anchor. |
| `POST /api/ochain/anchor/{holonId}` | Anchors the holon and everything below it now. Wizard only, because each chain charges a fee. It waits until a block has it, which can take a minute. |
| `POST /api/ochain/anchor/{anchorId}/retry` | Tries an anchor that is not final yet again. Wizard only. A sent transaction is looked up, and sent again only when the chain does not have it and the last send is at least ten minutes old. Not for anchors older than `LookBackHours`. |

Each entry in an anchor's `chains` has a `status`: `Pending`, `Writing`, `Sent` (in a block or on its way, but not final), `Anchored` (final) or `Failed` (nothing was sent). On EVM chains a block is final after some time, about 15 minutes on Ethereum, so an anchor made now answers `Sent` first; the next run or a retry makes it `Anchored`. Solana answers only when it is final.

The hourly job tries `Pending`, `Sent` and `Failed` again at its next run, and gives up after `MaxAttemptsPerAnchor` sends (default 5). Looking up does not count. On-demand anchors are only tried again with the retry route. At most `MaxTransactionsPerDay` (default 48) are sent in any 24 hours, on all chains together; above it `POST` answers 429 with `OCHAIN_LIMIT_REACHED`.

To check an anchored proof without OASIS: check `proof` as above, then find `anchor.chains[].transactionId` in any explorer for that network. Its memo (Solana) or input data (EVM) must be `oasis-ochain:1:` followed by `proof.root`.

## Proofs in CQL results

Set `includeProofs` to `true` in `POST /api/data/query-cql`, `/sql`, `/ask` or a named federation source. See [CQL API](CQL-API.md).

## Errors

| Code | HTTP |
|---|---|
| `OCHAIN_REQUEST_INVALID` | 400 |
| `OCHAIN_READ_FORBIDDEN` | 403 |
| `OCHAIN_HISTORY_UNAVAILABLE`, `OCHAIN_NOT_IN_TREE`, `OCHAIN_NOT_ANCHORED` | 404 |
| `OCHAIN_NOT_PROTECTED`, `OCHAIN_BROKEN`, `OCHAIN_CYCLE`, `OCHAIN_ANCHORING_OFF`, `OCHAIN_MAINNET_REFUSED`, `OCHAIN_OFF` | 409 |
| `OCHAIN_SUBTREE_TOO_LARGE` (above `MaxSubtreeHolons`, or more than 256 levels) | 413 |
| `OCHAIN_LIMIT_REACHED` (above `MaxTransactionsPerDay` or a main network fee limit) | 429 |
| `OCHAIN_UNAVAILABLE` and storage failures | 503 |

## Other ways to call it

- STAR CLI: `ochain verify <holonId> [--no-subtree] [--no-history] [--replicas] [--anchors] [--known-commitment hex] [--known-root hex]`, `ochain proof <holonId> [--version n] [--root holonId] [--include-content]`, `ochain anchors <hour>`, `ochain anchor <anchorId> [--check-chains]`, `ochain anchor-proof <holonId> [--version n] [--anchor anchorId] [--root holonId]`, `ochain anchor-now <holonId>` and `ochain anchor-retry <anchorId>`.
- npm SDK: `client.oChain.verify({ holonId })` and `client.oChain.getProof({ holonId, version })`, plus `getAnchors`, `getAnchor`, `getAnchorProof`, `anchorNow` and `retryAnchor`.
- MCP: `web4_ochain_verify`, `web4_ochain_proof`, `web4_ochain_anchors`, `web4_ochain_anchor`, `web4_ochain_anchor_proof`, `web4_ochain_anchor_now` and `web4_ochain_anchor_retry`.
- gRPC and GraphQL: the generated operations for `OChainController`.

---

**← Back to the [WEB4 API index](README.md)**
