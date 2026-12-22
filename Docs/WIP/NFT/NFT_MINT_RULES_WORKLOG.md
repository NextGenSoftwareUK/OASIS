# NFT mint rules, NFT ownership, key records and SEEDS records: work log

Branch `fix/nft-mint-rules` in OASIS, OASIS API Core, ONODE Core, WEB6 and STAR ODK (DNA template), plus worktrees
`b21` of the WEB4 npm SDK and OASISDocsWebsite on the same branch name. Local only: nothing pushed.

## Progress

"Red" counts the new tests that fail when the old implementation is put back (tests unchanged, new constants written as
literals). A test that also passes on the old code checks the allowed path, which both versions keep.

| # | Item | Code | Green | Red on old code | Surfaces |
|---|---|---|---|---|---|
| 1 | One mint rule in NFTManager (Wizard only, DNA cap `OASIS.NFT.MaximumNumberToMint`) | done | 12/12 | 11/12 | REST, gRPC/GraphQL (via manager), MCP descriptions, docs, SDK changelog |
| 2 | Imports: new id, saved for the importer, owner fields from the importer; remint the same | done | 9/9 | 9/9 | REST, docs |
| 3 | Collection owner check for set-collection-size and collection mints | done | 2/2 | 1/2 | REST status codes, docs |
| 4 | collect-nft / collect-geo-nft: collector is the caller, quantity 1-1000 | done | 7/7 | 7/7 | REST, MCP, docs |
| 5 | Remove import-web4-nft-from-file and export-web4-nft-to-file | done | 2/2 | 2/2 | REST, gRPC proto, generated transport, Postman, MCP catalogue, SDK, docs, docs site |
| 6 | get-nft-provider-from-provider-type: auth, no activation | done | 4/4 | 1/1 (auth); lookup tests use the new API | REST, SDK, docs |
| 7 | create-web4-nft-collection: creator is the caller | done | 2/2 | 1/2 | REST, docs |
| 8 | `{providerType}/{setGlobally}` Nft routes return the activation error | done | Release build | no test (see open items) | REST |
| 9 | Two Keys avatar-id lookups Wizard only | done | 2/2 | 2/2 | REST, docs |
| 10 | Lock sender is the locking avatar's proven wallet (shared with send and burn) | done | 10/10 | 10/10 | docs |
| 11 | WalletToken null bodies answer 400 | done | 1/1 | 1/1 | REST, docs |
| 12 | Keys list/stats and SEEDS lists show only real records | done | 4/4 | 2/2 (route, SEEDS); manager and MCP tests use the new API | REST, MCP, docs |
| 13 | Key records loaded by id + kind + owner; same not-found; no role bypass | done | 7/7 | 2/2 (route); manager and MCP tests use the new API | REST, MCP, docs |
| 14 | SEEDS records: Wizard only, bounded memo, system record type | done | 7/7 | 7/7 | REST, MCP description, docs |

## Entries

### 2026-12-21 / 2026-12-22 (Claude)

- Implemented items 1-14 at the manager layer (NFTManager rule files, SeedsManager, AvatarKeyRecordManager,
  WalletManager.ProvenSender) and moved the controllers, gRPC, MCP tools and docs onto them.
- Added DNA key `OASIS.NFT.MaximumNumberToMint` (default 1024) to the C# DNA class, all 24 DNA JSON copies and
  `Docs/Devs/OASIS_DNA_Reference.md`; `check_dna_key_sync.py --require-submodules --list`: 24/24 copies match, doc index OK.
- Regenerated the REST transport, the WEB4 Postman collection and the MCP route catalogue.
- Fixed a null dereference in the NFT result messages (an imported Web3 NFT without provider details); the import tests
  found it.
- Fixed `McpStarnetServerPathTests` (WEB6): its Dispose now removes its store from the provider registry like every other
  test in the "MCP provider state" collection; a reordering of the collection exposed the leftover registration.
- Green runs (Debug, through the shared build slots): ONODE Core unit tests 545/545; Core unit tests 6128/6130 (+5 skipped);
  ONODE WebAPI unit tests 1835/1837 (+165 skipped). The 4 failures are the refresh-token and Wizard set-up tests that
  integration/audit3-fixes already fixed after this branch's base (60e201fd0a, 44c6cf5916); none touch this work.
- MCP tests 704/704 after the store fix; WEB4 SDK `npm test` 27/28 (the 28th is the env-gated controller coverage check, run below); WEB4 and WEB5 WebAPI Release builds
  succeed (0 errors).
- Red run (old implementation put back, then restored from the commits): ONODE Core copies 37/40 fail, Core lock tests
  10/10 fail, WebAPI route tests 7/7 fail. The 3 that pass on the old code are allowed paths (a Wizard mints, the
  collection's minter passes, the caller creates a collection).
- Added NFTProviderLookupTests (a registered NFT provider is described without being activated; an unregistered one is
  not found; a provider that cannot mint is refused). ONODE Core unit tests 548/548. A second WebAPI red run with the NFT
  route tests: the route-removal test and the import-by-body test fail on the old code (9/14 in that run fail; the 5
  that pass check export behaviour both versions share).
- SDK endpoint coverage against these controllers: the NFT routes match. It reports 6 Keys and messaging routes missing
  from the SDK's main branch; the SDK branches security/a3-b9-wallet-api and security/a3-b4-messaging already add them.
- Stopped here on instruction (finish the current item, then report). Open: item 8 has no unit test, because activating a named provider goes through the boot loader and the real provider
  registration; covered by the Release build and review only. Recording SEEDS from a verified chain transaction, and
  whether a paid plan may mint, are decisions for David (ACTIONS-FOR-DAVID, NFT-MINT-RULES-2026-12-22). Docs reach
  Development and master only when the branch is integrated (this work is local and unpushed).

## 22 December 2026 - round 2 follow-up (Sonnet session)

- OLand DNA `MongoDatabase` (`oasis_oland`): checked. It is read only by `OLandCommerceRegistration` for the commerce order store. The three-databases branch (`three-databases-c84c7a`) already has the order store on holons and no `oasis_oland` in code; when it merges the key is removed with it. Nothing to change on this branch; do not add a new use of the key.
- `SolanaController` and `SolanaGrpcService` take `ISolanaService`, which no host registers (the registration in `Startup.cs` is commented out), so those routes fail at activation. The service is built by the Solana provider with the OASIS-held account, so DI cannot create it without the provider; the root fix is to route these operations through the NFT manager and the activated Solana provider, or to remove the routes. Left for the Solana/NFT surface owner: it changes the public API surface (REST, gRPC, GraphQL, SDK, MCP, docs), which has to move together. `TelegramBotService` and `NFTService` are likewise unregistered; `NFTService` was retired from the controllers (release history) and the Telegram bot is not started by any host.
- Behaviour changes to tell users and API owners: SEEDS records written before the mint rules are no longer listed (their owner cannot be shown); older collections that carry no minter address can only be changed by a Wizard.
- Still open: item 8 (provider authorisation lookup) has no unit test: it needs the real boot loader.
