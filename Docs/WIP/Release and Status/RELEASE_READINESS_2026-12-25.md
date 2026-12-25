# Release readiness, Friday 25 December 2026

Prepared 24 December by reading GitHub, the repository and production's non-secret settings. Nothing was built,
tested or changed. One look at GitHub per pull request; states move, so recheck a pull request before merging it.

## Rule before any release from Development

Development does not yet contain all production changes; merge the release back first. No production release
from Development until `merge/release-to-development-unbuilt` is in it.

Also check before that release: `UniqueAvatarNames` on all 7 API services in production and staging (False on
24 December).

## Merge order

1. **Checks that block everything else:** [709](https://github.com/NextGenSoftwareUK/OASIS/pull/709) (Security Scan,
   `validate`), [708](https://github.com/NextGenSoftwareUK/OASIS/pull/708) (MongoDB integration),
   [790](https://github.com/NextGenSoftwareUK/OASIS/pull/790) and [794](https://github.com/NextGenSoftwareUK/OASIS/pull/794)
   (secret scan), [668](https://github.com/NextGenSoftwareUK/OASIS/pull/668) (offline coverage run).
2. **Submodules, parents before stacks.** Core: 73, then 60, then 77 and 79; 58 before 80. OGEngineClient: 19 before 20.
   OCHAIN: Core 61, STAR-ODK 49 and WEB6 73 before OASIS 739.
3. **OASIS, after the submodule it pins has merged** (repoint the gitlink and Railway manifest each time):
   772 (Core 73), then 738 (Core 60), then 796 (Core 79) and 789 (Core 77).
4. **OASIS stacks:** 640 before 691; 596, 620, 621, 628 in that order; 780 before 787; 734 before 798; 800 before 801;
   633 before 637, then 639.
5. **After deployment:** WEB6 79 (needs the OASIS and STAR-ODK routes live).

Pull requests that move the same gitlink conflict with each other: merge them one at a time.

## Known failures and where they are fixed

| Check | Fix |
|---|---|
| Security Scan, `validate` (YamlDotNet advisory) | OASIS 709 |
| Provider Integration (MongoDB), concurrent save test | OASIS 708 |
| `gitleaks` in OASIS | OASIS 790 / 794 |
| `gitleaks` in submodules | Cause not checked |
| Code Quality (ledger tests project) | OASIS 781 |
| Solution Integrity | OASIS 775 |
| STAR sign-in tests | Test setup fix queued with Tess |
| `ledger`, `coverage` | No fix identified in this pass |

Development itself failed Code Quality (missing `PaidOverageConsentRules`), STAR sign-in tests and Solution
Integrity on its last full run (commit `2747f09b99`, 23 December). Their fixes are in the table below (781, 775 and the
queued STAR test setup fix); land them before cutting the release.

"Ready" below means: not a draft, no conflict reported, nothing running, and no failing check other than those with a
fix listed above. It does not mean reviewed. Review status is in its own section. A failure with a known name can still
have a second cause; only 640, 648, 650, 668 and 691 had their logs read (650 has a fault of its own: two ONODE unit
tests in `ledger`).

## One variable to add before deploying

Production WEB4 has neither `OASIS_WEB6_BASE_URL` nor `OASIS.Web6.Web6BaseUrl`, so the ask route would report that it
is not configured. Add on the **WEB4 OASIS API** service, production environment (not yet applied):

```
OASIS_WEB6_BASE_URL=https://api.web6.oasisomniverse.one
```

Staging WEB4 is also missing it; its value is `https://staging.api.web6.oasisomniverse.one`.

## Review status

From the Security reports in OASISDocs as of 24 December 04:22 (commit `1802122`). A result applies to the commit that
was reviewed; check the pull request has not moved since. Details are in the private reports.

| Pull request | Status |
|---|---|
| OASIS 774, Core 74, STAR-ODK 56 | Cleared on code |
| OASIS 800, STAR-ODK 60, Core 81, ONODE Core 38, WEB6 79 | Cleared once CI passes |
| OASIS 801 (with its Core change) | Cleared once one remaining item and its test are in and CI passes |
| OGEngineClient 19 | Code cleared; merge once build and tests pass, pin only after 801 is deployed |
| OASIS 739, Core 61 | Not cleared to merge yet |
| OASIS 792 | Not cleared yet |
| OASIS 711 and the external sign-in Core change | Rechecked; items remain before sign-in is switched on |
| Every other pull request listed here | No review report found |

## Settings and defaults: Development against production

Basis: `master` as the code production runs, `OASIS_DNA.json` defaults, and production's `OASIS_DNA_JSON` read on
24 December. A key production does not name takes the C# default when the new code deploys. HyperDriveMode is already
`OASISHyperDrive2` in production (WEB4, WEB6, WEB7). Single sign-on (`Security.Oidc.Enabled`) is off and stays off.

| Setting production does not name | Default that applies | Effect on release |
|---|---|---|
| `Competition.MaxScoreGainPerDay` | 500 | Daily gain limit per player on non-karma boards |
| `Messaging.MaxSendsPerMinute` / `PerDay` / `MaxGroupInvitesPerDay` | 60 / 5000 / 200 | Sending limits |
| `NFT.MaximumNumberToMint` | 1024 | Larger mint requests are refused |
| `ONET.AllowOpenNodeRegistration` | false | Nodes cannot register without a key |
| `ONET.BootstrapApiKey` | empty | Node does not send its advertised address |
| `Security.TrustedProxyNetworks` | private and loopback ranges | Changes how the client address is worked out |
| `Security.Oidc` code lifetime, clients, hub origins, signing keys | 60 s, none | None while single sign-on is off |
| `SubscriptionConfig.AllowedReturnOrigins` | OASIS site origins | Stripe return addresses elsewhere are refused |
| `Web6.Web6BaseUrl` | empty | **The ask route reports it is not configured** unless `OASIS_WEB6_BASE_URL` is set (not checked) |
| `Web8.AllowDevelopmentMeshEndpoints` | false | Development mesh addresses refused |
| `Web6.VaultKey` (absent on WEB4, WEB7) | empty | WEB6 itself has it; it refuses to start without one |
| `Security.RecordIdKey` (absent on WEB7) | empty | Features needing it refuse to record. Present on WEB4 and WEB6 |

WEB5 and WEB8 to WEB10 lack a similar number of keys (14 to 15); their names were not listed.
`Scripts/DnaSync/railway-dna-sync.js --env production` (dry run) shows the counts.

Also differing:
- Chain provider defaults (Aptos, TRON, Hedera, NEAR, Base and others) are now empty instead of public mainnet
  endpoints. A provider whose DNA does not name its endpoint will no longer reach mainnet by default.
- `Security.UniqueAvatarNames` is removed.
- `Email.PasswordResetReturnHosts` differs between the two templates; production's own value applies.
- Existing leaderboards start empty if 796 is included.
- OASIS 650 (HyperDrive 2 as default) is not yet on Development.

## Open pull requests aimed at Development, and stacks on them

### OASIS (115)

**A. Ready apart from known failures (14)**

- [596](https://github.com/NextGenSoftwareUK/OASIS/pull/596): 1 cancelled
- [621](https://github.com/NextGenSoftwareUK/OASIS/pull/621): 1 cancelled
- [628](https://github.com/NextGenSoftwareUK/OASIS/pull/628): 1 cancelled
- [632](https://github.com/NextGenSoftwareUK/OASIS/pull/632): 1 cancelled
- [638](https://github.com/NextGenSoftwareUK/OASIS/pull/638): 1 cancelled
- [640](https://github.com/NextGenSoftwareUK/OASIS/pull/640): 1 cancelled
- [646](https://github.com/NextGenSoftwareUK/OASIS/pull/646): 1 cancelled
- [648](https://github.com/NextGenSoftwareUK/OASIS/pull/648): description names David: check ACTIONS-FOR-DAVID; 1 cancelled
- [649](https://github.com/NextGenSoftwareUK/OASIS/pull/649): 1 cancelled
- [668](https://github.com/NextGenSoftwareUK/OASIS/pull/668): 1 cancelled
- [674](https://github.com/NextGenSoftwareUK/OASIS/pull/674): 1 cancelled
- [685](https://github.com/NextGenSoftwareUK/OASIS/pull/685): 1 cancelled
- [691](https://github.com/NextGenSoftwareUK/OASIS/pull/691): 1 cancelled
- [708](https://github.com/NextGenSoftwareUK/OASIS/pull/708): 1 cancelled

**B. Also fails checks that fail on Development, with no fix identified (3)**

- [650](https://github.com/NextGenSoftwareUK/OASIS/pull/650): description names David: check ACTIONS-FOR-DAVID; 2 cancelled; also ledger
- [709](https://github.com/NextGenSoftwareUK/OASIS/pull/709): also Solution Integrity, coverage
- [740](https://github.com/NextGenSoftwareUK/OASIS/pull/740): also Solution Integrity

**C. Fails other checks: read before merging (7)**

- [613](https://github.com/NextGenSoftwareUK/OASIS/pull/613): 1 cancelled; fails MapLibre, Mapbox, WRLD3D and GO Map providers (controlled tests), Shared maps, Google Maps and HERE (recorded vendor responses)
- [620](https://github.com/NextGenSoftwareUK/OASIS/pull/620): 1 cancelled; fails dragonfly-native-cql / restart
- [639](https://github.com/NextGenSoftwareUK/OASIS/pull/639): after #637; fails check, manifests-and-contracts
- [659](https://github.com/NextGenSoftwareUK/OASIS/pull/659): fails Provider Integration (MinIO)
- [670](https://github.com/NextGenSoftwareUK/OASIS/pull/670): 13 cancelled; fails Provider Integration (ArangoDB), Provider Integration (ArcadeDB), Provider Integration (Chroma), Provider Integration (ClickHouse) and 32 more
- [757](https://github.com/NextGenSoftwareUK/OASIS/pull/757): 3 cancelled; fails concurrency-groups
- [772](https://github.com/NextGenSoftwareUK/OASIS/pull/772): 2 cancelled; fails integration, manifests-and-contracts, validate-npm-package

**D. Needs Development merged in (conflicts) (19)**

[560](https://github.com/NextGenSoftwareUK/OASIS/pull/560), [643](https://github.com/NextGenSoftwareUK/OASIS/pull/643), [651](https://github.com/NextGenSoftwareUK/OASIS/pull/651), [676](https://github.com/NextGenSoftwareUK/OASIS/pull/676), [678](https://github.com/NextGenSoftwareUK/OASIS/pull/678), [681](https://github.com/NextGenSoftwareUK/OASIS/pull/681), [683](https://github.com/NextGenSoftwareUK/OASIS/pull/683), [711](https://github.com/NextGenSoftwareUK/OASIS/pull/711), [712](https://github.com/NextGenSoftwareUK/OASIS/pull/712), [732](https://github.com/NextGenSoftwareUK/OASIS/pull/732), [734](https://github.com/NextGenSoftwareUK/OASIS/pull/734), [737](https://github.com/NextGenSoftwareUK/OASIS/pull/737), [738](https://github.com/NextGenSoftwareUK/OASIS/pull/738), [777](https://github.com/NextGenSoftwareUK/OASIS/pull/777)

- [552](https://github.com/NextGenSoftwareUK/OASIS/pull/552): description names David: check ACTIONS-FOR-DAVID
- [558](https://github.com/NextGenSoftwareUK/OASIS/pull/558): description names David: check ACTIONS-FOR-DAVID
- [637](https://github.com/NextGenSoftwareUK/OASIS/pull/637): after #633; description names David: check ACTIONS-FOR-DAVID
- [675](https://github.com/NextGenSoftwareUK/OASIS/pull/675): 1 cancelled
- [728](https://github.com/NextGenSoftwareUK/OASIS/pull/728): 1 cancelled

**E. CI running or not run (18)**

- [592](https://github.com/NextGenSoftwareUK/OASIS/pull/592): 1 running
- [655](https://github.com/NextGenSoftwareUK/OASIS/pull/655): no checks
- [727](https://github.com/NextGenSoftwareUK/OASIS/pull/727): description names David: check ACTIONS-FOR-DAVID; 76 running
- [729](https://github.com/NextGenSoftwareUK/OASIS/pull/729): description names David: check ACTIONS-FOR-DAVID; 2 running
- [730](https://github.com/NextGenSoftwareUK/OASIS/pull/730): 2 cancelled; 1 running
- [733](https://github.com/NextGenSoftwareUK/OASIS/pull/733): 68 running
- [735](https://github.com/NextGenSoftwareUK/OASIS/pull/735): 82 running
- [736](https://github.com/NextGenSoftwareUK/OASIS/pull/736): 71 running
- [753](https://github.com/NextGenSoftwareUK/OASIS/pull/753): 2 running
- [760](https://github.com/NextGenSoftwareUK/OASIS/pull/760): 32 running
- [762](https://github.com/NextGenSoftwareUK/OASIS/pull/762): 85 running
- [774](https://github.com/NextGenSoftwareUK/OASIS/pull/774): description names David: check ACTIONS-FOR-DAVID; 78 running
- [775](https://github.com/NextGenSoftwareUK/OASIS/pull/775): 4 cancelled; 30 running
- [780](https://github.com/NextGenSoftwareUK/OASIS/pull/780): 74 running
- [783](https://github.com/NextGenSoftwareUK/OASIS/pull/783): 69 running
- [784](https://github.com/NextGenSoftwareUK/OASIS/pull/784): 3 running
- [788](https://github.com/NextGenSoftwareUK/OASIS/pull/788): 70 running
- [792](https://github.com/NextGenSoftwareUK/OASIS/pull/792): 64 running

**F. Draft (54)**

[656](https://github.com/NextGenSoftwareUK/OASIS/pull/656), [657](https://github.com/NextGenSoftwareUK/OASIS/pull/657), [658](https://github.com/NextGenSoftwareUK/OASIS/pull/658), [660](https://github.com/NextGenSoftwareUK/OASIS/pull/660), [661](https://github.com/NextGenSoftwareUK/OASIS/pull/661), [663](https://github.com/NextGenSoftwareUK/OASIS/pull/663), [665](https://github.com/NextGenSoftwareUK/OASIS/pull/665), [666](https://github.com/NextGenSoftwareUK/OASIS/pull/666), [725](https://github.com/NextGenSoftwareUK/OASIS/pull/725), [726](https://github.com/NextGenSoftwareUK/OASIS/pull/726), [741](https://github.com/NextGenSoftwareUK/OASIS/pull/741), [742](https://github.com/NextGenSoftwareUK/OASIS/pull/742), [743](https://github.com/NextGenSoftwareUK/OASIS/pull/743), [744](https://github.com/NextGenSoftwareUK/OASIS/pull/744), [745](https://github.com/NextGenSoftwareUK/OASIS/pull/745), [746](https://github.com/NextGenSoftwareUK/OASIS/pull/746), [747](https://github.com/NextGenSoftwareUK/OASIS/pull/747), [748](https://github.com/NextGenSoftwareUK/OASIS/pull/748), [749](https://github.com/NextGenSoftwareUK/OASIS/pull/749), [750](https://github.com/NextGenSoftwareUK/OASIS/pull/750), [751](https://github.com/NextGenSoftwareUK/OASIS/pull/751), [752](https://github.com/NextGenSoftwareUK/OASIS/pull/752), [754](https://github.com/NextGenSoftwareUK/OASIS/pull/754), [755](https://github.com/NextGenSoftwareUK/OASIS/pull/755), [756](https://github.com/NextGenSoftwareUK/OASIS/pull/756), [764](https://github.com/NextGenSoftwareUK/OASIS/pull/764), [766](https://github.com/NextGenSoftwareUK/OASIS/pull/766), [769](https://github.com/NextGenSoftwareUK/OASIS/pull/769), [771](https://github.com/NextGenSoftwareUK/OASIS/pull/771), [776](https://github.com/NextGenSoftwareUK/OASIS/pull/776), [778](https://github.com/NextGenSoftwareUK/OASIS/pull/778), [779](https://github.com/NextGenSoftwareUK/OASIS/pull/779), [781](https://github.com/NextGenSoftwareUK/OASIS/pull/781), [782](https://github.com/NextGenSoftwareUK/OASIS/pull/782), [785](https://github.com/NextGenSoftwareUK/OASIS/pull/785), [789](https://github.com/NextGenSoftwareUK/OASIS/pull/789), [790](https://github.com/NextGenSoftwareUK/OASIS/pull/790), [794](https://github.com/NextGenSoftwareUK/OASIS/pull/794), [795](https://github.com/NextGenSoftwareUK/OASIS/pull/795), [799](https://github.com/NextGenSoftwareUK/OASIS/pull/799)

- [556](https://github.com/NextGenSoftwareUK/OASIS/pull/556): 1 cancelled
- [739](https://github.com/NextGenSoftwareUK/OASIS/pull/739): asks for a review; 2 cancelled
- [759](https://github.com/NextGenSoftwareUK/OASIS/pull/759): 3 cancelled
- [761](https://github.com/NextGenSoftwareUK/OASIS/pull/761): 2 cancelled
- [763](https://github.com/NextGenSoftwareUK/OASIS/pull/763): 1 cancelled
- [765](https://github.com/NextGenSoftwareUK/OASIS/pull/765): 2 cancelled
- [767](https://github.com/NextGenSoftwareUK/OASIS/pull/767): 3 cancelled
- [770](https://github.com/NextGenSoftwareUK/OASIS/pull/770): 3 cancelled
- [773](https://github.com/NextGenSoftwareUK/OASIS/pull/773): description names David: check ACTIONS-FOR-DAVID; 1 cancelled
- [787](https://github.com/NextGenSoftwareUK/OASIS/pull/787): after #780
- [796](https://github.com/NextGenSoftwareUK/OASIS/pull/796): after #738
- [798](https://github.com/NextGenSoftwareUK/OASIS/pull/798): after #734
- [800](https://github.com/NextGenSoftwareUK/OASIS/pull/800): asks for a review
- [801](https://github.com/NextGenSoftwareUK/OASIS/pull/801): after #800


### Core (30)

**A. Ready apart from known failures (10)**

[44](https://github.com/NextGenSoftwareUK/OASIS-API-Core/pull/44), [56](https://github.com/NextGenSoftwareUK/OASIS-API-Core/pull/56), [58](https://github.com/NextGenSoftwareUK/OASIS-API-Core/pull/58), [69](https://github.com/NextGenSoftwareUK/OASIS-API-Core/pull/69), [70](https://github.com/NextGenSoftwareUK/OASIS-API-Core/pull/70), [73](https://github.com/NextGenSoftwareUK/OASIS-API-Core/pull/73), [75](https://github.com/NextGenSoftwareUK/OASIS-API-Core/pull/75)

- [43](https://github.com/NextGenSoftwareUK/OASIS-API-Core/pull/43): GitHub has not computed mergeability
- [55](https://github.com/NextGenSoftwareUK/OASIS-API-Core/pull/55): GitHub has not computed mergeability
- [59](https://github.com/NextGenSoftwareUK/OASIS-API-Core/pull/59): GitHub has not computed mergeability

**D. Needs Development merged in (conflicts) (1)**

[52](https://github.com/NextGenSoftwareUK/OASIS-API-Core/pull/52)

**E. CI running or not run (6)**

- [46](https://github.com/NextGenSoftwareUK/OASIS-API-Core/pull/46): no checks
- [53](https://github.com/NextGenSoftwareUK/OASIS-API-Core/pull/53): no checks
- [57](https://github.com/NextGenSoftwareUK/OASIS-API-Core/pull/57): 2 running
- [60](https://github.com/NextGenSoftwareUK/OASIS-API-Core/pull/60): 2 running
- [74](https://github.com/NextGenSoftwareUK/OASIS-API-Core/pull/74): 2 running
- [76](https://github.com/NextGenSoftwareUK/OASIS-API-Core/pull/76): 2 running

**F. Draft (13)**

[62](https://github.com/NextGenSoftwareUK/OASIS-API-Core/pull/62), [65](https://github.com/NextGenSoftwareUK/OASIS-API-Core/pull/65), [66](https://github.com/NextGenSoftwareUK/OASIS-API-Core/pull/66), [67](https://github.com/NextGenSoftwareUK/OASIS-API-Core/pull/67), [68](https://github.com/NextGenSoftwareUK/OASIS-API-Core/pull/68), [71](https://github.com/NextGenSoftwareUK/OASIS-API-Core/pull/71), [72](https://github.com/NextGenSoftwareUK/OASIS-API-Core/pull/72), [77](https://github.com/NextGenSoftwareUK/OASIS-API-Core/pull/77), [78](https://github.com/NextGenSoftwareUK/OASIS-API-Core/pull/78), [81](https://github.com/NextGenSoftwareUK/OASIS-API-Core/pull/81)

- [61](https://github.com/NextGenSoftwareUK/OASIS-API-Core/pull/61): asks for a review
- [79](https://github.com/NextGenSoftwareUK/OASIS-API-Core/pull/79): after #60
- [80](https://github.com/NextGenSoftwareUK/OASIS-API-Core/pull/80): after #58


### ONODE Core (8)

**A. Ready apart from known failures (1)**

[34](https://github.com/NextGenSoftwareUK/OASIS-ONODE-Core/pull/34)

**D. Needs Development merged in (conflicts) (1)**

[27](https://github.com/NextGenSoftwareUK/OASIS-ONODE-Core/pull/27)

**E. CI running or not run (1)**

- [36](https://github.com/NextGenSoftwareUK/OASIS-ONODE-Core/pull/36): 2 running

**F. Draft (5)**

[26](https://github.com/NextGenSoftwareUK/OASIS-ONODE-Core/pull/26), [31](https://github.com/NextGenSoftwareUK/OASIS-ONODE-Core/pull/31), [32](https://github.com/NextGenSoftwareUK/OASIS-ONODE-Core/pull/32), [35](https://github.com/NextGenSoftwareUK/OASIS-ONODE-Core/pull/35), [38](https://github.com/NextGenSoftwareUK/OASIS-ONODE-Core/pull/38)


### STAR-ODK (17)

**A. Ready apart from known failures (8)**

[27](https://github.com/NextGenSoftwareUK/STAR-ODK/pull/27), [46](https://github.com/NextGenSoftwareUK/STAR-ODK/pull/46), [47](https://github.com/NextGenSoftwareUK/STAR-ODK/pull/47), [50](https://github.com/NextGenSoftwareUK/STAR-ODK/pull/50), [53](https://github.com/NextGenSoftwareUK/STAR-ODK/pull/53), [56](https://github.com/NextGenSoftwareUK/STAR-ODK/pull/56)

- [42](https://github.com/NextGenSoftwareUK/STAR-ODK/pull/42): GitHub has not computed mergeability
- [48](https://github.com/NextGenSoftwareUK/STAR-ODK/pull/48): GitHub has not computed mergeability

**E. CI running or not run (2)**

- [58](https://github.com/NextGenSoftwareUK/STAR-ODK/pull/58): 2 running
- [59](https://github.com/NextGenSoftwareUK/STAR-ODK/pull/59): 2 running

**F. Draft (7)**

[40](https://github.com/NextGenSoftwareUK/STAR-ODK/pull/40), [51](https://github.com/NextGenSoftwareUK/STAR-ODK/pull/51), [54](https://github.com/NextGenSoftwareUK/STAR-ODK/pull/54), [55](https://github.com/NextGenSoftwareUK/STAR-ODK/pull/55), [57](https://github.com/NextGenSoftwareUK/STAR-ODK/pull/57), [60](https://github.com/NextGenSoftwareUK/STAR-ODK/pull/60)

- [49](https://github.com/NextGenSoftwareUK/STAR-ODK/pull/49): asks for a review


### WEB6 (9)

**A. Ready apart from known failures (3)**

[63](https://github.com/NextGenSoftwareUK/OASIS-WEB6/pull/63), [67](https://github.com/NextGenSoftwareUK/OASIS-WEB6/pull/67), [70](https://github.com/NextGenSoftwareUK/OASIS-WEB6/pull/70)

**D. Needs Development merged in (conflicts) (1)**

[66](https://github.com/NextGenSoftwareUK/OASIS-WEB6/pull/66)

**E. CI running or not run (1)**

- [72](https://github.com/NextGenSoftwareUK/OASIS-WEB6/pull/72): 2 running

**F. Draft (4)**

[76](https://github.com/NextGenSoftwareUK/OASIS-WEB6/pull/76), [78](https://github.com/NextGenSoftwareUK/OASIS-WEB6/pull/78), [79](https://github.com/NextGenSoftwareUK/OASIS-WEB6/pull/79)

- [73](https://github.com/NextGenSoftwareUK/OASIS-WEB6/pull/73): asks for a review


### OGEngineClient (6)

**A. Ready apart from known failures (2)**

[12](https://github.com/NextGenSoftwareUK/OGEngineClient/pull/12), [16](https://github.com/NextGenSoftwareUK/OGEngineClient/pull/16)

**F. Draft (4)**

[17](https://github.com/NextGenSoftwareUK/OGEngineClient/pull/17), [18](https://github.com/NextGenSoftwareUK/OGEngineClient/pull/18), [19](https://github.com/NextGenSoftwareUK/OGEngineClient/pull/19)

- [20](https://github.com/NextGenSoftwareUK/OGEngineClient/pull/20): after #19


### OASIS Hub (1)

**F. Draft (1)**

[9](https://github.com/NextGenSoftwareUK/OASIS-Omniverse-Hub/pull/9)


### ONODEManager (1)

**A. Ready apart from known failures (1)**

[14](https://github.com/NextGenSoftwareUK/ONODEManager/pull/14)

- The nightly pin full run (PR 824, `pin-full-run.yml`) only starts on its schedule once that file is on master; until then Tess (Claude) starts it by hand after a shared pin change (not before PR 831 is merged).
