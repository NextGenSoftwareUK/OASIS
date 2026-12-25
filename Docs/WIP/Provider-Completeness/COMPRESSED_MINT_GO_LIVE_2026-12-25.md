# Compressed NFT mints: going live (25 December 2026)

For step 2 of the mint limits. Depends on OASIS#814 and #835. Nothing was created, bought or minted on any public network.

## The cost

**About £13 once for the tree, then about half a penny per mint (£4.60 per 1,000). Reading them can be free.**

## 1. What is proven on a real validator in CI

**The workflow "Solana compressed NFT" has never passed.** It runs `solana-test-validator` with the real Bubblegum v2, compression, noop and MPL-Core programs. The runs below copied those programs from mainnet (read only).

| Behaviour | On a real validator | With a fake RPC (unit tests) |
|---|---|---|
| Create a tree and collection | Yes: `create-tree.mjs` ran in run 51766353492 | - |
| Mint | **No.** Same run: the first mint was not finalized within 90 s. Cause unknown | Passed (24/24 in that run) |
| Read back the owner | Not reached | Passed |
| Transfer | Not reached | Passed |
| Burn | Not reached | Passed |
| Full tree, rollover | No test until today | Passed |
| Retry after a lost reply | Written, not reached | Passed |
| Retry after a dropped mint expires | No test until today | Passed |

Earlier runs did not get as far (51649960975 and 51676676559 failed to compile; 51766348374 was cancelled).

**Do not go live until this workflow passes.** The first thing to fix is the unconfirmed mint.

## 2. What live needs

**Tree: depth 18, buffer 64, canopy 10** (what `Scripts/Solana/cnft/create-tree.mjs` creates).

| Item | Figure |
|---|---|
| Capacity | 262,144 mints (52 months at 5,000 a month) |
| Tree rent | 0.272229 SOL = **£12.94** (105,592 bytes; mainnet `getMinimumBalanceForRentExemption`) |
| Per mint | 0.000095 SOL = **£0.0045**: 0.000005 signature + 0.00009 [Metaplex protocol fee](https://developers.metaplex.com/protocol-fees) |
| 5,000 mints | about 0.475 SOL = £22.60 |
| Filling the whole tree | about 25.2 SOL = £1,196, tree included |
| Per transfer | 0.000006 SOL protocol fee plus the signature fee |

SOL price: £47.52 ($60.84), CoinGecko, 25 December 2026, 18:07 UTC. Rent was read the same day. Priority fees are extra and are off unless configured. The Core collection account costs a little more once (not calculated).

**When the tree fills** (current code): from 90% each mint returns a warning; when full, mints move to `NextMerkleTree` if the DNA has one; otherwise the mint is refused and nothing is minted. An operator creates the next tree with `create-tree.mjs --collection <existing>`. Nothing creates trees by itself. Old NFTs keep working.

**Also needed:** `MerkleTree`, `CoreCollection` and `DasRpcUrl` in `SOLANAOASIS` in every DNA copy and Railway, a funded OASIS wallet, and David's yes to create the tree. The shop must keep sending `Compressed: false` until then.

## 3. Reading compressed NFTs

A normal RPC is enough to **mint**. A **DAS** RPC is needed to load, transfer or burn one.

**Cheapest that works: [Helius Free](https://www.helius.dev/pricing), $0** (read 25 December 2026): 1,000,000 credits a month and 10 credits per DAS call, so 100,000 calls. Its [rate limit for DAS](https://www.helius.dev/docs/billing/plans-and-rate-limits) is 2 a second (from search results, not from the live page), and a transfer needs 2 calls. It needs an account, which only David can create. Next step up: Developer, $49 a month, 10,000,000 credits.

## 4. Tests added

`CompressedNftLimits.cs`: a full tree refusing and rolling over, and a dropped mint signed again only after expiry. A failed first mint now prints the node's view of the transaction. Not built or run.

## 5. Programs for the test validator, built from source

Written, never run. `.github/workflows/build-solana-programs.yml` (reusable) runs `Scripts/TestHosts/build-solana-programs.sh`, and "Solana compressed NFT" now loads the result with `--bpf-program` and reads no public network. Toolchain: Agave 4.3.0 (archive checked by SHA-256) and the platform tools its `cargo-build-sbf` fetches.

| Program | Source (metaplex-foundation) | Commit |
|---|---|---|
| Token Metadata (billing's test) | mpl-token-metadata | `99fe7d181c73` |
| Bubblegum 2.0.0 | mpl-bubblegum | `79e1a1954bdd` |
| Account compression 2.0.0 | mpl-account-compression | `eb704f9019e9` |
| Noop 2.0.0 | mpl-account-compression | `eb704f9019e9` |
| Core 0.15.3 | mpl-core | `8c5cee35199a` |

- **The first run fails on purpose** and prints each built SHA-256. Record them in the script, then run again.
- **Not yet known:** whether each one compiles with this toolchain. Upstream builds Bubblegum with Solana 1.18.26 and Core with 2.3.5.
- These are our builds, not byte copies of the deployed programs, and they are not Solana "verified builds". Hashes are only comparable for the same toolchain and build path.
