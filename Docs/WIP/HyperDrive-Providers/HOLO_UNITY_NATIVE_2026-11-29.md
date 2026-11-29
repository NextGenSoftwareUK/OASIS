# Holo Unity native storage acceptance

## 2026-11-29 — Holo Unity actual constructor native acceptance started

Claim3a46d443 preserves peer473c0d0e. The portable wrapper now exposes canonical admin-discovered app-interface construction, preserving existing supplied-client/explicit-app constructors and HoloOASIS identity. A dedicated CI mode selects only two Unity wrapper native modes (26checks each plus key round trips), excludes accepted canonical/obsolete Desktop tests and the Desktop reference, and uses official pinned Holochain0.7.1 plus the provenance-verified shipped hApp. Android/player/device, multi-device gossip and all-interface gates remain separate. No acceptance credit until CI; baseline128/163, hash-bound registry109/128, retained recovery51/70.

Owned CI cleanup checks conductor teardown/closed admin port, removes exact fixture/native database/cache/ignored builds, uploads compact JSON only and removes the uploaded local receipt. Tracked bundled source executables remain in the hosted checkout until runner disposal; no laptop runtime/build/download/env/database/test output. The laptop ignored-output audit timed out before enumerating targets and deleted nothing; free space13.5GiB at last observation, temporary indexes0. Protected retained data/keys, shared caches and foreign builds were not removed. No shared Atlas operations,535/543/DNA/worker changes or new David action.

## First native build failure and scoped correction

CI46207791997failed before native cases because the real Unity/netstandard2.1 build exposed fourCS0122errors: IReadOnlySet<Guid> in two internal Core publication signatures. Coreaf798658a8ce72720e59565210bee6b53cec7a62changes only those four parameter type occurrences to the already-supported ISet<Guid>; all subset/membership/publication method bodies remain byte-identical. No polyfill, alternate publication path or shared CQL redesign. Paired parent Core gitlink and Railway manifest advance together for the failed-path rerun.

Failed artifact15288288573(935bytes,SHA256e98fb71ea3644ad9df4473bdb7414a98534ad26c686f84b34156b04bb814f7f7) verifies the official0.7.1conductor stopped, admin port absent, owned native fixture/cache and ignored outputs removed; no storage acceptance credit or laptop runtime. hApp SHA256ce6d1c1665f5fb489f18f672608c2dbc11840ec6497d9cf406df630c378f0b60 matches producer43908315482/artifact14248295747/source7e7051bc77e49b8fde8143ac3097232644c8ab24.
