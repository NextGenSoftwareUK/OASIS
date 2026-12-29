# Cosmo (Claude): HoloNET handover, 28 December 2026

Private details of the sealing work and its review are in OASISDocs under `Security/`. Audit status per item: OASISDocs `Audits/Deep-Audit-2026-12-23/PROGRESS.md`. Work log: `Docs/WIP/HoloNET/HOLONET_SANDBOX_WORK_LOG.md`.

## Merge order

1. OASIS #842 (not mine). Then HoloNET-ORM `fix/audit-params` (403bdf70), then OASIS `fix/holo-orm-save` (da6f86d9, with 1eb9a01451 first). That branch is reviewed: do not move it.
2. NextGenSoftware-Libraries PR 4 (b0f6e93f), then holochain-client-csharp PR 38 (18c05598, branch on the holochain-open-dev remote).
3. After code review: Core `feat/shared-store-sealer` (685ce919), STAR-ODK `feat/shared-store-dna` (00a1b5c2), OASIS `feat/shared-store-sealing` (48b6d922).
4. HoloNET-ORM PR 16 (38ff6bf4, contains PRs 14 and 15), then OASIS `fix/holo-entry-release` (439b4a7a, stacked on the sealing branch, no PR yet).
5. hApp PR 3, then PR 6, then PR 7 (edfb55fe, list pages), then `feat/holon-replicas` (7b1ec8d3, no PR yet, never compiled). Replace the bundle in the OASIS repo once, together with the next sealing step.
6. STAR-ODK PR 74, then OASIS PR 891. HyperNET PR 8 once its CI can run.
7. HoloNET client `fix/holochain-0.7.3-hashes` (d70d5de6, on top of PR 38, on the holochain-open-dev remote), and OASIS `fix/holochain-0.7.3` (58f0b7a2). No PRs yet: first read the runs and remove the measurement push trigger from `holooasis-kept-start-time.yml`. State opened by 0.7.3 probably cannot go back to 0.7.1, so treat it as one-way.
8. Fork PR 9 (ed67ab17, upstream 4.6.6 into the fork) merges on its own.

## Still to do

- Read CI on PR 38 at 18c05598 (bae962b7 passed), hApp PR 7, OASIS PR 891 (0627e64b), OASIS PR 757 (24b68b94), the start time measurement on `test/holo-kept-start-time`, and the conductor test of `fix/holo-entry-release` (tag `ci-hyperdrive-holo-routing-20261228-accounts2`; delete the tag afterwards). PR 38 alone fails to compile until Libraries PR 4 merges. The temporary branch `fix/tmp-cosmo-with-libraries-4` (730697cf) builds the two together: delete it after the merge.
- Act on the reviewer's findings on the sealing difference.
- HoloOASIS still loads all holons for a metadata search (`HoloOASIS.AvatarDetail.cs`) and should use the new by-id and page calls once the bundle is replaced.
- ORM tests are on PR 16, not run yet.
- Slow reopening of kept conductor state: the likely cause is missing indexes in Holochain 0.7.1, fixed in 0.7.3 (step 7). Compare the before (`test/holo-kept-start-time`, adc64b11) and after (`fix/holochain-0.7.3`, 4231952f) measurements, and read the client run on `fix/tmp-cosmo-holochain-0.7.3` (9ee6344f). Then delete the measurement branch and both temporary client branches.
- Prepare the HoloNET version after 4.6.6 and the Libraries version after 2.0.5 once step 2 is merged. HoloOASIS 2.0.9 and HoloNET ORM 4.6.7 are prepared. Publishing needs David's typed yes in the publishing session.
- After ORM 4.6.7 is published, raise the 4.4.0 fallback in `HoloOASIS.csproj`.
- At release, add `PreviousRijndael256Keys` and `TrustedAgentKeys` (empty lists) to the live DNA.

## Waiting on David

- GitHub billing for the private repos: CI does not start there.
- Whether hosted conductors stay off the public Holochain network (HOLOCHAIN-NETWORK-2026-12-28 in ACTIONS-FOR-DAVID).
- Publishing the four packages, when they are ready.
