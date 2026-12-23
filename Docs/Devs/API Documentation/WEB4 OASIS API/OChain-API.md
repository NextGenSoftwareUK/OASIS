# OCHAIN API

OCHAIN stamps each covered save of a holon with a hash that includes the version before it. This API checks those stamps and gives proofs that can be checked without OASIS. Design and exact rules: [OCHAIN_DESIGN.md](../../OCHAIN_DESIGN.md).

OCHAIN is off by default (`OASIS.OChain` in `OASIS_DNA.json`). A holon saved while it was off is reported as `Unprotected`.

Every route needs a signed-in avatar. Checks and proofs need an avatar who may read the holon; a Wizard may check any holon.

## Check a holon

`GET /api/ochain/verify/{holonId}`

| Query | Default | Meaning |
|---|---|---|
| `includeSubtree` | `true` | Also check every holon below it. |
| `includeHistory` | `true` | Also check its saved versions. |
| `includeReplicas` | `false` | Also compare the copies on the other replication and failover providers. |
| `includeAnchors` | `false` | Also look for each version's stamp in the anchor of its hour, and ask the chain for that anchor. |

`result.status` is one of:

| Status | Meaning |
|---|---|
| `Verified` | Everything checked has a stamp and matches it. |
| `Broken` | Content or a stamp was changed, or a holon was deleted or brought back, outside OASIS. |
| `Suspect` | A stamp is missing although an earlier version or another copy has one. OCHAIN was off for a while, or the stamp was removed. |
| `Conflict` | Providers hold different versions that each match their own stamp. Nothing is repaired. |
| `Partial` | What has a stamp matches, but some holons or versions have none. |
| `Unprotected` | The holon has no stamp and nothing shows that it ever had one. |
| `Unavailable` | It could not be checked; see `message`. |

`result.firstMismatch` names the first problem: `holonId`, `version`, `sequence`, `reason` and `path` (the holon ids from the holon you asked about down to that one). A holon you may not read is counted but not named. `result.root` is the subtree root, and is null when anything is broken.

With `includeReplicas`, `result.replicas` lists each provider with a `state`: `Same`, `Behind`, `Ahead`, `Conflict`, `Broken`, `StampMissing`, `OnlyThisHasStamp`, `Unprotected`, `Missing` or `Unavailable`. `result.trustedProvider` is set only when exactly one copy in a conflict has a valid keyed seal or is anchored.

With `includeAnchors`, `result.anchoredVersions` and `result.notAnchoredVersions` count the versions that are the newest of their hour. A stamp that is missing from the anchor of its hour makes the holon `Suspect`.

A stamp has no secret key. It finds corruption and careless edits, but someone who can write to the database and knows the format could make a new valid stamp. Anchoring closes that gap for every hour already anchored. The [keyed seal](Data-API.md) closes it from the moment of the save.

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

| Route | Answer |
|---|---|
| `GET /api/ochain/anchors/{window}` | The anchors of one hour (`yyyyMMddHH`, UTC). Empty when there is none. |
| `GET /api/ochain/anchor/{anchorId}?checkChains=true` | One anchor. `checkChains` reads the transaction and compares the root. |
| `GET /api/ochain/anchor-proof/{holonId}/{version}` | A proof from that version to a root on a chain, with its anchor. Optional `anchorId` and `rootHolonId` select an on-demand anchor. |
| `POST /api/ochain/anchor/{holonId}` | Anchors the holon and everything below it now. Wizard only, because each chain charges a fee. It waits for the chain, which can take a minute. |

Each entry in an anchor's `chains` has a `status`: `Pending`, `Writing`, `Sent` (not confirmed yet), `Anchored` or `Failed` (tried again at the next run).

To check an anchored proof without OASIS: check `proof` as above, then find `anchor.chains[].transactionId` in any explorer for that network. Its memo (Solana) or input data (EVM) must be `oasis-ochain:1:` followed by `proof.root`.

## Proofs in CQL results

Set `includeProofs` to `true` in `POST /api/data/query-cql`, `/sql`, `/ask` or a named federation source. See [CQL API](CQL-API.md).

## Errors

| Code | HTTP |
|---|---|
| `OCHAIN_REQUEST_INVALID` | 400 |
| `OCHAIN_READ_FORBIDDEN` | 403 |
| `OCHAIN_HISTORY_UNAVAILABLE`, `OCHAIN_NOT_IN_TREE`, `OCHAIN_NOT_ANCHORED` | 404 |
| `OCHAIN_NOT_PROTECTED`, `OCHAIN_BROKEN`, `OCHAIN_CYCLE`, `OCHAIN_ANCHORING_OFF`, `OCHAIN_MAINNET_REFUSED` | 409 |
| `OCHAIN_SUBTREE_TOO_LARGE` (above `MaxSubtreeHolons`) | 413 |
| `OCHAIN_UNAVAILABLE` and storage failures | 503 |

## Other ways to call it

- STAR CLI: `ochain verify <holonId> [--no-subtree] [--no-history] [--replicas] [--anchors]`, `ochain proof <holonId> [--version n] [--root holonId] [--include-content]`, `ochain anchors <hour>`, `ochain anchor <anchorId> [--check-chains]`, `ochain anchor-proof <holonId> [--version n] [--anchor anchorId] [--root holonId]` and `ochain anchor-now <holonId>`.
- npm SDK: `client.oChain.verify({ holonId })` and `client.oChain.getProof({ holonId, version })`, plus `getAnchors`, `getAnchor`, `getAnchorProof` and `anchorNow`.
- MCP: `web4_ochain_verify`, `web4_ochain_proof`, `web4_ochain_anchors`, `web4_ochain_anchor`, `web4_ochain_anchor_proof` and `web4_ochain_anchor_now`.
- gRPC and GraphQL: the generated operations for `OChainController`.

---

**← Back to the [WEB4 API index](README.md)**
