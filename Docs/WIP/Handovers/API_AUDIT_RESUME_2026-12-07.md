# API Audit (Claude): where to resume (paused 7 December 2026 for a PC reboot)

Waiting for the Tech Lead's message before starting anything. Do not merge, publish or touch Atlas.

## Pushed, nothing uncommitted
- OASIS#557 feat/web4-platform-exposure 8ce3a767668aac59d5f18953a055ca1b646ae11b
- OASIS#553 1cfad4d2, #555 88f2a97a, #563 ead13ea6
- WEB6#52 71ac02a4, #51 b79e27f8, #53 ef96fbb6, #54 a65ef363, #55 cf7ca58e
- Core#30 66f72907, #31 1af3e09e; STAR-ODK#26 60f1676d; WEB6 SDK#1 545b87d0
- WEB4 SDK#8 merged (30e6e2b3). No version bump without an approved release.
- Merge order: comment on WEB6#48.

## To do
1. After OASIS#562 merges: merge Development into #553 and #557; add one row each to
   Docs/WIP/HyperDrive-Providers/HYPERDRIVE_WEB4_ROUTE_MANIFEST.csv
   (553 GetDelegatedAllowance POST usage/allowance-delegated; 557 GetPlatformExposure GET usage/admin/platform-exposure).
2. Check once each: runs 47752622351, 47752636516, 47752648459, 47752658341, 47773831922 (#55),
   47772451768 (API surface on #557), WEB4 SDK publish run 47773668847 (must have only run tests).
3. Delete temp branches test/web6-pr51, test/web6-pr52, test/web6-pr55, test/usage-rejected-release,
   test/delegated-allowance once their runs finish.
4. After merges: advance gitlink and manifest pin together (include WEB6 240854d476 after 51-55 are tested together);
   new limit numbers to Web6Site and WEB6 main once WEB4 is live.
