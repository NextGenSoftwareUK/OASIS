# Cosmo (Claude) native CQL handover, 2026-12-06

Track 3 measure: native CQL CI-verified 104/240 (docs updated to this). Branch `work/cosmic-cql-ton-public`, worktree `cosmic-phase2-e877d7`.

## Queued on CI when this was written (read each with one `gh run view`, at least 10 minutes apart)

| Run | What it adds if green |
| --- | --- |
| 47626375469 (public-chain) | TON (new pin block, three masterchain headers); also re-tests Arweave (pinning now prints the failing URL) and TRON |
| 47626410972 | Google Cloud Storage (`gcs-public-native-cql.yml`) |
| 47626583943 | Azure Storage blob (`azure-blob-public-native-cql.yml`, expects 2 passed tests) |
| 47626529802 (public-service) | Connext, pinning now reads the transaction hash through Blockscout `module=logs` |
| 47626759173 | LayerZero v1 endpoint (`layerzero-v1-endpoint-native-cql.yml`) |

Each green workflow is +1 provider: update the count in `PHASE2_PROVIDER_MATRIX.md` (line 255 header), `MASTER_ROADMAP.md` (row 3 and summary row) and the work log.

## Open

- TRON: needs David's TronGrid key (ACTIONS-FOR-DAVID TRONGRID-READER-KEY-2026-12-05).
- Arweave: gateway 500 from CI runners; read the new error line in the pin step.
- Sandy (GPT) track 9: `Scripts/Sandbox/test_hosted_exact_key_configuration.py` has 62 errors (logged in the work log).
- Lost WEB4 HTTP tests (Gun, OrbitDB, Safe, Discord, Livepeer, Pinata, Push Protocol, World ID, Reclaim, Decentraland, The Graph Studio, ENS offchain continuation) have no workflow.
- Remaining gap-queue providers (Ritual, Axelar, Chainlink, EigenLayer, Espresso, Fhenix, Wormhole, deBridge, Synapse, EAS, Blockscout) have no native test yet: each needs a source adapter and test first.

## Practical notes

- Python is `py -3` here; write workflow edits with the Edit tool (heredoc escapes corrupt them) and validate with `yaml.safe_load`.
- Push guards: fetch, merge origin/Development, fast-forward only, check the 40-character SHA first. Docs go to master through a temporary worktree.
