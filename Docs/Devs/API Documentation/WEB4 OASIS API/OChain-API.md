# OCHAIN API

OCHAIN stamps each covered save of a holon with a hash that includes the version before it. This API checks those stamps and gives proofs that can be checked without OASIS. Design and exact rules: [OCHAIN_DESIGN.md](../../OCHAIN_DESIGN.md).

OCHAIN is off by default (`OASIS.OChain` in `OASIS_DNA.json`). A holon saved while it was off is reported as `Unprotected`.

Both routes need a signed-in avatar who may read the holon. A Wizard may check any holon.

## Check a holon

`GET /api/ochain/verify/{holonId}`

| Query | Default | Meaning |
|---|---|---|
| `includeSubtree` | `true` | Also check every holon below it. |
| `includeHistory` | `true` | Also check its saved versions. |
| `includeReplicas` | `false` | Also compare the copies on the other replication and failover providers. |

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

With `includeReplicas`, `result.replicas` lists each provider with a `state`: `Same`, `Behind`, `Ahead`, `Conflict`, `Broken`, `StampMissing`, `OnlyThisHasStamp`, `Unprotected`, `Missing` or `Unavailable`. `result.trustedProvider` is set only when exactly one copy in a conflict has a valid keyed seal.

A stamp has no secret key. It finds corruption and careless edits, but someone who can write to the database and knows the format could make a new valid stamp. Use the [keyed seal](Data-API.md) as well where that matters.

## Get a proof

`GET /api/ochain/proof/{holonId}/{version}`

`version` 0 is the current version.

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

`H` is SHA-256 and the tags are in the design document. In .NET, `OChainProofs.Verify(proof)` does this.

## Proofs in CQL results

Set `includeProofs` to `true` in `POST /api/data/query-cql`, `/sql`, `/ask` or a named federation source. See [CQL API](CQL-API.md).

## Errors

| Code | HTTP |
|---|---|
| `OCHAIN_REQUEST_INVALID` | 400 |
| `OCHAIN_READ_FORBIDDEN` | 403 |
| `OCHAIN_HISTORY_UNAVAILABLE`, `OCHAIN_NOT_IN_TREE` | 404 |
| `OCHAIN_NOT_PROTECTED`, `OCHAIN_BROKEN`, `OCHAIN_CYCLE` | 409 |
| `OCHAIN_SUBTREE_TOO_LARGE` (above `MaxSubtreeHolons`) | 413 |
| `OCHAIN_UNAVAILABLE` and storage failures | 503 |

## Other ways to call it

- STAR CLI: `ochain verify <holonId> [--no-subtree] [--no-history] [--replicas]` and `ochain proof <holonId> [--version n] [--root holonId] [--include-content]`.
- npm SDK: `client.oChain.verify({ holonId })` and `client.oChain.getProof({ holonId, version })`.
- MCP: `web4_ochain_verify` and `web4_ochain_proof`.
- gRPC and GraphQL: the generated operations for `OChainController`.

---

**← Back to the [WEB4 API index](README.md)**
