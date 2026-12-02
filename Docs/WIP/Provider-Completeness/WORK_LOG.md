# Provider completeness work log

Progress: 12186/12414 methods done (228 stubs, 254 providers, heuristic audit); end-to-end tests 3/12414 (3 Flow tests written, 1 run locally, 2 need the CI emulator). Matrix: `Docs/Devs/Provider-Completeness-Matrix.md`; N/A verdicts with backend reasons: `Scripts/provider_na_reasons.json`. Regenerate with `python3 Scripts/provider_completeness_audit.py out.json`.

## 2026-12-02
- Audited every provider project under `Providers/`. Live `NotImplementedException`: none (168 hits are all commented-out code). Real gap: 1055 short stub bodies returning not-supported/placeholder/simulated results, led by `PutAsync`/`DeleteAsync` (65 providers), avatar-detail loads, import/export, near-me searches.
- Worst providers: ONION-Protocol 32/58 stubs, PolygonID 30/89, WorldID 29/72, Connext 27/88, Flow 27/86, TheGraph 27/69.
- Open: per-stub verdict (replace vs N/A with a named backend limitation), then implement and add end-to-end tests. No blockers for David yet.
- Refined the audit: public read-only metadata sources (`PutAsync`/`DeleteAsync` refusals) are N/A, and superseded `*_Legacy*` files (e.g. Fantom, whose live class is `FantomOASIS` on `Web3CoreOASISBaseProvider`) are ignored. New totals 11722/12393 done, 671 stubs. The script now writes the matrix itself.
- FlowOASIS: GetBalance, GetTransactionStatus and GenerateKeyPair now real (access node REST, ECDSA P-256) with 3 tests in `FlowTokenWalletTests.cs`; key-pair test passes locally, the other two run in the Flow emulator CI fixture. Still stub in Flow: GetTransactions (no per-account list in the access API; needs an indexer), send/mint/burn/lock/unlock, deposit/withdraw, account create/restore (Cadence signing bridge).
- N/A verdict file added (`Scripts/provider_na_reasons.json`): Connext record store and mint/burn/lock/unlock (Connext only moves assets and reads transfers); WorldID writes, lists and non-nullifier lookups (portal API is nullifier-keyed and read-only).
- Next: LayerZero, PushProtocol, PolygonID, Story, Livepeer, Waku, Discord, Lit, LensV2.
- N/A verdicts recorded for 29 more API-facade providers (LayerZero, Push, PolygonID, Story, Livepeer, Waku, Discord, Lit, LensV2, Gitcoin Passport, SuiZkLogin, ZkSyncSSO, TheGraph, Akash, Alchemy, ENS, Infura, Safe, Farcaster, ChainlinkFunctions, Tenderly, Bittensor, Ritual, EigenLayer, Decentraland, TheSandbox, Subquery, ActivityPub, Loom), each with the named backend limitation. Wallet/token/send/write methods stay stubs because they are real work. 228 stubs left; biggest: ChainLink 13, Connext 11, Flow 8.
