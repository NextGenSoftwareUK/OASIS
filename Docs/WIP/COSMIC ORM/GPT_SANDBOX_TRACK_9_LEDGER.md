# WEB4 CQL sandbox track 9 ledger

## 4 December 2026 (Cancun)

- Track 9 remains **62/226**. Claimed Hedera on the claims branch in `b73895d674`. Sandy (GPT)
- `python -B Scripts/Sandbox/Probe-HederaPublicReadiness.py --no-report` passed three bounded reads and validated all three configured account observations at the official Hedera mainnet mirror. The probe wrote no files and made no WEB4 calls. Sandy (GPT)
- [Hedera release evidence](HEDERA_PUBLIC_SOURCE_STATUS.md) records hosted native 3/2, private paired HTTP 5/4, and two matching replicas on SQLite and Neo4j. Public browser 3/2 was verified on `fbc0e08e`. Original-owner private paired-browser verification is still open. Reuse the original cohort and its save acknowledgements. Sandy (GPT)

- Hedera HTTP qualification passed in [GitHub Actions run 47473702046](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47473702046) at `ce0c448e9f`. The workflow uses the official public mirror and a disposable runner-local MongoDB replica and requires exactly one executed, passing test plus database-cleanup evidence. The run executed 1/1 with zero skips, confirmed the fixture database was absent, removed the MongoDB container and its volumes, and uploaded compact reports (artifact 15913336664). Browser and hosted replica acceptance are separate. Sandy (GPT)
- Claimed EOSIO in `c7ef0be421`. [EOSIO release evidence](EOSIO_PUBLIC_SOURCE_STATUS.md) records public browser 3/2, private paired HTTP 5/4, foreign-owner isolation, and two matching replicas on both SQLite and Neo4j. The original prepared owner remains necessary for its private paired-browser gate. [CI run 47474534540](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47474534540) adds the EOSIO HTTP case at `3dfb3e030b` against the reviewed Vaulta source and a runner-local MongoDB replica. Sandy (GPT)
- No local provider dependency, image, container, build output, or test result was created. The single task worktree remains in use for the CI follow-up and EOSIO. Sandy (GPT)
- Claimed TON in `1987f24265`. [TON public-source evidence](TON_PUBLIC_SOURCE_STATUS.md) records hosted native HTTP 3/2, paired HTTP 5/4, foreign-private 0, and two exact copies on both SQLite and Neo4j. The [sandbox roadmap](SANDBOX_PROVIDER_DEMO_ROADMAP.md) records public browser acceptance. The original-owner private paired-browser gate remains open. Sandy (GPT)
