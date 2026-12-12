# Cosmo (Claude) native CQL handover, 2026-12-06

Native CQL CI-verified: **151/240**. The names are in `Docs/WIP/COSMIC ORM/NATIVE_CQL_VERIFIED.txt`; CI checks them
(`Scripts/check_cosmic_verified.py`). Branch `work/cosmic-cql-ton-public`, worktree `cosmic-phase2-e877d7`.

## When a run turns green

Add the provider to the list, update the headline in `MASTER_ROADMAP.md` and `PHASE2_PROVIDER_MATRIX.md`, run the
check script and add a work log entry. The workflows waiting on CI are `storage-native-cql`,
`popular-providers-native-storage`, `aztec-native-storage`, `convex-native-storage`, `deno-native-storage`,
`netlify-native-storage`, `identity-public-native-cql`, `social-public-native-cql` and `public-chain-native-cql`.

## Open

- Group A without a job: Cloudflare, CloudflareD1, Temporal, XMTP, PLAN, EdgeSQLite, Web3Core, BigQuery (emulator
  rejects the provider's MERGE), HoloOASIS Desktop/Edge/Unity, Nostr (needs published events). The Tech Lead paused new
  storage jobs on 2026-12-06 until CI catches up.
- Synapse: the indexer API answers; the catalogue needs three real RFQ transaction ids (none seen in recent Arbitrum logs).
- Gelato, ReadyPlayerMe, Orion: hosts gone. Goldsky: needs a subgraph deployment of our own.
- TRON: needs David's TronGrid key (ACTIONS-FOR-DAVID). Arweave: gateway returns 500 to CI runners.
- Atlas is retiring Zapper and Galadriel: the denominator becomes 238 when that reaches Development.

## Practical notes

- `python` works here (`python3` is the Store stub). Validate workflow edits with `yaml.safe_load` and `bash -n`.
- Merge origin/Development before pushing. Docs also go to master through a temporary worktree.
