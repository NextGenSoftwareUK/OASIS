# Provider completeness hand-over (2026-12-05, Atlas (Claude))

Worktree: C:\Source\OASIS\.claude\worktrees\provider-completeness-44ac30, branch work/provider-completeness (cut from Development, pushed to origin). Work log: Docs/WIP/Provider-Completeness/WORK_LOG.md (entries 2026-12-04/05). Matrix: Docs/Devs/Provider-Completeness-Matrix.md via `python Scripts/provider_completeness_audit.py <out.json>` (~5 min). Verdicts: Scripts/provider_na_reasons.json.

Status: 11153/11693 done at last audit (540 not done). Audit now also excludes read-only `*QuerySource.cs` COSMIC classes (disclosed in the matrix header).

Passed in CI this session: TFChain twin reader + ThreeFoldOASIS.LoadTfChainTwinAsync (threefold-tfchain job), ChainLink and Connext BIP-39 create/restore, Connext SendToken on anvil (provider-evm-wallet-tests run 47478353691), Algorand ExportAll / export-by-email / GetHolonsNearMe on LocalNet (algorand-public-lifecycle storage_avatar, run 47482232958).

Waiting on CI (queued runners): Moralis SendNFT/BurnNFT (moralis-nft-writes, run 47483396826; earlier failures were a wrong ProjectReference and namespace clash, both fixed), Flow GetTransactionsAsync from FlowToken events (flow-native-storage, run 47484057177). EOSIO and Miden GetTransactions now return explicit errors instead of empty success; not yet compiled in CI.

Not merged to Development yet: merge the work branch once Moralis, Flow and an EOSIO/Miden build are green (one batch; AGENTS.md cadence). Docs (work log, matrix, handovers) must then be cherry-picked to master.

Decisions open in ACTIONS-FOR-DAVID: READYPLAYERME-CLOSED-2026-12-05, RESERVOIR-CLOSED-2026-12-05 (both services shut down). PLANOASIS closed: David says keep it.

Next items: ENS LoadAllAvatars (needs an event indexer), EOSIO history via Hyperion fixture, Miden SyncState gRPC client, near-me CI tests for Stellar/Celestia/Eclipse/Polybase/Privy/SignProtocol/BlueSky/Matrix, Connext/ChainLink mint/burn/lock/unlock and deposit/withdraw, PolygonID key pair. New policy: every project needs unit + integration + harness projects (MoralisOASIS has only the new IntegrationTests project).

Rules: CI first, Docker only when CI is blocked; one `gh run view` per run at most every 10 minutes, never `gh run watch`; no PowerShell; sign work as Atlas (Claude); clean up containers labelled owner=atlas.
