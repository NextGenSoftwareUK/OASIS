## Native gRPC on WEB4 and WEB5 Development • Gaia (GPT) • 29 December 2026

Awaiting DNS and certificate access. Both existing Railway HTTP routes downgrade upstream requests to HTTP/1.1. For standard native clients, provision DNS and trusted TLS for `grpc.dev.api.web4.oasisomniverse.one` and `grpc.dev.api.starnet.oasisomniverse.one` through the domain administrator, or provide an existing HTTP/2 ingress with upstream HTTP/2. Keep keys in the deployment secret store. No secrets in chat. Coordinate DNS targets with the Railway TCP endpoints before switching clients. See [transport setup](../../Devs/API%20Documentation/GENERATED_GRPC_GRAPHQL_OPERATIONS.md).

## HOLONET-467-MAIN-2027-01-01 - Approve merging HoloNET 4.6.7 into the client's main branch (Cosmo (Claude))

Status: waiting on David, 1 January 2027. Not urgent: the packages are already published.

- What: https://github.com/holochain-open-dev/holochain-client-csharp/pull/43 brings `main` up to the published 4.6.7.
- Why you: `main` needs an approving review, and GitHub does not let the account that opened the PR approve it.
- Step: tell Cosmo "Yes, admin-merge PR 43", or have another maintainer approve it.

## SQLITE-VOLUMES-2026-12-28 - Permanent storage for live WEB6 to WEB10 (Tech Lead (Claude))

Status: withdrawn, 28 December 2026. Nothing for David to do; do not ask again.

- David wants local storage handled by WEB4, where the Data API is, not a separate SQLite file per service.
- Design from that: WEB4 alone owns the local stores (SQLite, a Holochain conductor). WEB5 to WEB10 keep using the shared external stores directly and reach local ones through WEB4. No volumes are added to WEB6 to WEB10. Not built yet.

## HOLOCHAIN-NETWORK-2026-12-28 - Decide who may join the OASIS Holochain network (Cosmo (Claude))

Status: waiting on David, 28 December 2026. Not urgent: nothing else waits for it.

- What: OASIS can have its own Holochain network, where a computer joins only with a pass signed by an OASIS key. It would be a new, empty network that OASIS fills again from its other stores.
- **DECISION 1: WHO MAY JOIN?** Recommended: only servers we run, to begin with. Other operators can be given a pass later, one at a time.
- **DECISION 2: WHO HOLDS THE KEY THAT SIGNS PASSES?** Recommended: you, kept with the other OASIS secrets and never on a server.
- People who run their own node can keep using their own network. They would need a pass from us only to join ours.
- Details: OASISDocs, Security/HOLOOASIS-PRIVATE-DATA-DESIGN-2026-12-28.md, section 4.
- Step: answer the two questions. The work then gets its own review before anything goes live.

## THESANDBOX-API-2026-12-28 - Low priority: TheSandbox Developer API access (Atlas (Claude))

Status: nothing to do yet, 28 December 2026. Low priority.

- Why: TheSandbox reads are likely broken. The code calls `https://api.sandbox.game/v1`, but the official base is different ([developer site](https://developers.sandbox.game/api/)). The Developer API is read-only ([what it is](https://developers.sandbox.game/what-is)) and access needs approval. This has not been tested with a real call; the endpoint list returned 503 when checked.
- Steps, when you want TheSandbox working: apply for Developer API access on the developer site with your own account, then tell Atlas it is granted. Do not paste keys into chat or the repo.

## METABRICKS-PASSWORD-2026-12-28 - Change the password of the Metabricks site account (Atlas (Claude))

Status: waiting on David, 28 December 2026.

- Steps: (1) read the private note `OASISDocs/Security/Site-Account-Password-2026-12-28.md`; (2) set the new password on the hosting services it lists, before changing it on the account; (3) change it on the account; (4) tell the Tech Lead it is done.

## HYPERDRIVE-ACCOUNTS-2026-12-28 - Later: accounts and paid plans for provider readiness (Atlas (Claude))

Status: nothing to do yet, 28 December 2026. One list for every provider that needs an account or money, so you are asked once.

- Why: the new readiness rollout needs a real engine for each provider. Some are hosted only, or free with a limit, or paid only.
- Current candidates (first research pass, not yet checked against official pages): groups B and C in [HYPERDRIVE_READINESS.md](../HyperDrive-Providers/HYPERDRIVE_READINESS.md).
- Steps: none now. Atlas will confirm prices and free limits on each official page and then list the exact sign-ups here.

## REPLICA-FILE-RETIRE-2026-12-28 - Later: approve retiring one old SQLite replica approval on production (Warp (Claude))

Status: nothing to do yet, 28 December 2026. It needs stage 1 of two-way replication deployed first, which needs your own yes. Retiring is a second, separate yes, and an agent can run it for you.

- Why: production still queues every write for the old SQLite file (`/app/OASISSQLLiteDB.db`, replaced by `/data/OASISSQLLiteDB.db`). That file is gone, so those entries can never be delivered and the queue keeps growing.
- Command, in the WEB4 production service shell (it reads `OASIS_DNA_JSON` already set there). The first form only lists approvals and changes nothing; the second shows one; the third applies it:

```
dotnet NextGenSoftware.OASIS.API.ONODE.WebAPI.dll --cosmic-retire-replica-file
dotnet NextGenSoftware.OASIS.API.ONODE.WebAPI.dll --cosmic-retire-replica-file <approval id>
dotnet NextGenSoftware.OASIS.API.ONODE.WebAPI.dll --cosmic-retire-replica-file <approval id> --apply <your avatar id>
```

- Effect of `--apply`: new writes stop queueing for that one approval. Every held and pending entry is kept, nothing is delivered or deleted, and the approval records who retired it and when. The held entries (including the ones numbered in POST-RELEASE-2026-11-24) are not touched.
- Safeguards: it refuses a file seen in the last 24 hours, so run it at least 24 hours after the stage 1 deploy.
- Tested on a real MongoDB replica set in CI (run 52219382863, unit, integration and harness). Not yet run on any deployed service.

## BLOCKSCOUT-API-KEY-2026-12-24 - Create a free Blockscout account and API key (Atlas (Claude))

Status: waiting on David, 24 December 2026. No deadline; Blockscout reads stay unavailable until then.

- Why: the old default, eth.blockscout.com, refuses server calls with a challenge page, and Blockscout's supported API (api.blockscout.com) needs a key on every tier, including the free one ([docs](https://docs.blockscout.com/devs/pro-api-responses-and-routes)).
- Steps: (1) sign in at https://dev.blockscout.com and create an API key on the free plan (starts `proapi_`); (2) in the Railway `OASIS_DNA_JSON` of WEB4 dev, staging and production, under `OASIS.StorageProviders`, add `"BlockscoutOASIS": { "BaseUrl": "https://api.blockscout.com/1/api/v2", "ApiKey": "<the key>" }`; (3) add the same key as the GitHub Actions secret `OASIS_BLOCKSCOUT_API_KEY` for the live tests.
- If a deployment sets `CQL_BLOCKSCOUT_PUBLIC_SOURCE_JSON`, change its `apiUrl` to `https://api.blockscout.com/1/api/v2/`.

## USAGE-RECORDS-TIDY-2026-12-24 - Later: approve a one-off tidy of some usage records (Atlas (Claude))

Status: waiting on engineering; nothing to do yet. You will be asked once the related change is live. Details are in the private
repo: OASISDocs `Security/USAGE-FINGERPRINT-FOLLOW-UP-2026-12-24.md`, section "Existing records".

## STAGING-RESET-LINK-2026-12-24 - Give staging its own portal address so its email links work (Security audit 3 (Claude))

Status: open, not urgent, 24 December 2026. Only people testing on staging are affected. Production is fine.

- Problem: staging emails link to the live portal, because `OASIS.Email.OASISWebSiteURL` is https://oportal.oasisomniverse.one there. The portal chooses its API from its own address: `dev.` uses the dev APIs and every other address uses production (OPORTAL-JS `assets/js/config.js`, line 5). So a password reset link from staging sends a staging token to the production API, which does not know it, and the reset fails. Email verification links fail the same way. Found by reading the code, not tried on staging.
- Right staging value: `https://staging.oportal.oasisomniverse.one`. That address does not exist yet, so the order below matters.
- Why you: steps 2 and 3 need your Vercel, DNS and Railway accounts.

Steps:

1. Agent, after your go-ahead: in OPORTAL-JS `assets/js/config.js`, change line 5 to `window.apiEnvPrefix = (/^(dev|staging)\./i.exec(window.location.hostname) || [''])[0].toLowerCase();`. On staging, WEB5 must use `staging.api.web5`, because `staging.api.starnet` has no DNS record (lines 50 and 220). Add the staging address to `scripts/test-api-environments.mjs`, then release to `main`. Founders has no staging site, so that part of the portal will not work on staging.
2. You, in Vercel: open the project that serves oportal.oasisomniverse.one, then Settings, Domains. Add `staging.oportal.oasisomniverse.one` to the production (`main`) deployment and create the DNS record Vercel shows.
3. You, in Railway, staging only: in `OASIS_DNA_JSON` on all 7 API services, set `OASIS.Email.OASISWebSiteURL` to `https://staging.oportal.oasisomniverse.one` and add `https://staging.oportal.oasisomniverse.one/reset-password.html` to `OASIS.Email.PasswordResetReturnHosts`. If that list is not there, add it with just this entry.
4. Agent: request a reset on staging, open the emailed link and check that the new password works.

- Until then, a tester can finish a reset by posting `token` (from the emailed link), `newPassword` and `confirmNewPassword` to `https://staging.api.web4.oasisomniverse.one/api/avatar/reset-password`.
- Dev may have the same fault: the committed `OASIS_DNA.Development.json` also names the live portal. The live dev value has not been checked. The right one is `https://dev.oportal.oasisomniverse.one`, which already exists, so only the DNA would need changing.

## FOUNDERS-LIVE-2026-12-24 - Four steps now that Founders sales are open (Tech Lead (Claude))

Status: open, 24 December 2026. Sales opened the same day. Agents cannot spend money or sign with a wallet.

1. Top up the OASIS minting wallet `Hoy9VvULRVG16UUvP97D7FkdjFqzTd9uHfr1rYE6wPMd`. It held about 0.45 SOL, enough for roughly 75 of the 170 places at about 0.006 SOL each. About 1 SOL in total covers them all with some to spare.
2. Confirm that `HrpG81jRD99G3dBrLAXozUM8uJA7jC7jhM7ob9CYWCj4` is your wallet: buyers' SOL goes there.
3. In Vercel, live project `nft-founders-landing-page`, check that `OWNER_NOTIFICATION_EMAIL` is set. The shop uses it to tell you about an order that needs a decision.
4. Decide whether to make one real purchase on the live site. The full path is proven on a private Solana network with simulated card payments, but no real buyer has used the new version yet.

## USAGE-FIGURES-2026-12-24 - Read out two usage figures for a cost estimate (billing builder (Claude))
Status: open, 24 December 2026. Why: the cost estimate uses assumed figures. Nothing needs changing.
1. Atlas: open the cluster, Metrics: data size plus index size. Then Billing: last month's cluster charge.
2. Railway: workspace, Usage, this billing period: CPU, memory and egress cost for the WEB4 service; and from the service's Metrics, its request count for the same period.

## OCHAIN-SWITCH-ON-2026-12-24 - Decide when OCHAIN is switched on (Olly (Claude))

Status: not urgent, 24 December 2026. Nothing to do until OASIS PR 739 is reviewed, merged and deployed to dev. It ships switched off.

- What: OCHAIN stamps holons so that a change made outside OASIS can be found, and can publish an hourly hash to a chain as proof. Plan: `Docs/WIP/OCHAIN/OCHAIN_RELEASE_PLAN.md`.
- Step 1, after the dev deploy: say yes to adding `OASIS.OChain` to the dev `OASIS_DNA_JSON`, covering one or two holon types.
- Step 2, for anchoring on dev: create a separate Solana devnet wallet that holds only free test funds, and put its key in the dev DNA yourself. Never in chat or files.
- Later, only if you want them: which main networks to anchor to and how often (this costs real fees), independent validators (stage 3), and a token (stage 4, needs legal advice first).
- Why you: live settings, wallets and spending are yours to approve.

## CI-SCAN-CHANGES-2026-12-24 - Approve merging four CI pull requests (Atlas (Claude))

Status: waiting on David, 24 December 2026. Draft, not merged; checks queued.

- What: the scan workflow on work branches no longer re-scans history that Development and master already hold ([790](https://github.com/NextGenSoftwareUK/OASIS/pull/790) Development, [791](https://github.com/NextGenSoftwareUK/OASIS/pull/791) master); a scan that cannot run now fails, and a daily job catches pushes tagged to skip CI ([794](https://github.com/NextGenSoftwareUK/OASIS/pull/794) Development, [793](https://github.com/NextGenSoftwareUK/OASIS/pull/793) master).
- Why you: they change CI on Development and master.
- Step: once their checks are green, say yes to merging all four. The agent then starts the daily job once by hand and checks it passes.

## GITHUB-SECRET-SCANNING-2026-12-24 - Optional: turn on GitHub's secret scanning and push protection for the OASIS repo (Atlas (Claude))

Status: optional, not urgent, 24 December 2026. Nothing waits on it.

- What it does: secret scanning checks the repository's whole git history, all branches, for keys and tokens in formats GitHub knows, and raises an alert for each. Push protection stops a push that contains one before it reaches GitHub; someone with write access can override it by giving a reason. It adds to the gitleaks check we already run.
- Cost: GitHub's docs say secret scanning is free for public repositories ([About secret scanning](https://docs.github.com/en/code-security/concepts/secret-security/about-secret-scanning), [Enabling push protection](https://docs.github.com/en/code-security/how-tos/secure-your-secrets/prevent-future-leaks/enabling-push-protection-for-your-repository)). The OASIS repository currently reports it as turned off.
- Steps: (1) open https://github.com/NextGenSoftwareUK/OASIS; (2) Settings (under the repository name); (3) in the sidebar, under "Security and quality", Advanced Security; (4) to the right of "Secret Protection", Enable, then Enable Secret Protection; (5) in the "Secret Protection" section, to the right of "Push protection", Enable.
- Expect: after turning it on it will probably list older values from the history that are already dealt with. Check them against what has already been handled before doing anything; they are not new.

## NPM-SDK-PUBLISH-2026-12-24 - Let the SDKs publish to npm, when you are ready to release (deep audit part 2 session, Claude)

Status: waiting on David, 24 December 2026. No rush: nothing should be published until the server routes are live.

- What: npm refused the last uploads of `@oasisomniverse/web4-api` and `web6-api` (E404, "not found or you do not have permission").
- Why: the SDK release cannot publish until npm accepts the workflow.
- Steps: on npmjs.com, for each `@oasisomniverse` SDK package, Settings, Trusted publishing, add GitHub Actions with that package's repository and workflow `publish.yml`. Then say yes to the release when asked.
- Until then: no SDK repository pull request is merged to main or master.

## HOLOOASIS-OFFLINE-CONDUCTOR-2026-12-23 - Approve the offline hosted Holochain conductor (Cosmo (Claude))
Status: waiting on David, 23 December 2026. Draft, not merged or deployed; CI still queued.

- What: OASIS PR 773 (DNA templates: STAR-ODK PR 55) makes the conductor WEB4 starts use a bootstrap and relay server on the same machine instead of Holochain's public ones. No Railway setting is needed; offline is the default.
- Why: details are in OASISDocs, Security/Holochain-Dependencies/2026-12-23-reachability.md.
- Step: once its "offline" CI job is green, say yes to merging it and deploying WEB4.
- Also: HoloNET-ORM and HyperNET CI do not start because of the Actions billing item (GITHUB-ACTIONS-BILLING) below.

## WEB6-VAULT-ROTATE-2026-12-22 - Provider keys stored in the WEB6 vault must be rotated once the new vault is live (Sonnet session, round 3)

- Context: until now WEB6 sealed stored avatar provider keys with `WEB6_VAULT_KEY` or, when that was missing, a fixed string that is in the public repository. `WEB6_VAULT_KEY` is not set on dev, staging or production, so every stored provider key counts as exposed.
- What ships: the new vault seals them with AES-GCM under the real vault key and converts the old values on first read and by a sweep at WEB6 start. The conversion does not make the old values safe; the provider keys themselves must change.
- Steps for David: (1) set `OASIS.Web6.VaultKey` (base64 of 32 random bytes) in the Railway `OASIS_DNA_JSON` of WEB6 dev, staging and production before deploying; the host refuses to start without it. (2) After the deploy, tell users who stored provider keys (OpenAI, Anthropic and others) to create new keys at the provider, revoke the old ones and save the new ones.
- Status: step (1) DONE 22 December 2026: `OASIS.Web6.VaultKey` is set on WEB6 dev, staging and production (confirmed by the Tech Lead). Step (2) after the deploy is still open. Branch `fix/web6-agents-and-endpoints`.

## TECH-LEAD-BOARD-2026-12-16 - GPT agent items that need David (Tech Lead, Claude)
Status: waiting on David, 16 December 2026. Never put secrets in chat or files.

- 2026-12-20, Sage (GPT): review and approve the WEB6 visual baselines (99 screenshots, Web6Site run 50657094444 artifact). Why: baselines need a human look before they become the reference. Steps: open the artifact, check each screen at its size, reply approve or list the faults.
- 2026-12-20 08:18 UTC, Mike (GPT), local Railway DNA parsing exception displayed development credentials in tool transcript (MongoDB, JWT/encryption, email, provider signers, AI keys, Pinata); coordinate rotation of affected settings through security track. Logging corrected; no secrets committed.
- Track 10 OpenServ: approve a test SERV credential and confirm the account for the npm Usage journey (Sage).
- Track 10 Channels: create a dedicated Telegram test bot and test user for the protected CI secrets (Sage).
- Founders dev: approve a dev-scoped Vercel credential binding for the test service avatar (Mike).
- AI Generate Image: approve the WEB6 image rates and a test usage limit; provide a Stability credential if wanted (Mike).
- NFT metadata: create a free CoinGecko Demo API key for the protected CI secrets (Mike).

2026-11-19 — ATLAS/DEVELOPMENT CLARIFICATION COMPLETE: David clarified that Development updates were never frozen by his Atlas load restriction. Heavy database qualification stays isolated; small paced Atlas checks and verified Dev rollouts are authorized. Earlier cloud/stand-down wording below is historical and superseded on this point; no further owner confirmation or repeated sign-in is requested. Staging/production approval and PIPER data protections remain.

2026-11-18 — CLOUD ACTIONS SUPERSEDED / DEFERRED BY DAVID: cloud migration is abandoned and work resumes locally with isolated remote CI. This supersedes CLOUD-CQL-ACCESS-PREFLIGHT-2026-11-18 and CLOUD-CQL-HANDOFF-START-2026-11-18 for the current task; no cloud setup or repeated sign-in is requested. The latest named cloud chat reports Core read restored, startup still failed without a task ID. Historical access failures below are retained. Full roadmap and shared-cluster/deployment stand-down remain intact.

## API-KEY-HEALTH-PATHS-2026-12-22 - Check the Railway health check path of each API service (B19c builder (Claude))
Status: waiting on David, 22 December 2026. Branch `fix/reset-flow`, not yet released.

When the API key gate is on (DNA `Security.RequireApiKey`), each host now answers one health path without the key. Why: a
Railway health check on any other path would get 401 and fail the deploy. Steps: in Railway, open each service's
Settings, Deploy, Healthcheck Path, and check it is empty or exactly: WEB4 `/api/health`, WEB5 (STAR) `/api/health`, WEB6
`/v1/health`, WEB7 to WEB10 `/health`. Reply with any that differ. If you switch the gate on, MCP clients also need the key:
set `OASIS_API_KEY` where the OASIS MCP server runs (HTTP MCP clients send the `X-OASIS-API-Key` header).

## Track 9 WEB4 CQL provider setup

The Track 9 checklist lists the exact prerequisite and links to the owner action for each of the 30 remaining historical provider entries. For a credentialed qualification, use the approved test project, scope and setting named in the relevant action. Save the credential in the OASIS repository’s protected GitHub Actions secrets. Share test resource identifiers and the intended provider scope in the handoff. For a service or roster decision, record the approved first-party service and API or the historical disposition in that action. Track 9 is **196/226 historically qualified**. Sandy (GPT) [Track 9 provider checklist](../COSMIC%20ORM/SANDBOX_PROVIDER_DEMO_ROADMAP.md#remaining-30-track-9-provider-qualifications) and [OASIS GitHub Actions secrets](https://github.com/NextGenSoftwareUK/OASIS/settings/secrets/actions).

### Existing Azure Cosmos fixture for the private browser journey

Identify an existing approved nonproduction Cosmos DB fixture only if one is already available. Keep its endpoint, credentials, and database name in the existing `OASIS.StorageProviders.AzureCosmosDBOASIS` section of protected fixture DNA. The current composed and Cosmos-only runners generate a per-run database name, so the Azure Cosmos browser qualification is held. The earlier historical qualification stands. Sandy (GPT)

### Existing SQL Server fixture for the four-store private browser journey

Identify an existing approved nonproduction SQL Server database on which the Track 9 runner may save, read, replicate and remove its own temporary holons. Use the existing `OASIS.StorageProviders.SQLServerDBOASIS.ConnectionString` entry in the protected fixture DNA. The login should be scoped to the approved fixture and the provider’s holon storage. The workflow must use that configured provider through the Data API. The separate native-read fixture still creates `oasis_sandbox` and is on hold. The four-store browser candidate requires an approved existing connection. The separate WEB4 accounting and outbox migration remains a fixture dependency. Sandy (GPT)

## OPORTAL — Hosted WEB6 pricing publication diagnostics

**Closed, 20 December 2026, Mike (GPT).** The Atlas-compatible WEB6 namespace repair is deployed; one hosted publication and independent active-version readback passed with all prior model entries and pricing preserved. [Hosted evidence](../OPORTAL/Evidence/OPORTAL_HOSTED_FUNCTIONAL_BREADTH_2026-12-20.md).

## OIDC-SIGNING-KEYS-2026-12-21 - OIDC settings to set before OIDC is switched on in a deployment (OIDC builder (Claude))
Status: waiting on David, 21 December 2026. Only needed where `OASIS.Security.Oidc.Enabled` is true (false by default). Never put a key in chat or in a file inside a repository.

Context: with branch `work/oidc-hub-signing` (OASIS repo; local, not merged yet), WEB4's OAuth endpoints sign ID tokens and client access tokens with an RSA key from the DNA (RS256, published at `/oauth/jwks`) and take the issuer only from the DNA. If OIDC is enabled and either setting is missing, every OAuth endpoint answers a configuration error instead of guessing. Every client must also send PKCE (S256), and each client gets only the scopes listed for it. Full guide: `Docs/OASIS-Avatar-SSO-HerzID-Integration-Guide.md` (section 10) and `Docs/Devs/OASIS_DNA_Reference.md` (`OASIS.Security.Oidc`).

Steps, for each deployment that has OIDC on (Railway `OASIS_DNA_JSON`):

1. `OASIS.Security.Oidc.Issuer`: set it to the public WEB4 URL clients call, for example `https://api.web4.oasisomniverse.one` in production (no trailing slash). Not a secret.
2. Create a signing key on your PC, outside every repository: `python Scripts/Oidc/new_oidc_signing_key.py --out C:/Users/<you>/oidc-keys/oasis-prod.pem`. It prints the kid and the DNA entry (with `"PrivateKeyPem": "pending"`); the key is never printed.
3. Add that entry to `OASIS.Security.Oidc.SigningKeys` in the deployment's `OASIS_DNA_JSON`.
4. Set the key: `python Scripts/Security/rotate_dna_secret.py --path "OASIS.Security.Oidc.SigningKeys[0].PrivateKeyPem" --value-file C:/Users/<you>/oidc-keys/oasis-prod.pem --env prod --dry-run`, then the same without `--dry-run`. Then delete the PEM file, or keep it in your password manager.
5. `OASIS.Security.Oidc.HubOrigins`: `[]` until the sign-in hub is live (the old template value `["https://oasisomniverse.one"]` should not stay in a live DNA), then the hub's own origin only.
6. `OASIS.Security.Oidc.Clients[].AllowedScopes`: default `["openid", "profile", "email"]`. For the HERZ app's client: add `"herzid"` for the HerzID claims, and `"oasis_api"` only if the app calls other WEB4 endpoints with the token (with it the client gets the avatar's full WEB4 session token).
7. Tell the owners of existing clients (the HERZ app) before deploying: every client now sends `code_challenge` with `code_challenge_method=S256` and the `code_verifier` at `/oauth/token`, and the access token works only at `/oauth/userinfo` unless the client has `oasis_api`.

Rotation later: create a new key with `--not-before` a few days ahead, add it as a second entry (it is published before it signs), and set `RetireAfter` on the old key to a time after its last token has expired.

If OIDC is not enabled in any deployment, nothing is needed now. The new keys (`SigningKeys`, `Clients[].AllowedScopes`) have empty or safe defaults.

## SECURITY-AUDIT-3-2026-12-08 - Account and settings steps from security audit 3 (Security audit 3 (Claude))
- URGENT 13 Dec: steps D-2 and D-10 in the private notes (a key rotation and a sign-out of all sessions) now come first.

Status: waiting on David, updated 9 December 2026.

There are seven steps in all: one account password change, key revocations and rotations, GitHub repository settings, and (new, urgent) rotating a database credential and two API keys for the Founders site. They are listed with full context in the private audit notes, OASISDocs `Security/Audit-2026-12-08-v3/ACTIONS.md`, items D-1 to D-7. The details stay private, so they are not repeated here. D-7 (the Founders site credential and keys) and D-1 (an account password change) are the most urgent. Please tell the Tech Lead when D-7 is done, because the related code fix is pushed only after it.

## NFT-MINT-RULES-2026-12-22 - NFT mint rules: one DNA key on Railway, and three decisions (B21 (Claude))

Status: added 22 December 2026. The code is on branch `fix/nft-mint-rules` in OASIS, OASIS API Core, ONODE Core, WEB6 and STAR ODK (local, not pushed); work log `Docs/WIP/NFT/NFT_MINT_RULES_WORKLOG.md`.

1. Railway (when the branch ships): add `"NFT": { "MaximumNumberToMint": 1024 }` inside the `OASIS` section of `OASIS_DNA_JSON` for WEB4, WEB5 and WEB6 in every environment. Leaving it out is safe (the code default is 1024, the same as `OLand.MaximumParcelsPerOrder`); adding it keeps Railway in step with the DNA templates.
2. Decision: minting and reminting through the API now need a Wizard avatar on every surface (REST, gRPC, GraphQL, MCP), the rule `mint-nft` already had. Paid OLAND orders still mint for the buyer. If paying users should mint (for example a paid plan), say which plan and the code adds it in `NFTManager.AdmitMintAsync`. The STAR CLI (single-user process) can still mint for its signed-in avatar with its own accounts.
3. Decision: OASIS cannot check the SEEDS chain today, so only a Wizard can record a SEEDS transaction. Recording one for any avatar from a chain transaction id would need the SEEDS provider to look the transfer up first. Say if you want that built.
4. For your information: SEEDS records written before this change carry no record marker and are no longer listed. Collections minted before 22 December 2026 carry no collection address on their OASIS record, so only a Wizard can change their size or mint into them until the record is updated.

## MFA-LIVE-SETTING-2026-12-13 - Live MFA setting, and the next MCP server release (Security audit 3 (Claude))

Status: step 2 approved by David on 14 December 2026; step 1 (the `SecretKey` confirmation) still waiting on David. The code is on branch `security/mcp-auth-keys` in OASIS, Core, WEB6 and STAR ODK, and on `security/mcp-auth-keys-on-set2` merged onto the search projection set (not pushed).

1. Tell the Tech Lead whether `OASIS.Security.Mfa.Enabled` is `true` in the live `OASIS_DNA_JSON` of WEB4, WEB5 and WEB6 on Railway. Every DNA template in the repo has it `false`, and an agent may not read the live value. When it is `true`, the WEB5 and WEB6 services must be able to reach the MongoDB database named in their DNA once this change ships; if they cannot, sign-in returns an error. When it is `false`, nothing changes for anyone. When it is `true`, also confirm that `OASIS.Security.SecretKey` is set in the same DNA (do not send the value): it encrypts the authenticator app secrets, setting one up is refused without it, and changing it later stops existing set-ups from working.
2. APPROVED by David, 14 December 2026 ("ok fine", to the Tech Lead): release once the branch has merged into Development. After the merge, approve a new MCP server release (`publish-mcp.yml`, next version after 3.1.0) so the npm and NuGet packages carry the token-first set-up guide. The hosted tool changes ship with the normal WEB6 deploy.

## CHAIN-NETWORK-DNA-2026-12-21 - Check five chain network settings in the live DNA before the next deploy (Security audit 3 (Claude))

Status: waiting on David, added 21 December 2026. Code is on branch `fix/provider-connections-and-avatar-storage` (OASIS and API Core, local, not pushed).

The boot loader no longer falls back to mainnet when the DNA leaves a chain's network settings out. Aptos, TRON, Hedera (Hashgraph), NEAR and Base now refuse to register, with an error naming the missing key, unless their DNA block sets them; every other provider still starts. Every DNA copy in the repo already sets them to the values the old code assumed, so nothing changes where the live DNA matches the repo. An agent may not read the live value, so please check it.

1. In Railway, open the `OASIS_DNA_JSON` variable of each service that boots providers (WEB4 to WEB10) in development, staging and production.
2. Check that these keys exist under `OASIS.StorageProviders` and are not empty. The values below are the ones the repo copies hold (and the old code assumed):
   - `AptosOASIS.RpcEndpoint` = `https://fullnode.mainnet.aptoslabs.com`, `AptosOASIS.Network` = `mainnet`, `AptosOASIS.ContractAddress` = `0x1`
   - `TRONOASIS.RpcEndpoint` = `https://api.trongrid.io`, `TRONOASIS.Network` = `mainnet`, `TRONOASIS.ChainId` = `0x2b6653dc`
   - `HashgraphOASIS.RpcEndpoint` = `https://mainnet-public.mirrornode.hedera.com`, `HashgraphOASIS.Network` = `mainnet`, `HashgraphOASIS.ChainId` = `0`
   - `NEAROASIS.RpcEndpoint` = `https://rpc.mainnet.near.org`, `NEAROASIS.Network` = `mainnet`, `NEAROASIS.ChainId` = `mainnet`, `NEAROASIS.ContractAddress` = `oasis.near`
   - `BaseOASIS.RpcEndpoint` = `https://mainnet.base.org`, `BaseOASIS.ChainId` = `0x2105`
3. Add any that are missing (use a testnet value instead if that service should not be on mainnet), then tell the Tech Lead. If a provider is not wanted on a service, leaving its block out is fine: only that provider fails to register.

## NFT-MINT-DEVNET-PAYER-2026-12-14 - Optional: a funded devnet wallet for the NFT mint test (Security audit 3 (Claude))

Status: optional, not blocking, added 14 December 2026. The NFT mint end-to-end test now runs on a local Solana test chain in CI and needs nothing from you. An optional second job runs the same test on the public Solana devnet, and it is skipped until this secret exists. Solana closed the devnet airdrop that the test used, so devnet test SOL now comes only from the web faucet, which needs your sign-in.

1. Create a new throwaway Solana wallet used only for this test (never a real wallet). Keep its secret key as the 64-number JSON array that Solana tools save.
2. Sign in at faucet.solana.com, choose devnet, and send about 5 devnet SOL to that wallet's address. Each test run uses about 0.05.
3. In GitHub, NextGenSoftwareUK/OASIS, Settings, Secrets and variables, Actions, add a repository secret named `SOLANA_DEVNET_PAYER_KEYPAIR` holding that JSON array. Then tell the Tech Lead.

## LEELA-WEB6-2026-12-08 - Leela on OASIS WEB6: an avatar and one decision (Leela WEB6 (Claude))

Status: waiting on David, 8 December 2026. All the Leela code is on `leela-si-backend` branch `oasis-web6`, off by default.
The WEB6 fixes are in production and `@oasisomniverse/web6-api` 2.2.0 is published. Nothing can be tested live until step 1.

Steps:
1. Create a Leela OASIS avatar, Bronze plan or above, signed in as you (an agent may not create accounts or handle its password).
2. Put its credentials in Leela's secrets (GitHub environment and local `.env`): `OASIS_USERNAME` and `OASIS_PASSWORD`, as listed in
   `leela-si-backend/docs/oasis-web6.md`. Then tell the Leela session; it runs the live smoke test of each switch
   (`LLM_UTILITY_PROVIDER=oasis`, `LLM_PROVIDER=oasis`, `KB_PROVIDER=oasis`) and compares retrieval quality and latency.
3. Decide: may free models on WEB6 (`OASIS_FREE_ONLY`) see members' conversations? Free providers may log or train on prompts.
   Yes or no is enough.

Details: `leela-si-backend/docs/oasis-web6-worklog.md`.

## SIGNUP-UNIQUE-NAMES-2026-12-07 - Approve the sign-up name checks on Atlas (Warp (Claude))

Status: withdrawn by David, 20 December 2026 (Warp (Claude)): no name claims; the sign-up check is first come first served. The claim code was removed; nothing is needed on Atlas. The steps below are kept as history. The 5 "oas..." dev avatars were not touched. Earlier status: waiting on David, 7 December 2026; nothing was run on Atlas beyond the read-only report.

Why: two sign-ups at the same moment can create two accounts with one name. The fix is built (OASIS 574) behind
`OASIS.Security.UniqueAvatarNames`, off by default. Turning it on makes the shared cluster write a new
`AvatarNameClaim` collection.

Steps, after OASIS 566 and 574 are merged:
1. Say yes, in the doing agent's session, to one read-only bounded report of usernames and emails that differ only in
   letter case.
2. Decide what to do with any it finds.
3. Say yes to creating two non-unique, case-insensitive indexes on `Avatar` (`Username`, `Email`).
4. Add `"UniqueAvatarNames": true` under `OASIS.Security` in `OASIS_DNA_JSON`: development first, then staging and production.
5. Say yes to the paced backfill of claims for older accounts.

Details: `Docs/WIP/HyperDrive-Providers/SIGNUP_AVAILABILITY_2026-12-07.md`.
## USAGE-PLATFORM-EXPOSURE-2026-12-06 - Decide who pays for unknown-outcome AI calls

Status: answered, 6 December 2026: "Yes, cover them" (asked by the Tech Lead: after 24 hours, capped at 25% of each plan's AI budget a month: Free $0.25, Bronze $1, Silver $3.50, Gold $12.50). This is the policy only; changing existing production holds and releasing to production are not approved by it. Those figures assume the new plan budgets in OASIS pull request 547, which must merge before 557. Enterprise has no budget, so it has its own cap, default $50 a month: change it if you want another. Raised by API Audit (Claude). Today a metered call whose provider outcome is unknown stays held in the user's budget until the month ends. The pull request moves such a hold off the user after 24 hours and records it as platform exposure, so OASIS absorbs that cost. It is capped per user per month at 25% of the plan's AI budget.

Steps:
1. Done: OASIS absorbs it, after 24 hours, up to 25%.
2. Existing production holds are not changed. After deploy, read `GET /api/subscription/usage/admin/platform-exposure` (the `ExistingHolds` dry run) before deciding on `ApplyToExistingHolds`.
3. Railway needs no change for the defaults. To change them, add to `OASIS_DNA_JSON` under `OASIS.SubscriptionConfig.PlatformExposure`: `UnknownOutcomeHoldHours`, `MonthlyUserCapPercentOfAiBudget`, `UnlimitedPlanMonthlyUserCapUsd`, `MonthlyAlertThresholdUsd`, `ApplyToExistingHolds`.

## LAPTOP-CRASHES-2026-12-06 - Test the PC's memory

Status: open, 6 December 2026. Windows logged four blue screens in two days: 4 December 20:58 (0xEF), 5 December 02:59 (0x0A) and 06:11 (0x4E), and 6 December 10:46 (0x1A). 0x4E and 0x1A are memory management errors. Faulty RAM is the first thing to rule out; a bad driver can cause the same codes.

Why: the 6 December crash stopped every agent and zeroed the shared git config and about 810 files in one worktree.

Steps:
1. Save your work, press Windows+R, run `mdsched.exe` and choose "Restart now and check for problems". It takes from 20 minutes to over an hour, and no agent can work during it.
2. After the restart, tell the Tech Lead. The result is in Event Viewer, Windows Logs, System, source MemoryDiagnostics-Results.
3. If it finds errors, the RAM needs reseating or replacing. If it finds none, run MemTest86 overnight, then check for BIOS and driver updates. If the BIOS has a memory overclock (XMP/EXPO) on, turn it off first.

Update, 6 December 2026 21:17: the Windows memory test ran from 20:38 to 21:12 and found no errors. There was a fifth blue screen at 17:39 (0xEF). Still open; the cause is not confirmed.

Found since:
- The CPU is an Intel i7-14700F, from the 13th/14th generation desktop range with the Vmin Shift instability. Microcode 0x12F, Intel's fix, is already loaded, but it cannot repair a chip that was damaged earlier.
- Windows logged 10 corrected PCI Express errors in two weeks on the CPU root port 0:1:0, normally the graphics card slot.
- No disk errors were logged in that time.

Update, 24 December 2026: 13 blue screens since 15 December, two of them today (06:54, 0x154; 11:01, 0x139), and a compiler and Windows Defender crashed within 20 seconds of each other at 10:44. Memory was tested on 6 December without errors, so the next steps below still stand: Intel Default Settings in the BIOS, the BIOS update, then a CPU warranty claim. Until then agents run one build at a time.

Update, 24 December 2026 (Atlas (Claude)):
- Windows logged 26 unexpected restarts since 12 December, with many different stop codes (memory management among them). No disk or controller errors are logged.
- Git twice failed to read an object in the shared repository (two different objects, about an hour apart). Both later read correctly from the same unchanged file, so the PC is still sometimes misreading good data.
- The BIOS now reports version 4007 (the older note above says 3801).
- Until this is fixed: automatic Git clean-up stays off in C:\Source\OASIS, work is pushed often, and a local pass is not enough on its own for a merge or release (GitHub's run on the same commit has to agree).

Next steps, in this order:
1. In the BIOS choose Intel Default Settings and turn XMP off.
2. Update the BIOS if ASUS has a newer one than 4007 for the exact board model (Pro H610M-CT2 D4).
3. Run a longer memory test overnight (MemTest86 from a USB stick).
4. If it still crashes or misreads, make a CPU warranty claim with Intel or the PC seller.

Update, 1 January 2027: MemTest found errors on both memory sticks (25 December), and new memory is on order. At least four more blue screens on 31 December. Windows logged file-system damage on C: today and asks for a scan; it logged no errors from the SSD itself. Steps for David:
1. Back up anything important to another drive or the cloud.
2. Install Kingston SSD Manager and send the Tech Lead a screenshot of the health page (the SSD is a Kingston NV3, 1 TB).
3. Run `chkdsk C: /scan` in Command Prompt as administrator and send the result. Do not run `/f` or `/r` until the new memory is fitted.
4. Fit the new memory, then repair C:. If it still crashes, suspect the CPU and check its warranty.

## PLAN-LIMITS-2026-12-06 - New plan limits, before production

Status: approved by David and merged to Development in [pull request 547](https://github.com/NextGenSoftwareUK/OASIS/pull/547). Nothing is needed from David at the moment. Karma multiplies daily calls by up to 3x (was 10x). Monthly AI budgets are Bronze $4, Silver $14 and Gold $50 (were $10, $50 and $250).

Before production:
- Engineering: merge the WEB6 cost reservation fixes (OASIS-WEB6 pull requests 52 and 53 and the related ones listed on 48). 48 was merged to Development on 7 December 2026.
- The Stripe customer check is no longer a blocker. If David says there are paying customers, give them notice first, because this lowers what they get.
- Then release the WEB4 code, WEB6, Web6Site and the master docs together. Until then master and the live site keep the old numbers on purpose.

## SITE-NUGET-COUNT-2026-12-07 - Put the corrected NuGet package count live

Status: open, 7 December 2026. The stats strip on oasisomniverse.one says "107+ NuGet Packages"; the real figure is 323, and the same page says 320+ further down. The fix is one line on the branch [work/nuget-package-count](https://github.com/NextGenSoftwareUK/OASISOmniverseSite/tree/work/nuget-package-count).

Why: the weekly stats task is not allowed to deploy sites, and this repo has only a `main` branch.

Step: approve merging the branch into `main`.

## Website audit: decisions needed (2026-12-04)

- Status: open. Raised by the website audit session.
- DONE 7 December 2026 (Tech Lead, on David's answers), on the live website repositories:
  - Chain counts corrected from the code: the bridge pages now say 18 blockchains and NFT minting says 30+. These count chains with code behind them, not chains tested with real funds.
  - The unpublished VS Code Marketplace link is removed from 12 site footers. OPORTAL dev already opens the public OIDE release.
  - Links to private repositories are removed or replaced with public downloads on the Omniverse, WEB6 and Learn sites. OPORTAL dev already hides its own, and production follows its next release. OGEditor SDK, HyperDrive Client and OIDE now open their OASIS GitHub releases.
  - GitBook links on 15 sites now open docs.oasisomniverse.one, or were removed where the page already linked there. OPORTAL still has three.
  - Still open below: the GraphQL buttons, the framework demo addresses, the React portal and the NextGen Crosswords domain.
- oasisweb4.com products/bridges.html and nfts.html say "20+ blockchains" for the Universal Asset Bridge and NFT Mint Studio, while the platform figure is 60+. These are product-specific claims; decide whether the bridge/mint really covers 60+ chains before we change them.
- RESOLVED 4 December 2026: the WEB6 pricing, home and white paper pages now match the WEB4 code (Free 1,000 / Bronze 10,000 / Silver 100,000 / Gold 1,000,000 calls a day, karma 1x-10x), which David set on purpose on 9 November. Superseded 6 December 2026, see PLAN-LIMITS-2026-12-06.
- The website audit still needs public destinations for the legacy SDK links on oasisomniverse.one and the missing VS Code Marketplace item NextGenSoftware.oasis-ide. Public website references to the private HyperDrive, IDE, and OASIS-IDE source repositories also need a destination or access label. OPORTAL’s landing IDE link now opens the verified public desktop release. The separate main website Marketplace item remains open. OPORTAL dev now serves its legacy SDK ZIPs locally and opens the verified OIDE, HyperDrive Client, HoloNET Manager, OGEditor SDK, and ONODE Service public releases.
  - 6 December follow-up from Mike (GPT). The fourteen Developer Portal SDK controls now download the republished legacy archives on hosted dev. [Hosted archive proof](../OPORTAL/Evidence/OPORTAL_HOSTED_LEGACY_SDK_DOWNLOADS_2026-12-06.md) The official WEB4 and WEB5 JavaScript npm links were corrected and verified on dev. [Browser evidence](../OPORTAL/Evidence/OPORTAL_DEVICE_PUBLIC_JAVASCRIPT_SDK_LINKS_2026-12-06.md) [Visible resource inventory](../OPORTAL/Evidence/OPORTAL_VISIBLE_DEVELOPER_RESOURCES_AUDIT_2026-12-06.md).
  - 5 December follow-up from Mike (GPT). The OPORTAL-JS repository card returned HTTP 404 to a signed-out browser. Confirm whether this repository should remain access-controlled and provide a public source or documentation URL for guests, or authorize changing the card to identify its access requirement. [Browser evidence](../OPORTAL/Evidence/OPORTAL_HOSTED_COMPANION_CARDS_2026-12-05.md).
  - 5 December follow-up from Mike (GPT). The Developer Portal STARNET GitHub link returned HTTP 404 when signed out. Provide the canonical public repository URL or confirm the link should indicate restricted access. [Browser evidence](../OPORTAL/Evidence/OPORTAL_HOSTED_PUBLIC_REPOSITORY_LINKS_2026-12-05.md).
- OPORTAL X profiles verified on 6 December 2026. The interactive browser confirmed five exact visible controls. Portal dev 85f99d1 corrected the broken HoloNET landing URL to the confirmed public HoloNET profile. The corrected hosted landing control displayed the expected public HoloNET profile. All six profile controls passed. [Profile evidence](../OPORTAL/Evidence/OPORTAL_DEVICE_PUBLIC_X_PROFILES_2026-12-06.md)
  - Earlier muted Edge navigation errors remain recorded in the original run.
- OPORTAL /downloads/<product> now redirects to the GitHub release (commit 2c3120c). HyperDrive, OIDE, ONODEService and HoloNETManager have no release yet, so they land on the general OASIS releases page.
  - 4 December follow-up from Mike (GPT). OGEditor SDK points to an ODOOM Editor release whose only listed asset is the editor ZIP. Provide the canonical public SDK release or decide whether to remove that download link. Both official product sites use the editor release, and its 544-entry binary ZIP contains neither the SDK library nor the SDK header. The native SDK project and C header are present in OASIS for packaging. [Publication trace](../OPORTAL/Evidence/OPORTAL_DOWNLOAD_ROUTES_2026-12-04.md) OIDE’s documented v1.0.0 Alpha tag exists in its protected product repository, but the public release assets return 404. ONODE Service, HoloNET Manager and HyperDrive Client still need product-specific public artifacts. [Browser receipt](../OPORTAL/Evidence/OPORTAL_DOWNLOAD_ROUTES_2026-12-04.md).
- DNS: react.oportal and staging.web4 (.oasisomniverse.one) do not resolve but are linked from the OPORTAL dev portal; ourworld.oasisomniverse.one/blog returns 404; akenheadcrosswordsolutions.com (NextGen Crosswords) does not resolve. The three affected ecosystem aliases and the alternate Academy link were corrected on OPORTAL dev. [Browser evidence](../OPORTAL/Evidence/OPORTAL_DEVICE_CANONICAL_ECOSYSTEM_LINKS_2026-12-06.md)
  - 5 December follow-up from Mike (GPT). Hosted Edge could not open the React Portal card, and DNS lookup returned NXDOMAIN. Restore the React portal DNS record or supply the canonical public deployment URL so both Developer Portal links can be verified. [Browser evidence](../OPORTAL/Evidence/OPORTAL_HOSTED_COMPANION_CARDS_2026-12-05.md).
  - Current verification found the three canonical ecosystem homepages, and those separate public navigation links now pass. The Angular GHN, Vue NoahsArk and Svelte JLA LIVE controls still open their GitHub source repositories. Provide the framework-specific public app URLs. The official React npm README continues to name the unresolved `react.oportal.oasisomniverse.one` address. [React SDK README](https://www.npmjs.com/package/%40oasisomniverse/react) [Open Developer controls](../OPORTAL/Evidence/OPORTAL_DEVELOPER_REMAINING_RESOURCE_AUDIT_2026-12-06.md)
  - 6 December follow-up from Mike (GPT). The alternate Developer Portal Justice League Academy domain also needs replacement. Its public page is a domain-sale placeholder and does not identify the academy. Both declared academy destinations remain open. [Hosted browser run](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47611858991).
  - 6 December follow-up from Mike (GPT). The Framework Companion LIVE cards for Angular GHN, Vue Noah’s Ark and Svelte Justice League Academy currently open their source repositories. Supply the three intended app deployment URLs or confirm changes to the LIVE labels. The existing Vercel connector was denied read access to the OASIS team scope. A team project lookup with read access would also resolve the intended aliases. The separately linked Noah’s Ark site serves its public landing page. Its Vue repository declares no deployment website. [Vue repository](https://github.com/NextGenSoftwareUK/NoahsArkAnimalRescueNetwork-Vue)
- The GraphQL buttons on the WEB6-WEB10 and STARNET sites open api.webN.oasisomniverse.one/graphql, which returns 401 to a browser. Decide whether to allow an unauthenticated GraphiQL page or point the buttons at the docs.
- About 30 pages still link "Documentation" to the old GitBook (oasis-web4.gitbook.io). I moved its dead deep links to docs.oasisomniverse.one. Decide whether all GitBook links should move there.
- HoloNET sandbox: the page calls api.sandbox.holonet.oasisomniverse.one, which does not resolve, so the live sandbox shows no status or demos. **Nothing for you to do:** this request is superseded by decision E3, which holds the current design and any approval it needs. (Website audit, 2026-12-04; corrected 2026-12-07.)
- api.oasisweb4.com does not resolve. oasisweb4.com now calls api.web4.oasisomniverse.one (commit 2c6a14b), so sign-in, register and pricing work again. Add the DNS record only if you want the old host back.
- I pushed the docs fixes straight to holochain-client-csharp main as the docs rule says, but its branch protection reported "Bypassed rule violations" (PR required). Tell me if you want docs to go through PRs there instead.

## PYPI-WEB6-SDK-3.0.0-2026-12-04 - Publish the WEB6 Python SDK 3.0.0 to PyPI

Status: open, updated 8 December 2026. You approved automatic publishing. No token is needed any more: the workflow `publish-web6-python.yml` (on master and Development) publishes with PyPI trusted publishing, and the GitHub environment `pypi` now exists in NextGenSoftwareUK/OASIS (created 8 December 2026).

Your one step (about two minutes, needs your PyPI login): at https://pypi.org/manage/account/publishing/ choose **Add a new pending publisher -> GitHub** and enter project `oasis-web6`, owner `NextGenSoftwareUK`, repository `OASIS`, workflow `publish-web6-python.yml`, environment `pypi`. Then tell the Tech Lead, who runs the workflow with publish ticked and checks https://pypi.org/project/oasis-web6/ shows 3.0.0.

Why: `get_usage()` no longer sends a plan or karma that the server ignores; the quota comes from WEB4's `SubscriptionUsagePolicyProvider`. Details in `WEB6/sdk-python/PUBLISHING.md`.

## RAILWAY-DNA-SIZE-2026-12-01 - OASIS_DNA_JSON size (engineering-owned)

Status: DONE for dev, 1 December 2026 (trimmed values applied by the Tech Lead session). Staging and production follow
the release that carries the list-loading fix; nothing for you to do.

## COSMIC-PHASE2B-SCHEMA-2026-12-01 - Owner schema steps that unlock native CQL on Supabase, Solr and PocketBase

Status: open, 1 December 2026. Not urgent: these three providers keep exact identity reads meanwhile. Each step changes a schema only the owner of that hosted service can change. Engineering then writes and CI-verifies the compiler (it does not run against your hosted service without your go-ahead). Matrix and reasons: [PHASE_2B_PROVIDER_FEATURE_MATRIX.md](../COSMIC%20ORM/PHASE_2B_PROVIDER_FEATURE_MATRIX.md).

1. Supabase (the hosted teaching project still to be provisioned, see "Supabase hosted teaching source access"). In the Supabase SQL editor for that project run:

   ```sql
   ALTER TABLE oasis_holons
     ADD COLUMN data_doc jsonb GENERATED ALWAYS AS (data_json::jsonb) STORED;
   ```

   Why: PostgREST filters only real columns and returns JSON scalars as text, so content filters need a typed jsonb copy of the stored record. Expected result after engineering work: 7 of 11 features native (metadata typing and ordering stay refused by PostgREST).

2. Solr (the hosted teaching collection, see "Solr hosted teaching source access"). Add three fields to the `oasis_holons` collection with the Schema API (replace the URL and use your admin credentials privately):

   ```bash
   curl -u ADMIN -X POST -H 'Content-type: application/json' https://SOLR_HOST/solr/oasis_holons/schema -d '{
     "add-field":[{"name":"description","type":"string","stored":true,"docValues":true},
                  {"name":"isDeleted","type":"boolean","stored":true,"docValues":true}],
     "replace-field":{"name":"name","type":"string","stored":true,"docValues":true}}'
   ```

   Then re-save existing teaching holons (or tell engineering to run the re-index). Why: without `isDeleted` deleted rows cannot be excluded natively, and without docValues `name` cannot be sorted.

3. PocketBase (the hosted teaching service, see "PocketBase hosted teaching source access"). In the PocketBase admin UI, collection `oasis_holons`, add fields `cql_name` (Plain text), `cql_description` (Plain text) and `cql_version` (Number). Why: PocketBase filters cannot read inside the `data_json` text field; engineering then writes these fields on every save and refuses content queries over records saved before.

4. Supabase hosted project (when it exists): also apply the updated `Providers/Cloud/NextGenSoftware.OASIS.API.Providers.SupabaseOASIS/supabase-outbound-schema.sql`, which adds the read-only function `oasis_read_outbound_operation` (service_role only). Why: replication status for a write (`waitForAutoReplicationResult`) reads through it; verified in CI 46635394887.

Related, still waiting on you from 30 November: may the X10 hosted check create two temporary test avatars (owner and visitor) on dev.api.web4.oasisomniverse.one? Passwords would be generated and kept only in local DPAPI state, and both are deleted at the end.

## IDLE-SLEEP-RAILWAY-2026-11-30 - Switch idle sleep on in Railway (production, and App Sleeping)

Status: open, 1 December 2026, for production only. Dev and staging DONE (1 December): the Tech Lead session set
`IdleSleep` in OASIS_DNA_JSON for WEB4 to WEB10, keeping backups. It applies on each service's next deploy; dev WEB8 was verified to sleep after 5 idle minutes and wake on a request.

Update 20 December 2026 (Claude, Railway sleep takeover): David said all of production sleeps, WEB4 to WEB6 included. Production OASIS_DNA_JSON already has IdleSleep Enabled (5 minutes) on WEB4 to WEB10 and App Sleeping is on for every service, so nothing is left for David to change. The only missing piece was the idle-sleep fix code on master; it ships with release/2026-12-20 (Promote Development to master run 50651382086). Billing expiry, schedules and replication on WEB4 to WEB6 now pause while the service sleeps and resume on the next request.

## COSMIC-M20-TPT-DEFINITION-2026-11-25 - Decide what table-per-type inheritance means on document/graph stores

Status: CLOSED — IMPLEMENTED AND NATIVE-VERIFIED (29 November 2026 UTC). The named required type-level fragment/TPT equivalent passed MongoDB, SQLite and Neo4j in [46205429933](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46205429933), source6d46756b/Core8d8acd78; this accepted work is not being rechecked. M20 is recorded DONE in the maintained checklist. No architecture choice, account, funding or reply is required from David.

Historical context (25 November; retained): COSMIC checklist row M20 (Docs/WIP/COSMIC ORM/CQL_PARITY_CHECKLIST.md) says a document/graph TPT equivalent "needs a faithful definition first". M19 (discriminator, one record per entity) is done on MongoDB, SQLite and Neo4j. M21 depends on this decision too.

Historical requested options (superseded; retained for context):
1. Split storage: each inheritance level's declared properties live in their own record (collection/table/label per level), joined by the entity id on read and written in one unit of work.
2. Treat M20 as satisfied by M19 (one record per entity) and mark it equivalent rather than separately built.

The original request was to reply with1 or2 and held the claim pending that choice. This is superseded by the delivered named TPT implementation and David's continuing full-roadmap authorization. M21 remains a separate engineering-owned full physical TPC task; M19 is not substituted for it.

## LOCAL-CONTAINER-RUNTIME-2026-11-30 - Install a local container runtime on the laptop (optional, speeds up verification)

Status: open, 30 November 2026. This laptop has no Docker, no Podman, no WSL distribution and no local PostgreSQL, Redis or
MongoDB server, so real-backend tests (HyperDrive, native storage, native import) can only run in GitHub Actions, where
they are currently waiting hours in the queue. The existing `Scripts/TestHosts/Run-Reusable*` scripts expect a WSL
Ubuntu with Podman that does not exist here.

What only you can do (changes the system and needs admin rights and a restart):
- Run `wsl --install -d Ubuntu`, restart, then in Ubuntu run `sudo apt-get install -y podman`.

Not blocking: CI verifies the same things, later.

## GITHUB-ACTIONS-BILLING-WEB6-2026-12-06 - Private-repo CI jobs are not starting

- 20 December 2026, Mike (GPT): OPORTAL's focused hosted cache job again failed before the runner started. Restore GitHub Actions runner access in the NextGenSoftwareUK Billing and plans settings. Hosted functional cache and contact checks passed locally, but CI and gallery approval remain open. [Latest failed CI](https://github.com/NextGenSoftwareUK/OPORTAL-JS/actions/runs/50596508641)
- 20 December 2026, Pixel (Claude): still blocking. Every OPORTAL job on dev (Portal checks, e2e, gitleaks) is refused before starting with the same billing message, so the signed-in popup layout run and its gallery cannot run. After the fix, run the Popup layout workflow on dev (target dev) and tell the Tech Lead.

- 23 December 2026, Olly (Claude): still blocking the private repos. No job starts on OASIS-API-Core, STAR-ODK, OASIS-WEB6 or OPORTAL-JS, so the secret scans on the OCHAIN pull requests there have not run. A local gitleaks scan of the OCHAIN commits in WEB6 and OPORTAL-JS found nothing. OCHAIN's own tests run in the public OASIS repo and are not affected.

Status: open, 6 December 2026. Raised by API Audit (Claude). The secret scan on [OASIS-WEB6#48](https://github.com/NextGenSoftwareUK/OASIS-WEB6/pull/48) and [#51](https://github.com/NextGenSoftwareUK/OASIS-WEB6/pull/51) failed without running. GitHub's reason: "recent account payments have failed or your spending limit needs to be increased".

Steps: in the NextGenSoftwareUK organisation settings, open Billing and plans, fix the failed payment or raise the Actions spending limit, then tell the Tech Lead so the checks can be re-run.
- 13 Dec 2026: still blocking. Our-World Unity runs and most OASIS PR checks were refused after about an hour in the queue ("recent account payments have failed or your spending limit needs to be increased"). After fixing it, re-run Our-World run 49127988604 (Dev).

Why: WEB6 pull requests cannot go green until it is fixed.

## GITHUB-ACTIONS-RUNNER-CAPACITY-2026-11-25

Status: open, 25 November 2026. GitHub Actions in NextGenSoftwareUK/OASIS runs only 2-3 jobs at a time while 40-130 runs queue, so CI-verified items (native-storage suites, the provider TestHarness gate, CQL/COSMIC checks) wait hours. Agents now batch pushes and avoid new runs while more than about 20 are queued, which slows verification further.

Update, 7 December 2026: GitHub refuses to start jobs on private repos (seen on OASIS-WEB6 and Core). The organisation is on the Free plan, which includes 2,000 Actions minutes a month for private repos, and GitHub's usage figures suggest December's are used up. Nothing has been charged. OPORTAL-JS used nearly all of them: 1,235 Linux minutes and 71 macOS minutes, which count about ten times. Public repos such as OASIS aren't affected.

Update, 9 December 2026 (messaging session, Claude): every NextGenSoftwareUK run checked is queued with no runner. That includes OASIS itself (six workflows queued since 02:19 UTC, and the Edge BLE job since 8 December) and the new private OChat repo (all six jobs queued for over two hours). OChat's CI now runs its macOS jobs only on `main` and manual runs, and the stale run was cancelled, so it uses as few minutes as possible once runners are back.
- Engineering, done: OPORTAL-JS `dev` no longer rebuilds the mobile apps on web-only changes (`88d9753`).
- David, optional: to run private checks before the allowance resets, set a small Actions budget in the NextGenSoftwareUK organisation, Settings, Billing (Linux costs about $0.006 a minute, so $10 is roughly 1,600 minutes). Otherwise they wait for the monthly reset.

Also blocked by this, 7 December 2026, Tess (Claude): the required gitleaks check on STAR-ODK PR 27 and OGEngineClient PR 12 never started for the same billing reason (not a leak). Both PRs must merge before the new tests that depend on them can land.

Update, 23 December 2026, 20:27 ESTM, Olly (Claude): 375 OASIS runs are queued and only 3 are in progress, all Edge Runtime validation runs created about 10 hours earlier. GitHub's status page reports no Actions outage. The OCHAIN checks pushed at 18:07 have not started.

What only you can do (GitHub organisation settings, may cost money):
- Check Settings > Billing and plans for NextGenSoftwareUK: Actions minutes used vs included, and the Actions spending limit. Exhausted minutes or a zero spending limit throttle private-repo jobs.
- Choose one: raise the spending limit or plan concurrency, add larger or self-hosted runners, or tell agents to run heavy suites only on workflow_dispatch.

Unblocks: every queued native-storage suite (currently Zcash) and all other sessions' CI gates.

## CLOUD-CQL-ACCESS-PREFLIGHT-2026-11-18

Status: blocked, 18 November 2026. Current runtime is Windows C:/Source/OASIS2, not a verified cloud checkout; no persistent-goal tool is exposed. GitHub connector reads OASIS/Web4Site, but private OASIS-API-Core returns 404. Connector write to this existing feature branch returns 403 Resource not accessible by integration. Native git access failed with getaddrinfo thread error. These are access/tooling limits; no credentials requested.

Owner step: ensure the actual cloud environment and its GitHub connection can read OASIS-API-Core and write the existing task branches; start the full handoff there. Engineering must verify cloud ownership and repository access before claiming transfer or pausing prior goal ownership. No local builds, database installs, live calls or deployments. Full roadmap and stand-down remain unchanged. The preflight session could not publish this record through its connector (403). This original session integrates the named record through its existing native Git path, preserving unrelated work. Handoff: Docs/WIP/COSMIC ORM/CLOUD_HANDOFF_2026-11-18.md.

Clarification,18 November2026: runtime placement and credentials are separate gates. The ordinary ChatGPT GitHub connector is documented as read-only; selecting the private Core repository there does not establish push capability. Use an actual Cloud coding task and its coding/Git connection. Authorize the required organization repositories (OASIS, OASIS-API-Core, Web4Site and pinned private dependencies) with the coding access needed for scoped existing-branch commits. Do not paste credentials into chat or copy a local credential store into the handoff. Verify the remote runtime, Core pinned-ref read and coding write access before recording transfer. A missing persistent-goal tool is also a separate capability limit, not something a prompt can enable.

The preflight native error was getaddrinfo/thread-resource related and must not be reported as proof of native Git authorization denial. This original session successfully read the parent feature ref through native Git; that does not verify the other session or a future cloud identity. No extra shared-cluster request, build, database, environment or deployment is needed to configure access.

Official references: https://help.openai.com/en/articles/11145903-connecting-github-to-chatgpt ; https://learn.chatgpt.com/docs/environments/cloud-environments#start-a-task-in-codex-cloud

## CLOUD-CQL-HANDOFF-START-2026-11-18 — Start the requested cloud continuation

Status: owner UI step needed after agent-owned tooling failed to complete startup;18 November2026. No cloud session ID has been returned. App create_thread request is still pending; a separate app thread listing showed no new cloud session and the preinstalled Codex CLI cloud list returned zero tasks. The saved Default environment is runnable; its empty repository list is supported by Codex Cloud and is NOT evidence of missing GitHub authorization. No repeat login, deployment key or Bronze grant requested.

Reason: the existing app creation call did not complete; browser inspection could not initialize because the managed Node helper failed with "failed to write kernel assets: The system cannot find the path specified. (os error3)" before any UI action, including after one kernel reset. This is an agent/platform tooling issue, not a request for David to diagnose code or install anything.

Concrete owner step: start a new chat, choose Work in > Cloud > Default environment, and send:
> Continue the full COSMIC/CQL/HyperDrive goal. Clone https://github.com/NextGenSoftwareUK/OASIS.git on branch work/cosmic-cql-ton-public and read Docs/WIP/COSMIC ORM/CLOUD_HANDOFF_2026-11-18.md. Preserve the full goal and all current shared-cluster/deployment holds; start a persistent goal if supported and continue from the exact recorded state.

Then tell this local chat which cloud session appeared so ownership can be verified and duplicate local execution avoided. The original app request may still resolve; check for a duplicate before creating more than this one continuation. Handoff/code are pushed in parent4c4184d92c4f3b7864f2af975b0d358fab74e101 and the existing Core/website branches. No local credential/session was copied. Do not record migration as completed until an actual cloud session and repository access are verified.

Links: [full handoff](../COSMIC%20ORM/CLOUD_HANDOFF_2026-11-18.md), [official Cloud start instructions](https://learn.chatgpt.com/docs/environments/cloud-environments#start-a-task-in-codex-cloud).

# Actions for David

### WEB4 COSMIC demo preview access · 13 November

22 November update: latest reviewed feature preview is [7c002846 visible-tuple DISTINCT demo](https://web4-site-pjwe2l8sd-oasis-team.vercel.app/web4-sandbox.html), READY; HTML and all three changed JS assets match frozen source (HTML differs only by the identified Vercel preview-feedback script). SQL capture14 and actual load-for-review DOM control1 passed. It includes bounded WITH/derived queries, independently staged set inputs and the new unique visible-tuple example; no record query runs merely by loading an example. New record DISTINCT is not yet deployed: Core/Mongo/SQLite passed; Neo/actual WEB4 build45052662341 remains in progress, followed by image/package/live gates. Earlier staged selected Concat already passed populated live MongoDB/SQLite/Neo4j calls on Developmentf29262d8; no longer awaiting its earlier image/package gates. The real Chrome public Holo CQL journey remains accepted on website89cb147/API f292:3rows rendered, session revoked, owned CI profile removed, exact API source checked before/after. That earlier accepted browser scope is not relabelled to this newer site. Assets were staged inside the isolated CI browser at the approved current WEB4 origin; public website promotion remains pending and no production website/domain/protection settings changed. Complex storage-query browser flows and genuine WEB6 inference remain separate gates. Existing access works; no new login or publication approval requested here.

23 November engineering access update. Existing Vercel CLI58.4 authentication successfully inspected the exact team/project and current protected f58c9f4d preview. CLI curl returned HTTP200 with Ask/mapping/date controls; explicit UTF8 capture fixed the local response-decoding issue. No new sign-in, team consent, protection change, env file or public publication. The connected tool still403 is a separate connection; native access is sufficient for this engineering review. Public website promotion and permanent-Free model route decisions remain separate and unchanged.
21 November update — preview access resolved through the existing native Vercel connection; no new login needed. The reviewed six-file sandbox-only candidate bd739705c3f231db9d15cbec71fdf48ef00281f0 is READY: https://web4-site-p6g80bybm-oasis-team.vercel.app/web4-sandbox.html. Static browser review passed with zero application-data requests; exact qualified runtime hashes retained and Ask layout visually reviewed. Decision pending: approve publication of these website assets at the existing public WEB4 sandbox URL. Reason: this changes the public website while the standing goal excludes production promotion. It would not deploy any staging/production backend or alter PIPER data. Real WEB6 model verification remains separately gated by the existing free-model configuration action. Preserve earlier history below.


21 November: preview static access works via existing scoped OIDC; credentialed preview auth preflight returns wildcard/no credentials. Approved public WEB4 origin permits credentials. Bounded candidate browser test there established and revoked one demo session; later test failed to establish its session. SQL journey and auth diagnostic are agent-owned, not a new request for David to sign in or change protection/CORS. Free-model configuration remains a separate existing owner action.


20 November: protected preview access resolved using existing Vercel CLI scoped OIDC (HTTP200), no login/protection/configuration change. Controlled browser rendered sandbox tabs, backend requests blocked. Full SQL/Ask browser journey remains engineering work; Free-model configuration remains the existing separate owner action.


20 November native-access update. Existing installed Vercel58.4 CLI credentials successfully inspected the exact oasis-team/web4-site project without a new login, consent, linking or protection/configuration change. The connected tool still403 is a separate path. Native protected-preview request returned no HTTP result; this is an engineering-owned client diagnostic, not a request for David to sign in again. Signed-in browser acceptance remains open, and the permanent Free model/catalogue action stays separate. No production website publication or access-control change was made.

20 November connected-access evidence: read-only Vercel list_projects for the existing oasis-team scope returned403 forbidden/not authorized. This agrees with the existing team-access blocker; no additional sign-in request, consent link, account change, production publication or competing owner action was made. Existing owner decision/access step remains pending. Native ORM/API work and isolated CI continue independently.



20 November evidence update (same open action; no new sign-in request). Latest existing-branch Web4Site a85d93b6 preview is built successfully: https://web4-site-kpgpby09s-oasis-team.vercel.app/web4-sandbox.html (GitHub deployment7935475840). The public web4.oasisomniverse.one/web4-sandbox.html static page returned200 but lacks the newer Ask Your Data tab and virtual-mapping controls. Engineering's11 new actual-handler acknowledgement/source-guard tests passed; signed-in hosted acceptance remains open. Existing owner step remains authorize the existing OASIS Vercel team connection or arrange the agreed Development sandbox website publication using the already recorded hostname decision. Do not disable deployment protection or expose secrets. Permanent Free WEB6 route/catalogue action remains separate below; no new Bronze grant requested.



19 November verification update. The existing team authorization remains pending (connector403 for OASIS team); known CLI auth paths and VERCEL_TOKEN/VERCEL_OIDC_TOKEN contain no reusable authentication. No new sign-in or expiring link was requested. GitHub confirms [Website4767c837 preview](https://web4-site-fiq9i7t7v-oasis-team.vercel.app/web4-sandbox.html) built successfully, but its static page request redirects to the Vercel account page. The [current public sandbox](https://web4.oasisomniverse.one/web4-sandbox.html) returns200 and still serves the older frontend. Two displayed-example controls passed44607947923, but protected/hosted acceptance is open. Retain David's preferred sandbox.web4/sandbox.web6 hostnames; no DNS/domain/protection setting was changed. Continue isolated provider work while this existing access action remains open.

15 November. A fresh one-time OASIS team consent link was shared privately in chat after the connector returned a team-scoped 403. Approval is pending. The latest confirmed protected preview includes the canonical SQL fields and quoted metadata syntax. The Vercel project lookup still returns a team-scoped HTTP 403. After approval, engineering will inspect the Git integration, verify the Development website domain and credentialed WEB4 origin, and run the signed-in walkthrough.

Open. Authorize the existing Vercel connection for the OASIS team with a current Vercel consent link. The earlier link was time-limited. The connector currently returns HTTP 403 for the team and the installed CLI has no active credentials. This access is for the existing [protected preview of Web4Site `726362ba2d75`](https://web4-site-qbjhk295o-oasis-team.vercel.app/web4-sandbox.html) for authenticated browser acceptance. The public site still serves the previous frontend. [Web4Site feature branch](https://github.com/NextGenSoftwareUK/Web4Site/tree/work/cosmic-cql)

15 November browser check. The latest protected preview is recorded above. The dedicated hostname dev.web4.oasisomniverse.one still does not resolve. After Vercel access is available, verify that the Development domain can be assigned to the WEB4 website project and provisioned in DNS. The DNA policy first served on Development ea42fa05130f and remains in the serving cbd8383d12bf revision. After the Development hostname is assigned, engineering will enable OASIS.Sandbox.EnableDevelopmentWeb4Preview in Development OASISDNA and verify the credentialed session before a browser run. WEB6 uses bearer authentication and accepted Authorization, Content-Type and Idempotency-Key in the 15 November live preflight. WEB4 returned a wildcard without credential admission for the intended Development origin. After the Development domain is verified, engineering will confirm that WEB4 echoes the specific origin and enables credentials before the signed-in test.

The single list of everything that needs you: your accounts, phones, admin rights, approvals or a decision. Everything else is done or in progress. Tick items off and tell Claude when one is done; it picks up the next step. Never paste passwords, API keys, tokens or connection strings into chat.

All agents must record owner-dependent requests here before asking, update answers, and preserve deferred decisions without repeatedly asking. Agent implementation/tool failures remain agent work.

Last updated 31 October 2026. This file replaces `OWNER_SETUP_CHECKLIST.md` (merged into Part B below) and the PIPER work log's action list (Part A).

## Open actions at a glance

| # | Action | Part |
|---|---|---|
| 1 | **Publish the fixed OASIS npm SDKs** (fixes PIPER "Save failed: Stable operation intent…") | A1 |
| 2 | Set up npm trusted publishing for the 7 SDK packages (one-time) | A2 |
| 3 | PIPER: set `SESSION_PLAN_GITHUB_TOKEN` on piper-server, check the screens, tell Hailey it's ready for Gate 2 | A3 |
| 4 | Release gate: Railway tokens, staging Mongo user, staging connection strings | B |
| 5 | OurWorld Unity Cloud access | B |
| 6 | Provider acceptance access: ActivityPub, EVM decision, AWS S3, Solana devnet funding, Oracle Cloud, CoinGecko key; optional hosted test accounts for track 5 HyperDrive cells (15 hosted-only providers) | C |
| 8 | **Add two DNS records so the new HoloNET docs and learn sites go live** (NameSilo) | E1 |
| 9 | Rotate the Arbitrum testnet key and the block-explorer API key that were committed to git (removed from files, still in history) | E2 |
| 7 | Older items: phone tests, WSL disk, Vercel branch check, oasisweb4 site decision, iOS runtime script, Git LFS budget, upstream Holochain PRs | D |
| 11 | Messaging programme: review and push the `work/oasis-messaging` branches (parent, API.Core, STAR ODK, 7 npm repos), publish the npm packages, physical-device Bluetooth tests, HerzApp/Our World wiring decisions | G |
| 10 | COSMIC/CQL: decide follow-up Default-routing fix publication; hosted Azure/Oracle remain deferred | F |
| 12 | **Post-release 2026-11-24: production SQLite replication held (BINDING_MISMATCH), WEB9 fix to release, test records left on prod/dev** | POST-RELEASE-2026-11-24 |
| 11 | **WEB6 model catalogue (G1, G2)** (v13 live on Development; prices reviewed, OpenRouter bills reported cost; nothing needed) | G |
| 12 | HyperDrive on dev: Neo4j to SQLite hold at sequence 14 — repair ran once and was refused (no write); **decision pending**: the same holon reaches SQLite from both Mongo and Neo4j | I |
| 13 | Railway dev: IPFS catalogue pointer key — **DONE 26 November** (set by the agent; nothing needed from David) | I |

---

## Part A — npm SDKs and PIPER (added 28 October 2026)

### A1. Publish the fixed OASIS npm SDK packages

**Why:** OASIS HyperDrive V2 rejects writes without a stable operation id, which broke every PIPER save. The fixes are committed and pushed but not on npm, because publishing needs your 2FA.

| Package | Version | Change |
|---|---|---|
| `@oasisomniverse/web4-api` | 2.0.16 | 2.0.15: `X-COSMIC-Operation-Id` on every write + `Idempotency-Key` on every request (same id on writes). 2.0.16 (28 Oct): keeps `metaData`/`providerMetaData` keys as sent, so a loaded holon saves back with its revision (PIPER edits) |
| `@oasisomniverse/web5-api` | 1.0.6 | `Idempotency-Key` on every request (committed 21 Oct, never published) |
| `@oasisomniverse/web6-api` | 2.1.2 | same as web5 |
| `@oasisomniverse/web7-api` … `web10-api` | 1.0.5 each | same as web5 |

Run in a terminal and approve each 2FA prompt:
```bash
cd C:/Source/OASIS-API-Javascipt-Package-WEB4 && npm run publish-all
```
Or with an authenticator code (codes last ~30 s, so a later package may still prompt): `npm run publish-all -- --otp 123456`. The script tests each package, skips anything already published, and prints a summary.

- [ ] All seven published.
- [ ] Told Claude, who then refreshes the lock files and pushes piper-server and piper-ui (both already on `^2.0.15`, committed, not pushed).

### A2. One-time: npm trusted publishing (so releases publish on push)

Each SDK repo has a GitHub workflow `publish.yml` that publishes on push whenever `package.json` has a version not yet on npm. It needs npm to trust it (no token, no 2FA):

- [ ] For each of the 7 packages on npmjs.com: package → **Settings → Trusted publishing → GitHub Actions** → owner `NextGenSoftwareUK`, the matching repo (`OASIS-API-Javascipt-Package-WEB4`, `OASIS-API-Javascript-Package-WEB5` … `WEB10`), workflow `publish.yml`.

Until then the "publish" workflow fails on each push (harmless).

### A3. PIPER (M4)

Full context: `C:/Source/PIPERDOCS/milestone4-session-plan-engine/piper-m4-work-log.md` (Open items).

- [ ] Set `SESSION_PLAN_GITHUB_TOKEN` on the piper-server deployment (fine-grained, Elias-Therapy/session-plan only, Contents + Checks read-only; steps in session-plan `PIPER_INTEGRATION.md` §D). Packs, goal form and plans depend on it.
- [ ] Press **Reload packs** once CI is green for session-plan `0c1d50f` (Hailey's min/independent cue rulings).
- [ ] Check the screens: new student, goal form, SA plan panel, session reports, hand-scored session panel, Start session.
- [ ] Then tell Hailey it's ready for Gate 2.
- [ ] Optional: copy Hailey's Drive recordings into piper-ui `public/voice/lines/` as .ogg and list them in `voiceLinesIndex.json`.

---

## Part B — Release gate and OurWorld Unity Cloud (was OWNER_SETUP_CHECKLIST.md, 15 October 2026)

Updated 15 October 2026 (America/Cancun).

These are the remaining owner-account actions for the staging/production gate and OurWorld Unity Cloud. Never paste passwords, API keys, connection strings or tokens into chat. No new Mongo cluster, paid plan or environment is needed for the gate.

### 1. Create two Railway project tokens

1. Open [Railway OASIS](https://railway.com/project/712f50f6-3b7b-46d4-b229-44b49922f16b).
2. Click **Project Settings → Tokens → Create Token**.
3. Name the first token `github-staging-gate`; select environment **staging**. Create it and retain the value securely.
4. Create a second token named `github-production-gate`; select environment **production**.
5. Use environment-scoped **project tokens**, not personal account tokens. If token creation is denied, use the project/workspace owner account; do not broaden an unrelated credential.

#### Save the tokens in GitHub

Open [OASIS Settings → Environments](https://github.com/NextGenSoftwareUK/OASIS/settings/environments). Select each environment below, then **Environment secrets → Add secret**. Enter the exact name and corresponding token; click **Add secret**.

| GitHub environment | Secret name | Value |
|---|---|---|
| `oasis-staging-gated` | `RAILWAY_TOKEN` | Staging-scoped project token |
| `oasis-production-gated` | `RAILWAY_TOKEN` | Production-scoped project token |
| `oasis-production-gated` | `RAILWAY_STAGING_TOKEN` | The same staging-scoped project token |

- [ ] All three environment secrets saved.

Do not put these at repository scope. Do not change the existing master-only restrictions, required reviewer `dellams`, or disabled administrator bypass.

### 2. Create the staging-only MongoDB user

1. Open [MongoDB Atlas](https://cloud.mongodb.com/). Select the project containing the existing OASIS cluster.
2. Under **Security**, open **Database & Network Access** (older layouts: **Database Access**).
3. Select **Database Users → Add New Database User**.
4. Choose **Password** authentication.
5. Set username to `oasis_staging_gate`. Generate a strong password and save it securely.
6. Under **Database User Privileges → Specific Privileges**, add these two entries:

| Privilege | Database | Collection scope |
|---|---|---|
| `readWrite` | `oasis_staging` | All collections in this database |
| `readWrite` | `oasis_subscription_accounting_staging` | All collections in this database |

7. Remove any default administrator or **Read and write to any database** role. Do not select “any database.”
8. Enable **Restrict Access to Specific Clusters** and select only the existing OASIS cluster.
9. Click **Add User**. Do not make it a short-lived temporary user if the deployed staging services will continue using it.

- [ ] User created with only the two database permissions above.

Both databases already exist and were created empty. Do not recreate them or copy production data. Do not change Atlas network rules or open access to all IPs as part of this checklist. If the form is unavailable, sign in as the Atlas project owner or database-access administrator.

### 3. Install that user's connection string in Railway staging

1. Return to Railway OASIS and select **staging** in the environment selector. Double-check this before editing.
2. For **each of the seven WEB4–WEB10 API services**, open **Variables → OASIS_DNA_JSON → Edit**.
3. Find the existing JSON property:

   ```text
   OASIS.StorageProviders.MongoDBOASIS.ConnectionString
   ```

4. Replace only the username/password in that existing URI with the new user's credentials. Preserve its cluster hostname and connection options, including the authentication database. URI-encode special characters in the password; the JSON must remain valid.
5. Keep `OASIS.StorageProviders.MongoDBOASIS.DBName` equal to `oasis_staging`.
6. In **WEB4** also update `SUBSCRIPTION_MONGODB_CONNECTION_STRING` if that variable exists, using the same staging-only identity. Keep `SUBSCRIPTION_MONGODB_DATABASE` equal to `oasis_subscription_accounting_staging`.
7. Save/stage changes **without deploying**. Do not click Deploy, Redeploy or Apply-and-deploy. If Railway offers no save-without-deploy path, stop and tell me rather than triggering a deployment.

- [ ] Seven staging application connection strings updated.
- [ ] WEB4 explicit accounting connection string updated if present.
- [ ] No production/dev configuration edited and no deployment triggered.

Do not create a top-level `MONGODB_URI` instead: this gate checks the existing DNA property and WEB4 accounting override. The database names and test Stripe configuration are already set; leave them unchanged.

### 4. Tell me when the gate setup is ready

Reply with this nonsecret confirmation:

> Railway environment secrets installed. Mongo user `oasis_staging_gate` has readWrite only on the two staging databases. Staging connection strings updated without deploying.

If you used a different username, tell me that username only. I will record the reviewed username in gate policy, verify the configuration without exposing secrets, obtain exact-source CI/promotion evidence, and run staging acceptance.

#### Your final production approval

22 November collection-routing release evidence: Development snapshot73a7f82be3f6da1797d1400242c8d1bf0c13cf0b / Core9dcc856add106fa26b27ea5d26ef50b590bf92fd now has seven successful rollouts, native completeness/visibility verification, exact image/package acceptance and actual V2 runtime settings verification. Real PIPER business accounts were not queried. For the eventual authorized staging/production release, use a reviewed release snapshot containing this fix and its reachable paired dependency pins; fresh CI and Development builds fetched these exact pins successfully. Do not rebuild the known-unfetchable historical pins or treat a variable-only restart as a code fix. The existing staging identity/token prerequisites and your final approval still apply; no staging/production settings or deployments changed, and no new sign-in is requested here. [Development evidence](<../COSMIC ORM/COLLECTION_READ_AUTHORITY_DEVELOPMENT_ACCEPTANCE_2026-11-22.json>).

After staging passes, I will send the exact GitHub run link. Sign in as **dellams**, open **Review deployments**, select `oasis-production-gated`, inspect the candidate/staging evidence and click **Approve and deploy** only if satisfied. I will not approve on your behalf. Approval is not needed yet; there is no accepted staging candidate waiting today.

The gate promotes the same source SHA and pinned dependencies, not a byte-identical prebuilt container image. Live end-to-end proof remains incomplete until staging, your approval and production acceptance all pass.

### 5. Separate remaining task: OurWorld Unity Cloud

- Open 27 December 2026, Gaia (GPT). The existing Actions billing issue also prevents [Our World #29](https://github.com/NextGenSoftwareUK/Our-World/pull/29) from running Unity Play Mode. [The Unity job](https://github.com/NextGenSoftwareUK/Our-World/runs/161236209970) was rejected before runner startup. Check the organisation’s Billing and plans for failed payments or an Actions spending limit. Once resolved, Gaia can verify the latest branch in CI. No Unity credentials are needed in chat.

Follow [the detailed OurWorld access guide](<../Our World/OURWORLD_UNITY_CLOUD_ACCESS.md>). Owner actions:

- [ ] Sign in to [Unity Cloud](https://cloud.unity.com/), select/create the intended OurWorld project in your organization, and approve the permitted Build Automation scope/budget.
- [ ] Create a scoped Build Automation service account/key for that project.
- [ ] In [OASIS Actions secrets](https://github.com/NextGenSoftwareUK/OASIS/settings/secrets/actions), save `UNITY_CLOUD_KEY_ID` and `UNITY_CLOUD_SECRET_KEY` as repository secrets.
- [ ] In [OASIS Actions variables](https://github.com/NextGenSoftwareUK/OASIS/settings/variables/actions), save `UNITY_CLOUD_ORG_ID` and `UNITY_CLOUD_PROJECT_ID`.
- [ ] Authorize Unity's read access to `NextGenSoftwareUK/Our-World` and required private dependencies/LFS assets only.
- [ ] Tell me the entries are saved, which build targets you approve, and the build/spend limit. Do not send key values.

I can then verify access and configure the Cloud project/integration within that approved scope. Saving credentials alone does not configure Cloud or prove a build. No legacy ULF/GameCI activation or unapproved billing will be used.

### What you do not need to do

Do not republish existing packages/releases, rerun old promotions, enable Railway push autodeploys, enable the staging Stripe webhook manually, or delete caches/environments. The HoloNET hosted-conductor verification repair is my remaining engineering work, not an owner setup task. Physical-device/two-device acceptance is separate and not proved by CI or publication.

Technical details: [staging-gate runbook](RAILWAY_STAGING_GATE.md) · [release status](OASIS_RELEASE_STATUS.md).

---

## Part C — Provider acceptance access (23–25 October 2026)

### Pending hosted-service test access for native data import — added 30 November 2026

- 2026-12-13 — Mira (GPT) found that both officially documented Firebase demo databases return HTTP 404. Hosted Firebase Realtime Database acceptance needs an approved disposable project and exact read-only teaching records. [Firebase REST examples](https://firebase.google.com/docs/database/rest/retrieve-data)
- 2026-12-13 — Mira (GPT) confirmed general public native import and virtual mapping on the actual [Azure Blob service](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49115695546), [Google Cloud Storage](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49104470070), [AWS S3](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49113915437) and [Tigris](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49113915438). The historical baseline below concerns owned credentials and private fixtures.

Status: open, optional. 63 providers can now import a caller's own data. These readers were verified only against local
stand-ins, so nothing is known about the hosted service itself: AWS S3 and AWS (MinIO, DynamoDB Local), Azure Blob
(Azurite), Google Cloud Storage and BigQuery (emulators), Zilliz Cloud (Milvus), Pinecone (Pinecone Local), Upstash and
Vercel KV (an Upstash-compatible proxy), Tigris (MinIO), Neon, Nile and Fly.io Postgres (stock PostgreSQL), RavenDB with a
client certificate (unsecured server only).

No reader yet because only the hosted service can verify one: Xata, Snowflake, Databricks, Redshift,
MotherDuck.

What only you can do: for any of these you want proven, create a free or test account with a small throwaway database and
give the agent a read-only credential through GitHub repository secrets (never in chat or source).

Unblocks: hosted verification of the readers above and the six missing readers. Nothing else waits on this.

### HyperDrive failover/replication/load balancing on hosted-only providers (track 5) — added 5 December 2026

Status: open, optional. Track 5 proves auto replication, load balancing and failover per provider in CI against a real
backend. These providers have no local or open-source server CI can run, so their cells stay unproven until a hosted test
account exists: Algolia, Cloudinary, Databricks, Redshift, Snowflake, Xata, MotherDuck, Oracle Object Storage (OCI),
Pinata, Cloudflare Workers KV (see the Cloudflare entry below), Lens v2, Upstash and Vercel KV (the open-source
Upstash proxy does not send the `upstash-sync-token` header the provider requires on every write, checked in CI run
47477527934 on 5 December 2026, so only a real Upstash database can prove them; secrets `UPSTASH_CI_REST_URL`,
`UPSTASH_CI_REST_TOKEN` for an empty test database). Discord uses the account already requested in HARNESS-PROVIDER-ACCOUNTS-2026-12-01 (`DISCORDOASIS_BOTTOKEN`,
`DISCORDOASIS_GUILDID`); no separate ask. PLAN has no local server: its cells need a PLAN API test account
(secrets `PLAN_CI_API_URL`, `PLAN_CI_API_KEY`). BigQuery: the provider saves with a MERGE whose source is a
one-row subquery (valid BigQuery), and the only emulator, goccy/bigquery-emulator 0.8.1, refuses it ("MERGE: source
must be a single-table reference", CI run 47491832995 on 5 December 2026), so only a real BigQuery test project can
prove its cells (secret `BIGQUERY_CI_SERVICE_ACCOUNT_JSON` for a project with an empty test dataset).

What only you can do: the same as the entry above. For any you want proven, create a free/test account with a small
throwaway store and add a scoped credential as a GitHub repository secret (never in chat or source); say which provider it
is for. One credential serves both the native import check and the track 5 check.

Unblocks: up to 33 of the remaining track 5 cells (11 providers x 3). Every other provider is being proven on local servers
or emulators meanwhile. Owner on the agent side: the HyperDrive track 5 session (Warp (Claude)).

### Approved retained SOLID init-wrapper change — 24 October 2026

- [x] David approved reconfiguring ONLY the existing `oasis-solid` container definition with Podman's built-in `--init` (reply: “sure”), preserving pinned image58bee7c3..., existing oasis-solid-data volume, protected identity and loopback127.0.0.1:13000. No further approval action is pending from David for this change. No download/new environment/data reset is authorized or needed; inherited `/usr/bin/catatonit` already exists.
- [x] Agent applied and verified the approved same-definition init change: PID1 podman-init/PID2 node; frozen authenticated read PASS; shutdown1008ms, exited143/OOMfalse, no SIGKILL. Volume/identity hashes match. This closes the observed read-only shutdown issue, not write-drain/crash durability or full provider/V2 acceptance. Details: [SOLID authentication](../HyperDrive-Providers/SOLID_AUTHENTICATION.md), resource ledger in the same task folder.

### Pending ActivityPub paged account-search acceptance — 24 October 2026

- [ ] Configure an existing authorized Mastodon test user token with `read:search` outside chat as `OASIS_ACTIVITYPUB_SEARCH_TOKEN`; provide non-secret instance origin through `OASIS_ACTIVITYPUB_SEARCH_INSTANCE` and a narrow known public-handle query through `OASIS_ACTIVITYPUB_SEARCH_QUERY`. Never put tokens/private emails in chat or the query. Reuse the existing suitable test identity; no account creation requested.
- [ ] Opt in with `OASIS_ACTIVITYPUB_SEARCH_LIVE=1`,then run only `AuthorizedMastodonAccountSearchTests` in the existing ActivityPub integration project under the shared build lease. This performs GETs only,with `resolve=false`; no status deletion/posting/remote-account resolution. Token scope and server search backend are enforced by the native API. The result must retain stable native/account projection identities and fully exhaust bounded pages; a public anonymous first page is NOT full search acceptance. Mastodon requires a user token for offset pagination. Source/local231controlled proof is documented in the ActivityPub audit,not counted as live authenticated certification.

### Pending ActivityPub authenticated status-delete acceptance — 24 October 2026

- [ ] Configure a protected user token for an existing authorized Mastodon test instance outside chat, with `write:statuses`. Supply only the non-secret instance origin and native ID of a specifically approved owned disposable status. Do not send the token in chat. No personal posts will be deleted or accounts created merely to obtain a green test.
- [ ] Explicitly approve deletion of that exact disposable status before live acceptance. If the instance is shared, coordinate ownership and rate limits first. No live POST/signup/federation write is currently authorized by these controlled tests.

Implementation/controlled200case gate is recorded in [ActivityPub audit](../HyperDrive-Providers/ACTIVITYPUB_PROVIDER_IMPLEMENTATION_AUDIT.md). Public8GET evidence is not authenticated mutation/ownership proof. Lost or invalid mutation acknowledgements must preserve original status identity for reconciliation, never trigger automatic DELETE replay. Reuse any existing suitable test identity/environment; no duplicate server setup requested.

### Pending local EVM authority/recovery decision — revalidated 23 October 2026

- [ ] Choose how to proceed with the preserved uncertain Ethereum/Web3 test outcomes: supply the original local chain state/RPC authority if available, or explicitly authorize preserving the historical outcomes as unverified while reusing the cached local runtime for an isolated new test-contract cohort. No public ETH/gas spending is proposed. Do not delete the old fixture or describe new-chain success as reconciliation of old transactions.

Current original `C:/Source/OASIS/Providers/Blockchain/TestProjects/NextGenSoftware.OASIS.API.Providers.Web3CoreOASIS.UnitTests/bin/Debug/net10.0/TestResults/Web3CoreRouting/routing.db` is827392bytes/SHA256`1A826BEFECEBFF8A6EC2628447FED96BE0575ABBC17A83E27C1817227CA69E96`, unchanged from documented44-operation original. Its old ephemeral chain authority was lost; no matching authority is established by starting another chain. The existing native runner still rejects before setup, and no node restart/reset/replay or original cleanup occurred. Detail/evidence: `Docs/WIP/HyperDrive-Providers/EVM_RECORD_HISTORY_GAPS.md`. Controlled selector/codec tests can continue but are not live-chain acceptance. This decision is separate from hosted Oracle/AWS credentials below.

### Pending AWS S3 live acceptance access — added 23 October 2026

- 2026-12-13 — Mira (GPT) qualified caller-selected public NOAA objects on the native AWS S3 service. The dedicated private application bucket and restricted reader below are still needed. [CI 49113471059](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49113471059)

25 October update: the SAME runner now also supports `-RecordLifecycle -StorageEncryptionKeyEnvironmentVariable OASIS_AWS_S3_STORAGE_ENCRYPTION_KEY` with the existing region/bucket/profile and explicit cost-approval arguments. Reserve an initially EMPTY exclusive `oasis-provider-acceptance/` prefix; do not use customer data or concurrent writers. This invokes the actual encrypted public provider through the shared OCI/S3 acceptance body, not only object transport. Nine public mutations plus queries/index/history observations can issue many more SDK requests; this is not a fee cap. Current-object cleanup does not purge retained bucket versions/delete markers or certify zero storage cost. Keep secrets outside chat/Git. Controlled signed-SDK tests pass; hosted execution remains pending an approved test account/bucket/profile/cost scope.

The guarded native transport entry point is prepared (not run against AWS): `Scripts/TestHosts/Run-AwsS3LiveAcceptance.ps1 -Region <region> -BucketName <isolated-test-bucket> -ProfileName <protected-profile> -ApproveCloudRequests`. Omit ProfileName only to use the explicitly configured SDK default credential chain. It reuses the existing .NET10 PowerShell/build outputs, checks source identity and requires deliberate cost approval; it does not install/build/provision. The fixed object is `oasis-acceptance/transport-probe`. Existing pending/success/interrupted-snapshot evidence blocks another run. Do not delete that evidence to force a retry. A successful transport probe is not full provider/IAM/billing/HyperDrive certification. S3 bucket versioning can retain billable versions even after the probe's current-object deletion; choose an appropriate isolated test bucket and review retention costs.

- [ ] Configure a least-privilege test identity outside chat using the AWS SDK default credential chain (for example a protected AWS profile or workload role), or protected explicit/session credentials. Tell us only the non-secret region, existing disposable test bucket and allowed test prefix. Do not send access secrets or private storage keys in chat.
- [ ] Confirm scoped permission for bucket HEAD/LIST and object GET/PUT/DELETE, including native conditional operations. If the bucket uses SSE-KMS, confirm the required KMS permissions and costs. Confirm request/storage/transfer cost limits before live tests; do not use customer records. Bucket creation is not part of activation or authorized implicitly.
- [ ] Persist a separate 32-byte storage-encryption key as canonical base64 in the protected environment variable `OASIS_AWS_S3_STORAGE_ENCRYPTION_KEY` (or configure another variable name). Preserve it for test reopens; the provider never generates a replacement. Signing credentials and storage encryption are separate.

Read-only inspection found no AWS-named process environment variables or default `C:/Users/david/.aws/config` / `credentials` files. This is not a claim that no AWS account/profile exists elsewhere. Controlled SDK tests do not establish live cloud access, fees, native durability or HyperDrive V2 acceptance. AWS clients require BOTH DynamoDB and S3; existing DynamoDB test results do not certify S3. Details: [AWS implementation audit](../HyperDrive-Providers/AWS_DIRECT_CONFIGURATION_AUDIT_2026-10-20.md).

### Pending Solana devnet NFT funding — 23 October 2026

- [ ] Fund the retained synthetic public address `Fi4AJCtDCehEVc7CiQVcHC9t57BmKk3B6gtMjWqA4Ffr` with **free Solana devnet test SOL only**, using the official [Solana faucet](https://faucet.solana.com/). Do not send mainnet/real-money SOL or share private keys. Latest read-only check24October16:25:46UTC verified official devnet genesis and finalized balance0lamports (slot514667749); no native NFT test can proceed unfunded. Existing wallet/SDK must be reused; no faucet retry/signing/broadcast was attempted in this check.

The earlier approved RPC faucet request returned an internal error and no signature. Its original pending journal remains preserved/unresolved; do not erase it or infer nonexecution from the current balance. A manual top-up is not closure of that historical outcome. Notify this session after funding so read-only authority/balance can be checked before any approved devnet mint/transfer/burn. Native test costs/rent must be recorded; free test-SOL authorization is not production-sponsored spending approval. Details: [Solana checkpoint](../HyperDrive-Providers/SOLANA_SUBMISSION_CONCURRENCY.md).

### Pending Oracle Cloud test access — added 23 October 2026

- [ ] **Cloud account/tenancy name or sign-in:**25October read-only browser check reached the blank “Cloud Account Name” prompt at Oracle Cloud Sign In, not the tenancy console. Provide the test account/tenancy name (not a password), or sign in yourself through the visible Oracle tab and tell this session when ready. No account, API key, permission or paid resource was created. Existing default OCI profile/process configuration is still absent from the checked locations; nondefault profiles can be reused if you supply their non-secret paths/names. Never send passwords, private keys or wallet secrets in chat. This is in addition to the isolated database/bucket and cost-scope details below, not hosted acceptance itself.

- [ ] **Existing Oracle schema review before deployment:** identity USERNAME/EMAIL columns now require explicit character length semantics (new bootstrap uses `VARCHAR2(256 CHAR)`). Existing BYTE schemas are rejected for review, not automatically altered. Have the DBA inspect existing values, capacity and indexes before any migration; do not blindly narrow wider columns. Only verified-empty local test identity tables use the guarded test upgrade. Details: [Oracle client readiness](../HyperDrive-Providers/ORACLE_CLIENT_PRIORITY.md).

The retained local Oracle test schema is already upgraded and verified; David need not repeat that operation. The unchecked review above applies only to existing hosted/client schemas before deployment.

Oracle is the first provider priority (both database and object storage), followed by AWS. Local Oracle Free and signed SDK loopback tests do not replace live cloud acceptance. David plans to check access tomorrow; no new paid resources are authorized by this checklist.

- [ ] **Autonomous Database:** provide an isolated test database's connection/service name and test username; configure its password securely outside chat. If wallet-based access is required, place the wallet locally and share only its path and connection alias. Keep customer data out of the test database.
- [ ] **Database read-only preflight target:** provide the approved `DB_UNIQUE_NAME`, effective test schema/session username and actual service name (non-secret target identity). Configure the full test connection through a protected environment variable; share its NAME only, never the value. The separate `Run-OracleDatabaseLivePreflight.ps1` requires these exact identities and explicit `-ApproveCloudReadRequests`, observes TCPS on its inspection connection and validates existing canonical schema with provisioning denied. It does not execute the local fixture's triggers/DDL/CRUD or provision any cloud resource. Connection/read requests and database compute can still incur charges. Wallet/certificate/server-name validation policy requires separate review; a TCPS observation is not full TLS/security certification.
- [ ] **Database bounded provider CRUD approval:** after reviewing the isolated existing schema and cost limits, the SAME command's `-RecordLifecycle -ApproveCloudWriteRequests` mode exercises nine public mutation calls and exact owned current-row cleanup, with original intent/hash preservation and no DDL/retry/error cleanup. It requires the same approved target and protected connection VARIABLE NAME. Nine is NOT a request/fee cap: verifier record reads alone currently total76, excluding provider/history/index/catalog SQL. Current-row absence does not erase undo/redo/logs/backups or certify zero storage cost, hosted durability, wallet/certificate policy, every provider connection or full V2. Review those separately; do not run the broad local trigger/fault suite against a cloud/client schema. [Command and scope](../HyperDrive-Providers/ORACLE_CLIENT_PRIORITY.md#guarded-sql-provider-acceptance-entry-point).
- [ ] **OCI Object Storage:** identify an isolated disposable test bucket, its region, namespace and bucket name. Configure a local OCI API-key profile with the required test-bucket permissions; share only its profile name and configuration-file path. Keep the private key in its protected file, never in chat or Git.
- [ ] **OCI encrypted record acceptance:** configure a separate persisted32byte storage-encryption key as canonical base64 outside chat, for example in `OASIS_ORACLE_OBJECT_STORAGE_ENCRYPTION_KEY`. Provide only the VARIABLE NAME, never its value. Reserve the initially EMPTY, exclusive `oasis-provider-acceptance/` prefix in the isolated bucket for this bounded record gate; no customer records or concurrent writers. The existing transport probe uses a different prefix and does not certify records.
- [ ] Confirm any cloud cost limits before paid provisioning or testing. Requests, database compute and retained storage may incur charges; no exact cost is established yet.

A guarded native OCI transport runner is now prepared: [command, approval guard and uncertain-outcome handling](../HyperDrive-Providers/ORACLE_CLIENT_PRIORITY.md#guarded-oci-live-transport-entry-point-prepared--not-cloud-certified). Its current probe includes native object listing after creation and deletion: twelve nominal SDK requests with single-page listings; pagination may add requests, so this is NOT a billing/request cap. Confirm bucket inspection and scoped object LIST/read/create/replace/delete permissions and request/egress/storage cost limits. It uses your existing profile and isolated test bucket; do not run it against customer data. Its native probe does not replace full provider/encryption/IAM/HyperDrive acceptance. No live cloud request has been made by preparing its local controls.

Default local OCI configuration was absent at the latest check; nondefault profiles may already exist and should be reused. Do not create duplicate environments. Detailed implementation/test status: [Oracle client readiness](../HyperDrive-Providers/ORACLE_CLIENT_PRIORITY.md).

The optional `-RecordLifecycle -StorageEncryptionKeyEnvironmentVariable <variable-name>` scope on the SAME guarded `Run-OracleObjectLiveAcceptance.ps1` runs the actual public provider, not just object transport. It requires all existing profile/region/namespace/bucket and `-ApproveCloudRequests` arguments. Nine acknowledged public mutations plus queries, private-index enumeration, native readbacks and cleanup can generate MANY more SDK requests than the transport probe; nine is NOT a request/fee cap. Confirm request/egress/storage limits before executing. Pending/report/atomic-next evidence fences another run; unknown writes are preserved without retry/error cleanup. Local signed-SDK validation is not hosted success.

**Retention/cost warning:** [OCI bucket versioning](https://docs.oracle.com/en-us/iaas/Content/Object/Tasks/usingversioning.htm) can retain previous versions and delete markers after current-object deletion, with continuing storage charges. Empty current listing is not physical erasure or zero retained storage. Select/review the isolated test bucket's versioning/retention policy and cleanup authority before testing; this runner does NOT alter bucket policy or purge native object versions. Its report explicitly marks bucket-version/fee/HyperDrive/full-provider verification false. Never delete original uncertainty evidence or user versions to force a green gate.

### Pending provider credential action — CoinGecko

- [ ] Revoke/rotate the previously embedded CoinGecko credential if active. Configure its replacement as `COINGECKO_DEMO_API_KEY` in the retained test environment, not in chat or source control. Live quote verification remains pending.

---

### Pending Cloudflare Workers KV native acceptance — added28October2026

The real REST/shared encrypted adapter passes52controlled core checks plus25protocol/metadata controls. Hosted acceptance still needs a dedicated owned namespace and scoped KV read/write token. No Cloudflare account/namespace or installation was created; process configuration and three standard Wrangler profile locations were empty.

Configure account/namespace/token and the separately persisted32-byte storage key outside chat using the `OASIS_CLOUDFLARE_CONFORMANCE_*` variables listed in [the scoped baseline](../HyperDrive-Providers/CLOUDFLARE_KV_STORAGE_BASELINE.md). The opt-in native suite preserves actual failures. Workers KV's native eventual consistency, same-key write limit and lack of CAS/transactions remain contract gates even with credentials; do not assume a controlled pass certifies immediate visibility or current credential authority. A stronger authority/Durable Objects design is separate from this KV adapter.

## Part D — Older owner actions (14–15 October 2026)

Things only you can do: they need your phone, your accounts, admin rights or a decision.
Everything else is done or in progress. Last updated 2026-10-14.

Tick them off as you go; tell Claude when one is done and it will pick up the next step.

---

### 1. Publish HoloNET 4.1.0 to NuGet

> **Superseded, nothing to do (31 October 2026).** HoloNET is now published from the OASIS repo's own secrets through
> `publish-holonet.yml` (NuGet 4.2.0 to 4.5.1 are live, each with a GitHub release and its packages attached), so the
> two secrets on the `holochain-client-csharp` fork below are not needed. Kept for the record.

**Why:** 4.1.0 (Holochain 0.7 support) is ready but can't publish until the fork has two secrets.
Claude can't handle API keys or tokens, so you add them.

1. Create a NuGet API key at <https://www.nuget.org/account/apikeys> with **Push** for `NextGenSoftware.Holochain.HoloNET.*`, then:
   ```bash
   gh secret set NUGET_API_KEY -R NextGenSoftwareUK/holochain-client-csharp
   ```
2. Create a fine-grained GitHub token at <https://github.com/settings/personal-access-tokens/new>:
   resource owner **NextGenSoftwareUK**, repositories **HoloNET-ORM, HDK, HyperNET, API**, permission **Contents: Read-only**. Then:
   ```bash
   gh secret set PRIVATE_SUBMODULE_PAT -R NextGenSoftwareUK/holochain-client-csharp
   ```
3. Tell Claude. It runs the publish, checks NuGet and creates the v4.1.0 GitHub release.
   (Details: `holochain-client-csharp/RELEASE-4.1.0.md`.)

### 2. Test on your phones

**Why:** everything mobile has passed on emulators/simulators only.

**Android:** plug in the phone with **USB debugging** on (Settings → Developer options) and accept the "Allow USB debugging" prompt.
Claude installs the 0.7 shared runtime and runs the bridge test; you'll only need to tap "approve" on one notification.

**iPhone:** needs a Mac (or a device farm). The simulator tests pass in CI.

### 3. Compact the WSL disk (administrator required; updated 2 November)

**2 November evidence:** cleanup recovered about16.1GB of Windows artifacts; latest free60.9GB. WSL trim/cache cleanup completed and Ubuntu stopped. The98.6GBVHD still holds92.3GBof used filesystem data, so compaction alone offers roughly6GB, not80GB. This agent is not elevated; administrator compaction remains pending. [Measured recovery/retention plan](../Cleanup/DISK_RECOVERY_CURRENT.md).

**Decision resolved 2 November 2026: KEEP BOTH.** David explicitly retained `/home/dellams/miniforge3` (34.5GB) and `/home/dellams/art-ml-models` (2.8GB). Exclude both from cleanup; do not ask again unless David changes this decision. Existing provider containers/volumes/chain ledgers also remain preserved; no blanket prune or dataset reset authorized by their stopped state.


In **Ubuntu**:
```bash
sudo fstrim -av
```
Then in an **admin PowerShell**:
```bash
wsl --shutdown
```
```bash
diskpart
```
At the `DISKPART>` prompt:
```
select vdisk file="C:\Users\david\AppData\Local\Packages\CanonicalGroupLimited.Ubuntu_79rhkp1fndgsc\LocalState\ext4.vhdx"
attach vdisk readonly
compact vdisk
detach vdisk
exit
```
Don't use `wsl --manage ... --set-sparse --allow-unsafe` (WSL warns it can corrupt the disk).

Personal Miniforge and ML models are retained by David's 2 November decision.
Other personal ML resources are not authorized for removal.

### 4. Check Vercel before deleting old branches

**Why:** Max's guides say **www.oasisweb4.com** deploys to Vercel from the OASIS **`max-build2`** branch.

1. In Vercel, open the oasisweb4.com project → Settings → Git. Note the repo and production branch.
2. If it's `NextGenSoftwareUK/OASIS` / `max-build2`: point it at the `oasisweb4.com` repo first (or tell Claude to).
3. Then tell Claude to delete the OASIS **`main`** and **`max-build2`** branches. Everything on `main` is backed up in the private
   `OASIS-main-archive` repo and its projects are split into their own private repos.

### 5. Decide: Max's newer oasisweb4 site

`main` had a newer version of the website (login, mobile menu fixes). It's in `OASIS-main-archive` and on the
`from-oasis-main` branch of `oasisweb4site`. Adopt it, or keep the current site?

### 6. Run one PowerShell script (permission was blocked for Claude)

Downloads the pinned iOS conductor release and checks its SHA-256s:
```bash
pwsh -File Scripts/fetch_holochain_ios_runtime.ps1
```
(from `C:\Source\OASIS`). Tell Claude if it fails.

### 7. Optional: Git LFS budget

The org's Git LFS budget is used up, so `OASIS-main-archive` holds LFS pointers rather than copies (the files stay in the OASIS repo's
LFS storage). Raise the budget in the org's billing settings if you want the archive self-contained.

### 8. Watch the upstream Holochain PRs

Offered to `holochain/android-service-runtime`; reply to any review comments, or tell Claude to:

- [#149](https://github.com/holochain/android-service-runtime/pull/149): client parcelers for 0.7
- [#150](https://github.com/holochain/android-service-runtime/pull/150): Tauri service plugin network config for 0.7
- [#151](https://github.com/holochain/android-service-runtime/pull/151): iOS support

### 9. Decisions from the HoloNET testing: done

1. **Synchronous methods now wait for and return the result** (you chose this, 2026-10-14). 66 methods; events still fire.
   Behaviour change for anyone relying on the old immediate return; noted in the CHANGELOG for 4.1.0.
2. **Holochain capability-grants bug**: already reported upstream
   ([holochain/holochain#5950](https://github.com/holochain/holochain/issues/5950)) and fixed in **Holochain 0.7.1**
   (released 2026-10-14). HoloNET's workaround is correct on 0.7.0 and 0.7.1.

---

### 10. Holochain 0.7.1: hApps rebuilt (informational, done)

HoloNET supports **both 0.7.0 and 0.7.1** (96/96 live tests pass on each). The OASIS hApp's **main now builds for
0.7.1** (hdk 0.7.1 / hdi 0.8.1). A 0.7.0 conductor needs the tag `holochain-0.7.0`, because the two builds aren't
interchangeable ("callback has invalid parameters").

### Status: HoloNET test coverage (measured 2026-10-15)

- **1,647 tests; 1,637 pass on both Holochain 0.7.0 and 0.7.1**, plus 10 conductor auto-start tests (run on request).
- **HoloNET.Client line coverage 95.1%, branch 85.4%** (was 54.9% / 49.6%).
- The push found and fixed **about 40 real bugs**, including calls that could hang forever, decoders that never matched
  the 0.7 wire format, and "shut down all conductors" killing every `rustc` process on the PC. The full list is in
  `holochain-client-csharp/CHANGELOG.md`. Two shared libraries got fixes too (NextGenSoftware.Logging, .WebSocket).
- **Not 100%, on purpose:** the remaining ~285 lines are defensive `catch` blocks and fallbacks that can't run any more
  after the fixes, the "show the conductor window" option (would pop up windows during tests), and generated code.
  Covering them means deleting the safety nets, which would make HoloNET less robust.
- HoloNET now bundles **Holochain 0.7.1 and 0.7.0** (Embedded package), selectable with `EmbeddedHolochainVersion`.
- Windows Firewall: tests run `holochain.exe` only from `%APPDATA%\NextGenSoftware\HoloNET\0.7.0\` and `\0.7.1\`.
  Allow each once and it won't ask again.
- Still no Unity test project; the TestHarness is a manual demo app.

---

## Part E — HoloNET sites and keys (31 October 2026)

### E1. Add three DNS records for the new HoloNET sites

**Context:** HoloNET, docs.holonet.oasisomniverse.one, learn.holonet.oasisomniverse.one and sandbox.holonet.oasisomniverse.one.
**Why:** all three sites are built, deployed on Vercel and their domains are verified, but `oasisomniverse.one` DNS is hosted
at NameSilo (nameservers `ns1-3.dnsowl.com`), not Vercel, so the names don't resolve until you add the records. HTTPS
certificates are issued automatically once they do.
**Action:** at NameSilo, in the DNS records for `oasisomniverse.one`, add:

| Type | Host | Value |
|---|---|---|
| CNAME | `docs.holonet` | `805b005e3c43a61c.vercel-dns-016.com` |
| CNAME | `learn.holonet` | `d7fd0ebb133fee9e.vercel-dns-016.com` |
| CNAME | `sandbox.holonet` | `4ddb2653e3e287ed.vercel-dns-016.com` |

(The same way `holonet.oasisomniverse.one` is set up.) Then tell Claude; it checks the sites load.
**Status:** done; docs, learn and sandbox.holonet.oasisomniverse.one all answered HTTPS 200 on 30 November 2026. **Details:** Vercel projects `holonet-docs-site`, `holonet-learn-site` and
`holonet-sandbox-site`; repos NextGenSoftwareUK/HoloNETDocsWebsite, HoloNETLearnWebsite and HoloNETSandboxWebsite; docs and learn are generated by
`holochain-client-csharp/scripts/build-sites.py`.

### E2. Rotate the Arbitrum testnet key and the block-explorer API key

**Context:** OASIS repo, `Providers/Blockchain/*`.
**Why:** a testnet chain private key (Arbitrum Sepolia, also reused in the Polygon, Rootstock and Web3Core configs) and a
block-explorer API key were committed. I removed them from every file on 16 October 2026 (the Arbitrum test harness now reads
`OASIS_TEST_CHAIN_PRIVATE_KEY`), but both are still in git history, so treat them as exposed.
**Action:** stop using that key (it's a testnet key, so move any test funds out first), generate a new one for local use, and
revoke/regenerate the block-explorer API key at the provider. Optionally purge history. Never paste the new values into chat.
**Status:** open, 31 October 2026.

### E3. HoloNET sandbox: with WEB4 and standalone, side by side (decided 1 November 2026, extended 7 December 2026)
**Context:** sandbox.holonet.oasisomniverse.one should work like the web4 and web6 sandboxes: a Vercel page in front of https://dev.api.web4.oasisomniverse.one (throwaway avatar per visitor, `OASIS.Sandbox.Enabled`). The separate HoloNET sandbox service is no longer needed in production.
**Why:** the WEB4 API image (`Docker/Dockerfile.web4`) has no Holochain conductor, so the HoloOASIS provider (`ws://localhost:8888`) has nothing to connect to in dev or live. See E5.
**Action:** none here. The current design, status and the one open decision (the standalone service) are in the 7 December parts below.

30 November: the published page still calls the separate service at `https://api.sandbox.holonet.oasisomniverse.one`, which has no DNS record and no recorded target, so the page cannot run (demo step 7). No record is needed from you: under this decision the page moves to dev WEB4. That is engineering work (the page and a WEB4 equivalent of its session calls) and depends on E5.

**7 December, David's decision (passed on by the Tech Lead):** "I think be good to have both so in the sandbox you can see HoloNET/HyperNET with web4 integration and also standalone and that includes the protoype too, be interesting to compare reuslts". This replaces "The separate HoloNET sandbox service is no longer needed in production" above. The two modes share one page:
1. **With WEB4:** through dev WEB4 and the Holochain conductor it already runs (see E5). The "Why" above is out of date.
2. **Standalone:** HoloNET and HyperNET on their own conductor, with no WEB4.

The page will also compare the two, and say that the hosts differ.

**Update, 8-9 December (HoloNET sandbox session):**
- **HoloNET 4.6.3 and NextGenSoftware libraries 2.0.5: published.** You typed yes in the HoloNET sandbox session. All 77 HoloNET packages and 6 libraries are on nuget.org and install in a fresh app. GitHub releases: v4.6.3 (holochain-open-dev/holochain-client-csharp), v2.0.5 (NextGenSoftware-Libraries), and v4.6.2 now lists its known issues. Nothing more for you on 4.6.3.
- **HoloNET 4.6.4 (the HyperNET fixes): action for you.** It passes every check (15/15, the live tests on 0.7.0 and 0.7.1, the Embedded variants, and a full rehearsal against 4.6.3), and the Tech Lead has approved the notes. Type your yes in the HoloNET sandbox session to publish it.
- **The standalone sandbox service: created and working** (your yes, typed in that session). Railway project OASIS, dev environment only, service `holonet-sandbox`, at https://holonet-sandbox-dev.up.railway.app (Railway's own address, no DNS change). Measured on the live service: 67 MB before anyone uses it; 11.5 s from a stopped conductor to the first answer from Holochain; about 620 MB while in use; and after 10 minutes without use the conductor is stopped (no Holochain process left) and memory is back to 103 MB. Railway's sleep setting is on. No secrets were needed. Nothing for you to do.
- **WEB4 mode:** the 1,500 MB conductor limit fits (CI run 47985721274: 2,223 of 3,072 MiB at peak). A CI test-setup fault in the out-of-memory step is fixed and being rerun. Then the branch is merged and the Tech Lead turns on `OASIS_SANDBOX_HOLONET` on dev WEB4. Nothing for you to do.

**Update, 13 December (HoloNET sandbox session): HoloNET 4.6.4 and 4.6.5 are published.** You typed yes for each in the HoloNET sandbox session. All 77 packages are on nuget.org at 4.6.5 (verify-nuget) and the v4.6.5 GitHub release has 160 assets. The 4.6.4 item above is done. Nothing for you to do. Next HoloNET release, 4.6.6 (HyperNET integration tests and harness, and a fix for leaving a zone after a timed-out leave), will need your yes typed in that session once it passes its checks.

**8 December, state today (corrects the parts above that say there is no separate service):**
- **Your decision (passed on by the Tech Lead, 8 December):** the HoloNET sandbox is its own Railway service, separate from the WEB4 sandbox, with two modes: (1) WEB4 integration, showing HoloNET through WEB4's built-in HoloOASIS provider, and (2) standalone HoloNET. It sleeps after 10 minutes with no visitors and wakes on request, so it costs close to nothing when idle. You have approved it on that basis.
- **Not created yet.** Creating it makes a new Railway resource, so the session doing it needs your yes typed in that session. After it is created: Railway sleep and the idle gate on, idle and awake memory measured, sleeping confirmed, both modes checked end to end, and the address reported here.
- **With WEB4 mode:** two visitors now use everything in CI (a race between WEB4's read and a visitor's save is fixed). The conductor's 1,200 MB limit was too low after full use, so it is now 1,500 MB; CI run 47985721274 checks that this fits in WEB4's 3 GB with 512 MB to spare. If it doesn't, HyperNET stays in the standalone mode only and `OASIS_SANDBOX_HOLONET` stays off.

**Standalone service (superseded on 8 December, see above: approved, not created yet).** It was **not approved and not created** on 7 December. Estimated Railway usage, on top of any plan fee and without traffic: about $2 a month at 1 hour of use a day, about $6 at 6 hours, about $21 if two visitors used it non-stop, and about $60 if it ran at its peak all month. It peaks at about 1.9 GB of memory (measured in CI), and uses about 60 MB when nobody uses it, because its conductor stops after 10 idle minutes. Railway's own address should be enough, so no DNS change. If no, the page works with WEB4 only, and people can run the standalone mode on their own computer. **Status:** the Tech Lead gave you the price on 7 December 2026; waiting for your answer. The With WEB4 mode does not depend on it. Nothing is deployed yet (branch `work/holonet-sandbox`).

**Railway step: nothing for you to do.** You signed in to Railway on this PC on 7 December 2026, so the Tech Lead will set `OASIS_SANDBOX_HOLONET=true` on dev WEB4 (never production) once the branch is tested and merged. It is not a secret, and removing it turns the sandbox off again. The Tech Lead has read the dev settings it depends on: the HoloOASIS demo and on-demand sidecars are on, and the idle time is the default of 10 minutes.

**Your rule for memory (passed on by the Tech Lead):** nothing Holochain runs until it is needed, and it stops after 10 minutes without use. Both modes are being built that way. **Status:** in testing on the branch, 7 December 2026.

**HoloNET 4.6.3 release: you said yes on 8 December (passed on by the Tech Lead); waiting for your yes in the session that publishes.** The sandbox work found faults in the published HoloNET client, and the fixes reach users only through a new release: 83 NuGet packages (77 HoloNET at 4.6.3 and 6 NextGenSoftware libraries at 2.0.5).
- **What it fixes:** calls made at the same time could fail, connecting to a new address could go to the old one, disconnecting could throw if the conductor had already cut the connection, and the packages for Holochain 0.7.0 only contained the OASIS hApp built for 0.7.1.
- **Where it stands (8 December 2026):** the fixes are on branches and every check passes: the client tests on Holochain 0.7.0 and 0.7.1 (45/45 each), compatibility with the published versions, and a full packaging rehearsal of all 83 packages that published nothing (CI runs 47933926076 and 47965437791). The Tech Lead has the results to give you.
- **Release notes (8 December):** written and approved by the Tech Lead. The 4.6.2 notes had three faults (library packages repeated the 4.6.1 notes, templates made projects on older HoloNET, the 0.7.0 hApp issue was not mentioned); the release script now writes every package's notes from the changelog and refuses a release whose packages differ.
- **Action:** type your yes in the HoloNET sandbox session so it can merge and publish. A published NuGet version cannot be replaced, so nothing is merged to main or published before then.

### E4. Create a new NuGet API key for HoloNET 4.6.0 (the old one has expired)

**Context:** HoloNET 4.6.0, GitHub Actions workflow `publish-holonet.yml` in NextGenSoftwareUK/OASIS (secret `NUGET_API_KEY`).
**Why:** 4.6.0 is built, tested and ready (29 packages: 7 libraries x 4 conductor variants + the `dotnet new` template pack; the dry run on GitHub passed
the manifest check, packing, verification and the install smoke test). The real publish on 1 November 2026 failed at the NuGet push: nuget.org answered
403 "The specified API key has expired", for every package, so nothing was published. The currently published Client (4.5.0) cannot be installed because it
depends on a package that does not exist; 4.6.0 fixes that.
**Action:** at https://www.nuget.org/account/apikeys create a new API key (Push new packages and package versions; glob pattern `NextGenSoftware.*`), then
put it in the `NUGET_API_KEY` secret of NextGenSoftwareUK/OASIS (Settings > Secrets and variables > Actions). Never paste the key into chat. Then tell Claude;
it re-runs the publish (about 25 minutes), attaches the packages to the v4.6.0 GitHub release and checks every package is on nuget.org.
**Status:** superseded, nothing to do (corrected 7 December 2026): later versions, up to 4.6.2, have been published since. **Details:** failed run https://github.com/NextGenSoftwareUK/OASIS/actions/runs/41338513590 (the step "Push to NuGet.org").

---

## Part F — COSMIC ORM / CQL demo owner decisions (31 October 2026)

Current owner decision: **1 November 2026: David explicitly authorized as many Development pushes as needed to test and fix the live demo. Do not ask again for daily-cadence exceptions for this work.** Production/master promotion and new hosting spend remain outside this authorization.
See [COSMIC current status](../COSMIC%20ORM/CURRENT_STATUS.md).

| Item | Status / David's decision | When action is needed |
|---|---|---|
| Existing development Wizard/admin session for CQL source recovery (3 November2026) | **David offered an existing Wizard account;awaiting local sign-in**. Code deployed;27controlled cases/live401+403 pass. Secure local helper and4offline checks ready. 11 November UTC: Development fd40b1ad12 still reports Hedera and Nostr unavailable. Hedera timed out waiting for response headers (15,017 ms) and Nostr returned HTTP 503 on WebSocket connect. Operator sign-in remains pending on this laptop. Later on 11 November, c39eba5cd1 started both readers and Hedera public 3/2 and Nostr filtered 2 passed live HTTP. Recovery is deferred while those sources are ready; retain this action for a future failed source. Aptos now reports CQL_SOURCE_UNAVAILABLE on Development 94fe19c958 after startup HTTP 404; four GETs from the live container later passed. The protected operator session is absent on this laptop. Later on 11 November, Development 371f3d5dc4 activated Aptos on startup and its native public HTTP presets passed 3/2. Sign-in is deferred while the source is ready. | In your own terminal run `python Scripts/Sandbox/Prepare-CqlRecoveryOperatorSession.py` from `C:/Source/OASIS2` (current laptop), enter your existing development Wizard username/password privately,then tell the agent sign-in is complete. No password/token in chat,account creation or role promotion. Needed only if operator recovery is required again;agent owns tests/recovery/journalling. 11 November UTC latest: Development c686a8618d reached 105 available sources and Nostr again returned HTTP 503 during WebSocket activation. Existing operator recovery remains conditional on Nostr still being unavailable after the queued IPFS publication rollout. Earlier signed-event and private-cohort results are retained. 11 November UTC: live WEB4 ea614f3fc6 reports Hedera activation timed out awaiting response headers after 15,008 ms with no HTTP status. Nostr's relay returned HTTP 503 during WebSocket upgrade (NotAWebSocket). Discovery remains 104/106. The protected Development Wizard session is absent on this laptop. Keep the existing operator recovery action open. [Secure steps](../COSMIC%20ORM/CQL_SOURCE_RECOVERY.md#secure-local-sign-in). 12 November UTC: 922321a8aa9d returned 104/106 ready. Hedera timed out before response headers after 15,008 ms. The protected Wizard session directory is absent on this laptop; the existing secure sign-in action applies. 12 November Cancun time. The exact Solr WEB4 rollout reached 106/107 ready. Hedera alone remains unavailable after a 15,010 ms activation response-header timeout. Nostr recovered. The protected local operator session is still absent. The existing Wizard sign-in is now needed to run a targeted Hedera recovery and verify both public presets.  12 November Cancun time. David signed in and Wizard authority was verified. One targeted Hedera recovery advanced generation 1 to 2 and returned HTTP 503 / CQL_SOURCE_UNAVAILABLE. The temporary refresh session was revoked and local encrypted credentials removed. Engineering owns the remaining mirror response-header timeout. No owner action is pending for this attempt. 14 November Cancun time: Hedera and HoloOASIS passed on Development 1ebcb3b772c5. Nostr alone is unavailable after relay upgrade HTTP 521. A later anonymous relay upgrade from the live container returned 101. The protected Wizard session is absent. Use the secure command in this row for one targeted Nostr recovery so the existing signed presets can be checked on live WEB4. The subsequent sign-in returned an application-level password rejection and issued no session. The rejected protected response and intent were archived locally. David requested reuse of a successfully issued Windows-protected session for future recoveries while valid. No password is retained. 15 November UTC: completed for Nostr. Development d7807ff87c7c verified the original three-event and two-event direct and federated CQL presets using the reviewed Primal relay. No additional Wizard sign-in is required for this recovery. |
| Existing development Wizard/admin session for CQL source recovery (3 November2026) | **David offered an existing Wizard account;awaiting local sign-in**. Code deployed;27controlled cases/live401+403 pass. Secure local helper and4offline checks ready. 11 November UTC: Development fd40b1ad12 still reports Hedera and Nostr unavailable. Hedera timed out waiting for response headers (15,017 ms) and Nostr returned HTTP 503 on WebSocket connect. Operator sign-in remains pending on this laptop. Later on 11 November, c39eba5cd1 started both readers and Hedera public 3/2 and Nostr filtered 2 passed live HTTP. Recovery is deferred while those sources are ready; retain this action for a future failed source. Aptos now reports CQL_SOURCE_UNAVAILABLE on Development 94fe19c958 after startup HTTP 404; four GETs from the live container later passed. The protected operator session is absent on this laptop. Later on 11 November, Development 371f3d5dc4 activated Aptos on startup and its native public HTTP presets passed 3/2. Sign-in is deferred while the source is ready. | In your own terminal run `python Scripts/Sandbox/Prepare-CqlRecoveryOperatorSession.py` from `C:/Source/OASIS2` (current laptop), enter your existing development Wizard username/password privately,then tell the agent sign-in is complete. No password/token in chat,account creation or role promotion. Needed only if operator recovery is required again and for Matrix activation diagnosis on Development 91493edb. The Matrix aliases resolve from that instance. Hedera and Blockscout previously passed public HTTP. Hedera activation cancelled again on 4907da23 and also needs the operator session for recovery. The recovery laptop has no retained operator session. Engineering owns recovery and verification. 11 November UTC latest: Development c686a8618d reached 105 available sources and Nostr again returned HTTP 503 during WebSocket activation. Existing operator recovery remains conditional on Nostr still being unavailable after the queued IPFS publication rollout. Earlier signed-event and private-cohort results are retained. 11 November UTC: live WEB4 ea614f3fc6 reports Hedera activation timed out awaiting response headers after 15,008 ms with no HTTP status. Nostr's relay returned HTTP 503 during WebSocket upgrade (NotAWebSocket). Discovery remains 104/106. The protected Development Wizard session is absent on this laptop. Keep the existing operator recovery action open. [Secure steps](../COSMIC%20ORM/CQL_SOURCE_RECOVERY.md#secure-local-sign-in). 12 November Cancun time. The exact Solr WEB4 rollout reached 106/107 ready. Hedera alone remains unavailable after a 15,010 ms activation response-header timeout. Nostr recovered. The protected local operator session is still absent. The existing Wizard sign-in is now needed to run a targeted Hedera recovery and verify both public presets.  12 November Cancun time. David signed in and Wizard authority was verified. One targeted Hedera recovery advanced generation 1 to 2 and returned HTTP 503 / CQL_SOURCE_UNAVAILABLE. The temporary refresh session was revoked and local encrypted credentials removed. Engineering owns the remaining mirror response-header timeout. No owner action is pending for this attempt. |
| Consolidated Development batch timing (31 October) | **Approved; published** — David replied “Publish one consolidated batch now”. Development now parent57174def3/Core6bbd015, both remote-verified; newer public-provider expansion remains on its separate task branch | One additional consolidated Development publication authorized. No master/production promotion or hosting spend. [Scope/evidence](../COSMIC%20ORM/HOSTED_SANDBOX_INTEGRATION_PLAN.md#consolidated-release-preflight--31-october-2026). |
| Default-routing follow-up publication (31 October) | **Approved and deployed, 1 November 2026** — David replied “Publish correction now”; Development051ac6af7 is live, Railway d8876691 SUCCESS; Default preservation and three-source failover verified for the live-found V2 controller acquisition bug.13guard+61controllerHTTPtests pass0skips; original routing fixture/3replicas preserved | First approved extra batch57174def3 deployedSUCCESS, revealing Default is bound toMongo before balancing. Dailycadence exception needed for another deployment. No provider expansion/Corepin/hosting spend. [Root cause/tests](../COSMIC%20ORM/HOSTED_SANDBOX_INTEGRATION_PLAN.md#live-default-routing-root-cause-and-scoped-fix--31-october-2026). |
| Expansion SDK packaging correction (1 November) | **Approved and published, 1 November 2026** - David replied Publish packaging correction now. Development89681ce40 is pushed and remote-verified; observe its exact deployment before enrollment. Expansion build failed before enrollment; the prior routing release remains live | Seven Polkadot imported modules were omitted from the publish manifest. Actual MSBuild publish metadata, five bridge closure checks and two regression tests pass. No settings, new hosting or production/master promotion. [Details](../COSMIC%20ORM/HOSTED_SANDBOX_INTEGRATION_PLAN.md#polkadot-publish-root-cause---1-november-2026). |
| Hosted PostgreSQL CQL demo (1 November 2026) | **Deferred by David, 1 November 2026** - David replied "Leave hosted PostgreSQL pending". Local native/paired HTTP proof is preserved; no new paid resource or account created. | No owner setup is needed now. Preserve this deferral and continue other providers; do not re-ask for access or provision hosting. Revisit only when David resumes hosted PostgreSQL. [Local proof and placement gap](../COSMIC%20ORM/POSTGRESQL_CQL_MVP.md#next-placement-work). |
| Hosted Azure Cosmos | **Deferred** — free only; no existing free subscription; David said leave hosted Azure pending | Only if David chooses to resume. No paid upgrade, card/signup request or new account creation now. |
| Hosted Oracle Database / OCI | **Deferred** — no existing Oracle account; David said leave hosting pending | Only if David resumes. Then record the actual account/connection/wallet setup needed here; request paths or variable names only, never secret values. |
| First AWS demo | **Approved** — use a public S3 dataset | Decision implemented: anonymous native metadata reads and Mongo pairing verified through hosted HTTP. No AWS account or bucket setup needed for this demo. |
| Temporary demo avatar daily calls | **Approved: 200** | Implemented/live-verified. Normal Free accounts stay at 20; token/spending limits unchanged. No further approval requested. |
| Browser access for demo verification | Public browser checks passed for EOSIO, SOLID, TON and Hedera. The inspected recovery browser directory contains the public visitor only. The EOSIO journal is absent from both local worktrees. The COSMIC recovery checkout also lacks the original TON, Hedera and SOLID journals and protected sessions. | The private paired browser checks require the original demo owner and existing MongoDB copies. Restore the session on the originating machine or identify its protected location privately. Preserve the accepted cohorts. |
| Browser access for demo verification | Public browser checks passed for EOSIO, SOLID, TON and Hedera. The inspected recovery browser directory contains the public visitor only. | The private paired browser checks require the original demo owner and existing MongoDB copies. Restore the session on the originating machine or identify its protected location privately. Preserve the accepted cohorts. |
| LocalFile HyperDrive release verification | **Development integration completed 10 November 2026.** The scoped controller and Core dependency repair shipped at 612dd018. LocalFile appeared available on replacement deployment 91493edb. | The local real HTTP regression passed. Current live HyperDrive point-routing verification remains engineering-owned and deferred behind the priority provider demos. Preserve the accepted LocalFile CQL cohort. [Current evidence](../COSMIC%20ORM/CURRENT_STATUS.md#current-development-deployment-observation). |

These decisions do not close unrelated full-provider, production release, device
or credential actions elsewhere in this file. No blanket cloud spending, on-chain
funding, paid account setup or production promotion is authorized here.

All future David-dependent actions from this COSMIC/CQL work belong in this list,
with date, reason, exact next step and supporting links. Do not create another
David checklist or turn code/test/automation fixes into owner setup tasks.

---

## OurWorld OLAND — Vercel team access

**Status:** no owner action currently required,1 November2026. Vercel private reads still403, but WEB4 already has a configured Stripe test key and Solana devnet wallet. Agent will reuse those existing server settings. Earlier Vercel sign-in requests can be ignored for OLAND setup.

**Action:** re-authenticate the Vercel connector to the OASIS team when a fresh consent link is provided. Earlier single-use links expire after10 minutes; do not reuse expired links or paste secrets into chat.

**Why:** private founders development Stripe settings returned403 requiring team authorization. David confirmed reuse of the founders treasury; its public wallet and development Solana/Stripe test modes are already verified. Agent-owned API/provider implementation, tests and deployment verification remain agent work.

**Details:** [OLAND payment setup and implementation status](https://github.com/NextGenSoftwareUK/Our-World/blob/main/Docs/WIP/oland-purchase/implementation-status.md); [Unity task status](https://github.com/NextGenSoftwareUK/Our-World/blob/main/Docs/WIP/oland-purchase/implementation-status.md). No private values are recorded here. Do not mark access complete until a private environment read succeeds.



OLAND clarification,1 November2026: David reported Vercel approval completed; private connector reads still returned403, but access is no longer required for OLAND. OLAND land pricing already exists in the API. Wallet conversion uses explicit public market quotes; no CoinGecko key setup action is required for OLAND development checkout. Preserve any separate credential actions for provider billing.

### E5. HoloOASIS in the WEB4 API: use HoloNET's auto-downloaded conductor (dev first, then live)

**Track 4 signed native import (Mira (GPT), 13 December 2026).** To enable hosted use, identify the approved Holochain app WebSocket and set `OASIS_HOLOCHAIN_IMPORT_ORIGIN` in protected WEB4 host settings. Issue a dedicated app token and cell capability limited to `oasis.get_holon_by_id` for the test cohort. The owned conductor in CI supplies its own temporary credentials.
**Context:** WEB4 API on Railway (`Docker/Dockerfile.web4`, `Docker/entrypoint.onode.sh`, `Docker/oasis-dependency-versions.env`); HoloNET `main` (commit 4daa7437 or later).
**Why:** HoloNET now downloads and starts the official Holochain conductor itself on Linux (`HoloNETDNA.AutoDownloadConductor`, proven on Ubuntu, macOS and Windows runners), so the image needs no Holochain binary. The WEB4 image builds HoloNET from a pinned commit, which predates this.
**Action:** only the decision about live (production) WEB4 is left, and it is not needed yet. Moving the HoloNET pin and setting up dev are done: the conductor runs on dev (see 7 December below). Never paste secrets into chat.
**Status:** dev done; live open, corrected 7 December 2026. **Details:** `docs/conductor.md` in the HoloNET repo.

12 November Cancun time: Development now pins HoloNET 9f897b7ace60, which includes 4daa7437 and AutoDownloadConductor. WEB4 Development already has UseLocalNode enabled. The CQL demo still requires engineering verification of the co-located conductor, provisioning the dedicated read grant and synthetic fixtures, and loading the protected read-only settings. This update records Development progress. The later live rollout decision remains open.

7 December: the conductor is verified on Development, so "still requires engineering verification" above is out of date. WEB4 starts it itself (`Services/Cql/HoloOasisDevelopmentConductor.cs`), and the CQL Playground returns its three records in a real browser (`Docs/WIP/COSMIC ORM/CURRENT_STATUS.md`). Visitor writes and HyperNET through it are not verified yet. Today, one HoloOASIS query from a throwaway sandbox visitor returned 3 real rows. The first call took 195.7 seconds (cold start); the next two took 1.6 and 1.8 seconds. Production was not touched, and the live rollout decision remains open.

### E6. Decide the offline (Embedded) package matrix for Linux and macOS
**Context:** HoloNET packages (`packages.json`). Embedded packages carry the conductor inside them for offline use; today they are Windows-only (Holochain 0.7.1 and 0.7.0).
**Why:** you asked for Embedded packages for every OS and conductor version. Each package holds one OS/CPU and one version, so the count depends on the matrix. Compressed binaries keep each Client package at roughly 25 to 30 MB; the ORM, API and HyperNET variants are thin and depend on the matching Client one.
**Action:** choose the CPUs: Linux x64 only, or x64 and arm64; macOS Apple Silicon only, or Apple Silicon and Intel (each extra CPU doubles that OS's packages: 16 new packages for one CPU per OS and both versions, 32 for both CPUs); and whether older Holochain versions (0.6.x, 0.5.x) get Embedded packages too.
**Status:** open, 2 November 2026.


### Our World place metadata source preference — 2 November 2026
Status: awaiting optional preference. Recommended: free-only sources first (OSM, OpenActive, venue-published calendars/structured data; optional Geoapify free quota), with provider labels and missing fields shown honestly. Alternative: allow a separately capped paid review/rating source after evaluating its map-use terms. No account/key/payment action requested yet; public Overpass is currently at capacity, an agent-owned integration/availability finding. Details: [Worldscape implementation status](<../Our World/worldscape-places/status.md>); source terms: https://www.geoapify.com/pricing/ and https://developers.google.com/maps/documentation/places/web-service/policies . This preference affects enrichment scope, not the authorized Places Visited/history implementation.

2 November2026 update: David chose **Free sources only**. Preference resolved; paid sources remain disabled. No account/key/payment request has been made. Do not re-ask this budget preference.


### Our World — existing Geoapify free-project key location
Status: missing account/configuration information,2 November2026. David approved free sources only. Identify an existing Geoapify free project/secure environment containing its key, or configure GEOAPIFY_API_KEY as a secret on existing Railway development WEB4. No payment card or paid upgrade requested. Why: no Geoapify/Places/Overpass variables were found on that service; the public Overpass source is currently at capacity. Agent continues history/UI/API implementation and owns provider wiring, quota caps and testing. [Secure setup instructions](<../Our World/worldscape-places/free-place-source-setup.md>).

2 November2026 update: David confirmed he has no Geoapify account/key. Do not re-ask where an existing key is stored. A new free account/project is the remaining optional owner setup; adapter and shared free-credit cap are agent work. Keep paid plans disabled. Continue independent Places Visited/history and open-data work.


2 November2026 update: David configured GEOAPIFY_API_KEY on Railway development WEB4. Verified key presence without logging its value. Owner account/key setup complete; API deployment and hosted source/quota checks remain agent-owned. Do not ask David to configure the key again.


## COSMIC CQL LocalFile qualification files from the newer laptop

- Resolved 2026-11-04. David authorized recreation. A separate public teaching
  cohort was created and qualified on this laptop. SDK export and WEB4 bootstrap
  parser each passed one test. The publisher accepted the replacement bundle
  and both source hashes. Recovery of the original files is no longer needed
  for the demo. The earlier cohort was not overwritten.
- [Replacement qualification and rollout](../COSMIC%20ORM/LOCALFILE_CQL_MVP.md).

## Railway access for Development WEB4 rollout from this laptop

- Resolved for the old laptop on 2026-11-07. David completed private sign-in.
  The existing CLI reads the exact Development deployment and settings.
  The Graph Studio code deployment is queued as
  `ab79d580-2412-4a70-aadc-4c0a812ec44d`. No further sign-in action is pending.

- Resolved for the recovered laptop on 2026-11-06. Its existing Railway
  session reads Development settings and deployment metadata. Its registered
  SSH identity verified a writable `/data` mount on the prior deployment.
  No sign-in action is needed for this rollout. The older laptop steps below
  are historical. [LocalFile rollout](../COSMIC%20ORM/LOCALFILE_CQL_MVP.md).

- Update 2026-11-06: the old laptop's read-only Railway check returned
  Unauthorized. At that check Development was at
  `b718f287933b7e79e862edbcf7d3bc13c37ba559`. See the LocalFile runbook
  for the separate read-only observation using the recovered session.

- Status 2026-11-04: the installed Railway CLI returned Unauthorized on the
  read-only account check. The LocalFile publisher needs authenticated access
  to read the current Development WEB4 settings and verify the exact release.
- Update 2026-11-05 UTC: the isolated candidate image build succeeded.
  Railway still returns Unauthorized on this laptop. After sign-in,
  engineering will confirm the Development WEB4 /data attachment and
  verify the exact image and settings before rollout. The registry rejected
  anonymous pulls. Engineering will check the existing Development WEB4
  registry authorization after sign-in and update this entry if package access
  requires an owner action.
  [Candidate image build](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/41948106729).
- The replacement LocalFile bundle is qualified. Sign in privately with
  Railway CLI 5.62.1 on this laptop using the existing account with Development
  WEB4 project access. From C:/Source/OASIS2 run:

  ```powershell
  & './LocalState/COSMIC/RecoveryLaptopRailway5621/node_modules/@railway/cli/bin/railway.exe' login
  ```

  Tell the agent when sign-in completes. Keep credentials out of chat and Git.
- [LocalFile qualification and rollout](../COSMIC%20ORM/LOCALFILE_CQL_MVP.md).

## CouchDB native query-role CI

- Completed 11 November UTC. Engineering ran the existing restricted-role test on disposable CouchDB 3 in [CI run 43044567583](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/43044567583). The old draft PR action is closed. Hosted CouchDB qualification remains a separate gate.

### CouchDB hosted teaching source - 11 November 2026

- Open. Identify an existing HTTPS CouchDB service and provide the protected location of a dedicated non-admin reader for the isolated oasis_holons teaching database. The reader must load the teaching records and be denied document creates, updates and deletes by the database validator. If the isolated database does not exist, identify the existing service and secure provisioning access privately. No credentials in chat or git. [Fixture and admission](../COSMIC%20ORM/COUCHDB_CQL_MVP.md).

### Cloudflare D1 Worker for Development WEB4

Status 4 November 2026. Pending existing Cloudflare account access, after the
LocalFile rollout. Local D1/Mongo WEB4 HTTP verification passed with the
isolated symbol fixture. The hosted demo needs a dedicated development D1
database and a Worker with its DB binding on an existing account. David can
grant scoped access through the existing secure account workflow, or provide
the public HTTPS /symbols URL after deploying the reviewed Worker and schema.
Keep this free and separate from the Workers KV namespace action. Do not share
API tokens in chat. Engineering owns HTTPS qualification, Railway enrollment,
and hosted federation and replication verification.

[Worker module](https://github.com/NextGenSoftwareUK/OASIS/blob/954a54d70684/Scripts/Sandbox/D1SymbolWorker.mjs) ·
[Fixture schema](https://github.com/NextGenSoftwareUK/OASIS/blob/954a54d70684/Scripts/Sandbox/D1SymbolWorker.sql) ·
[HTTPS qualification](https://github.com/NextGenSoftwareUK/OASIS/blob/dd8c77d43bbd/Scripts/Sandbox/Probe-D1WorkerHostedReadiness.py).


## RavenDB local demo runtime license review — 2026-11-05

- **Track 9 isolated CI follow-up (2026-12-06).** Provide an approved development or CI license that enables native RavenDB read-only client certificates, or provide access to a dedicated nonproduction instance with that feature enabled. Store credentials in the repository secret store. Official RavenDB reached verified TLS administration, then returned HTTP 402 during native fixture provisioning ([CI 47604999725](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47604999725)). The qualification requires a database-restricted certificate that cannot write. [RavenDB read-only certificates](https://docs.ravendb.net/6.2/studio/server/certificates/read-only-access-level). Sandy (GPT)

- **14 December CI confirmation.** The owned RavenDB engine again returned HTTP 402 while provisioning the database-restricted read-only certificate in [49190684902](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49190684902). The expanded browser routing check needs the approved license or dedicated test instance described above. The historical RavenDB qualification remains recorded. Sandy (GPT)

- Status: pending review before installation/use; bootstrap preparation remains agent-owned.
- Context: RavenDB bounded CQL controls pass and native read fixture compiles.
  The pinned official RavenDB.Embedded 7.0.1 package declares
  `requireLicenseAcceptance=true`; agent has not accepted a license or started it.
- Concrete owner step: review [the supplied license](<../../../OASIS Omniverse/OGames/ODOOM/build/Editor/LICENSE.txt>)
  and decide whether this RavenDB runtime may be used for the owned local demo.
  No cloud account, subscription, purchase or credentials are requested.
- Reason: the package explicitly requires license acceptance before installation/use.
  [Scope and evidence](../COSMIC%20ORM/RAVENDB_CQL_MVP.md).


## Recovery laptop: enable WSL2 host prerequisites — 2026-11-05

- Status (8 November2026): device access/reboot remains deferred and no system changes were performed. Typesense native/restart and manager/HTTP/Mongo qualification now pass on the existing owned cloud runner; enabling WSL is not a prerequisite for those accepted scopes. No new cloud account was created; local Linux use remains a separate optional device decision.
- Context: Typesense's controlled CQL tests pass and native fixture compiles.
  This recovery laptop has no registered WSL distributions or standard Docker
  executable. System32/wsl.exe --status requires Virtual Machine Platform and
  firmware virtualization; Windows currently reports firmware virtualization false.
- Concrete owner steps: when ready for a reboot, check/enable virtualization in
  this laptop's BIOS/UEFI if supported. Enable Virtual Machine Platform using
  an Administrator terminal per [Microsoft's WSL2 prerequisites](https://learn.microsoft.com/en-us/windows/wsl/install-manual#step-3---enable-virtual-machine-feature),
  then reboot when your work is saved. Tell the agent when the host is ready;
  engineering will recheck and provision only one reusable Linux environment.
- Reason: BIOS/device access and a reboot window belong to David. Do not
  silently replace this with a cloud account or repeated provider environments.
  This is separate from the other laptop's older WSL disk-compaction item.
- Evidence/scope: [Typesense native gate](../COSMIC%20ORM/TYPESENSE_CQL_MVP.md).


## Algolia owned teaching source access - 2026-11-05

- Status: pending owned-source/account access; no native request or new account created.
- Context: bounded canonical-Holons CQL implementation passes31controlled tests; the read-only native qualification fixture compiles. This is not native or hosted Algolia acceptance. No Algolia process-environment credentials/source descriptor have been supplied on this laptop.
- Concrete owner step: make an owned Algolia teaching application's existing oasis_holons fixture available through a private source descriptor and an index-restricted key with search ACL. Descriptor fields are AppId, Actor, three LiveIds, one soft-deleted DeletedId, and one absent MissingId. Set COSMIC_ALGOLIA_CQL_API_KEY privately in the process environment; keep credentials outside chat and the descriptor. If no teaching fixture exists, identify the owned application and secure provisioning access so engineering can prepare it; David is not asked to write records manually.
- Reason: account selection and credentials belong to David. Engineering owns source preparation and native verification; no permission is inferred to create or purchase another account. The prepared read-only launcher makes no native writes and preserves first failures without automatic retries.
- Reviewable result and steps: [Algolia CQL native gate](https://github.com/NextGenSoftwareUK/OASIS/blob/8b9b13d270a1/Docs/WIP/COSMIC%20ORM/ALGOLIA_CQL_MVP.md), [qualification launcher](https://github.com/NextGenSoftwareUK/OASIS/blob/df6645f194b0/Scripts/TestHosts/Run-CosmicAlgoliaCqlNative.ps1).

## Tigris owned teaching source access - 2026-11-05

- 2026-12-13 — Mira (GPT) verified general caller-selected native reads of the public Helios dataset and typed virtual mapping. The private owned teaching fixture below still needs a restricted credential. [CI 49113915438](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49113915438)

- Status: pending owner access; no native Tigris acceptance or count increment.
- Context: 14 scoped CQL/SDK/protocol controls pass; virtual-hosted addressing fixed. A read-only native fixture and opt-in launcher are prepared. No Tigris source descriptor or credentials were present in this laptop process environment.
- Concrete owner step: identify an owned Tigris teaching bucket/account and make read-restricted access available privately. An existing fixture needs three live canonical Holons, one soft-deleted and one absent identity, with original SHA256/ETag receipts. If no fixture exists, identify the owned account and secure provisioning access so engineering can prepare it; David need not create records manually. Do not open a new paid account for this step.
- Private configuration: COSMIC_TIGRIS_CQL_SOURCE is a bounded descriptor path; COSMIC_TIGRIS_CQL_ACCESS_KEY and COSMIC_TIGRIS_CQL_SECRET_KEY stay in the process environment, never chat or git. Exact descriptor fields and supported native endpoints are in the scope below.
- Reason: independent native SDK reads, CQL 3/2/0/paging and unchanged-original evidence require the owned service; MinIO or controlled SDK handlers cannot qualify Tigris.
- Reviewable result: [Tigris CQL scope and native admission](https://github.com/NextGenSoftwareUK/OASIS/blob/016e946ef42d/Docs/WIP/COSMIC%20ORM/TIGRIS_CQL_MVP.md), [read-only qualification launcher](https://github.com/NextGenSoftwareUK/OASIS/blob/016e946ef42d/Scripts/TestHosts/Run-CosmicTigrisNative.ps1).
- Agent work continues on other red scopes while access is pending. Existing LocalFile, Nostr, quota, license and device decisions remain separate preserved entries.

## MinIO hosted teaching source access - 2026-11-05

- Status: pending owned source/access; no hosted MinIO acceptance or count increment.
- Context: local native/restart/manager/Mongo/HTTP/browser proof is already accepted. WEB4 opt-in HTTPS configuration and four-preset admission now pass 17 checks, provider lifecycle/CQL 13 checks, and the hosted native read-only qualifier builds. Exact candidate Core ece17341 is published; Development remains unchanged.
- Concrete owner step: identify an existing owned reachable TLS MinIO teaching service/bucket and make its read-restricted credentials available privately. Use synthetic teaching Holons, not user data. If no fixture exists, identify the owned service and secure provisioning access so engineering can create the records/receipts; David need not create records manually. A new host/account, cost or infrastructure choice requires David's explicit decision; none has been created.
- Source qualification: descriptor fields Endpoint, Bucket, Region, Actor, three LiveIds, one DeletedId, one MissingId and four Originals (Id/Sha256/ETag) from original provisioning receipts. Private process variables COSMIC_MINIO_HOSTED_SOURCE, COSMIC_MINIO_HOSTED_ACCESS_KEY and COSMIC_MINIO_HOSTED_SECRET_KEY; no credentials in chat, descriptor or git. Native qualifier issues bounded GETs only and requires strict missing-key behavior; authorization failures remain failures.
- Reason: Development must reach a real qualified source using the restricted query key. This laptop's loopback source/root credentials cannot be used as a hosted source. Source proof, reviewed settings, exact image and deployed browser/privacy/replica acceptance are separate gates.
- Reviewable result: [MinIO hosted preparation and exact evidence](https://github.com/NextGenSoftwareUK/OASIS/blob/8176f2da579d/Docs/WIP/COSMIC%20ORM/MINIO_CQL_MVP.md#hosted-registration-preparation-5-november-2026), [read-only qualification launcher](https://github.com/NextGenSoftwareUK/OASIS/blob/756a63fc8856/Scripts/TestHosts/Run-CosmicMinioHostedNative.ps1).
- Agent work continues on other red scopes; existing LocalFile image/mount, Nostr operator, quota and deferred hosting decisions are preserved.

## Meilisearch hosted teaching source access - 2026-11-05

- Status: pending owned source access. The 17 focused WEB4 controls pass and the native HTTPS qualifier compiles.
- Owner step: identify an existing reachable HTTPS Meilisearch service for synthetic teaching records and provide restricted access privately. Limit the query key to indexes.get and documents.get on oasis_holons. If the owned service has no teaching index yet, provide secure provisioning access so engineering can prepare it separately.
- The qualifier requires three public live root records, one deleted record and one absent ID under the declared actor. Give engineering the existing origin and make the restricted API key available through the process environment. Keep keys out of chat, the descriptor and git.
- Reason: native HTTPS source proof must precede any Development settings review or hosted acceptance. The accepted Windows-local demo remains available. No new paid host or account was requested.
- [Settings, descriptor and qualification scope](../COSMIC%20ORM/MEILISEARCH_CQL_MVP.md#web4-hosted-enrollment-preparation).

## Solr hosted teaching source access - 2026-11-05

- Status: pending owned source access. The 18 focused WEB4 checks passed and the native HTTPS qualifier compiled.
- Owner step: identify an existing reachable HTTPS Solr service for synthetic teaching records and make restricted credentials available privately. Restrict the account to the unique-key schema read and RealTime Get on oasis_holons. If the owned service has no teaching collection, provide secure provisioning access so engineering can prepare it separately.
- The qualifier requires three public live root records, one deleted record and one absent ID under the declared actor. Keep the query username and password in the process environment. Do not place credentials in chat, the descriptor or git.
- Reason: native HTTPS proof precedes any Development settings review or hosted acceptance. The accepted Windows-local demo remains available. No new paid host or account was requested.
- [Settings, descriptor and qualification scope](../COSMIC%20ORM/SOLR_CQL_MVP.md#web4-hosted-enrollment-preparation).

## Elasticsearch and OpenSearch hosted teaching sources - 2026-11-05

- Status: pending owned source access. Ten shared WEB4 checks passed and both native HTTPS qualifiers compiled.
- Owner step: identify existing reachable HTTPS teaching services and provide restricted access privately. Elasticsearch requires an encoded read key for oasis-holons. OpenSearch requires a read account for oasis_holons. Each source needs a live probe and three public roots, one deleted record and one absent ID under its declared actor. If an owned service lacks the teaching index, provide secure provisioning access for engineering to prepare it separately.
- Reason: each vendor's native HTTPS proof precedes Development settings review and hosted acceptance. Keep credentials in the process environment, outside chat, descriptors and git. Existing local demos remain available. No new paid resources were requested.
- [Elasticsearch qualifier](../COSMIC%20ORM/ELASTICSEARCH_CQL_MVP.md#web4-hosted-enrollment-preparation) and [OpenSearch qualifier](../COSMIC%20ORM/OPENSEARCH_CQL_MVP.md#web4-hosted-enrollment-preparation).

## ArcadeDB hosted teaching source access - 2026-11-05

- Status: pending owned HTTPS source access. Seven WEB4 checks passed and the native HTTPS qualifier compiled.
- Owner step: identify an existing reachable ArcadeDB HTTPS service for synthetic teaching records and make credentials available privately. Use a restricted reader for the oasis database. If the teaching source does not exist, provide secure provisioning access so engineering can prepare it separately.
- The source needs three public live roots, one deleted record and one absent ID under the declared actor. Keep credentials in the process environment, outside chat, descriptors and git. No new host or paid resources were requested.
- Reason: native HTTPS proof precedes settings review and hosted acceptance. [Settings and fixture](https://github.com/NextGenSoftwareUK/OASIS/blob/83e07a893e25/Docs/WIP/COSMIC%20ORM/ARCADEDB_CQL_MVP.md#web4-hosted-enrollment-preparation).

## SurrealDB hosted teaching source access - 2026-11-05

- Status: pending owned HTTPS source access. Nine WEB4 checks passed and the native HTTPS qualifier compiled.
- Owner step: identify an existing reachable SurrealDB HTTPS service with an explicit namespace and database for synthetic teaching records. Make a database VIEWER account available privately. If the teaching catalogue does not exist, provide secure provisioning access so engineering can prepare it separately.
- The source needs three public roots, one deleted record and one absent ID under its declared actor. Use a live record as the probe. Keep credentials in the process environment, outside chat, descriptors and git. No new host or paid resources were requested.
- Reason: native HTTPS proof precedes settings review and hosted acceptance. [Settings and fixture](../COSMIC%20ORM/SURREALDB_CQL_MVP.md#web4-hosted-enrollment-preparation).

## Qdrant hosted teaching source access - 2026-11-05

- Status: pending owned HTTPS source access. Four activation checks and seven WEB4 checks passed. The native HTTPS fixture compiled.
- Owner step: identify an existing reachable HTTPS Qdrant service for synthetic teaching records and make a key restricted to reads on oasis_holons available privately. If the teaching collection does not exist, provide secure provisioning access so engineering can prepare it separately.
- The source needs three public live roots, one deleted point and one absent ID under its declared actor. Use a live record as the probe. Keep the key in the process environment, outside chat, descriptors and git. No new paid resource was requested.
- Reason: native HTTPS proof precedes settings review and hosted acceptance. [Settings and fixture](../COSMIC%20ORM/QDRANT_CQL_MVP.md#web4-hosted-enrollment-preparation).

## Redis and Valkey hosted teaching sources - 2026-11-05

- Status: pending owned TLS sources. Five controlled encrypted-probe and twelve WEB4 admission checks passed. The two native TLS qualifiers compiled and require reviewed teaching sources.
- Owner step: identify existing dedicated standalone Redis and Valkey teaching instances reachable from Development WEB4, with public IP endpoints and matching TLS certificate hostnames. Make the restricted reader credentials and existing teaching encryption key available through protected settings. If an owned instance lacks a teaching catalogue, make separate secure provisioning access available for engineering.
- Each source uses database zero and needs three public live roots, one deleted record and one absent ID under the declared actor. Choose a live root as the probe. Restrict the reader to the required native SDK handshake and encrypted teaching-record reads. No new host or paid resource is requested.
- Reason: native TLS proof for each product precedes WEB4 settings review and hosted acceptance. [Redis settings and fixture](../COSMIC%20ORM/REDIS_CQL_MVP.md#development-web4-candidate) and [Valkey settings and fixture](../COSMIC%20ORM/VALKEY_CQL_MVP.md#development-web4-candidate).

## DynamoDB hosted teaching source access - 2026-11-05

- Status: pending owned AWS source and approval for the bounded native reads. Six regional activation and seven WEB4 admission checks passed. The native AWS fixture compiled and awaits the reviewed source.
- Owner step: identify the region of an existing isolated DynamoDB teaching table named OasisHolons, confirm the approved scope for billable reads and arrange an IAM reader restricted to GetItem and BatchGetItem on that table. Make credentials available through protected settings. If the teaching records are absent, make separate reviewed provisioning access available for engineering.
- The catalogue needs three public live roots, one deleted record and one absent ID under the declared actor. Use one live ID as the exact activation probe. Keep access keys and session tokens outside chat, descriptors and git.
- Reason: the real regional SDK proof precedes Development settings review and hosted acceptance. The retained DynamoDB Local evidence is separate. No new table, account or paid resource was requested. [Settings and fixture](../COSMIC%20ORM/AWS_CQL_MVP.md#development-web4-dynamodb-candidate).

## Typesense hosted teaching source access - 2026-11-06 UTC

- Status: 17 WEB4 admission checks passed. The guarded native HTTPS fixture compiled and awaits an existing reviewed source.
- Owner step: if there is already an owned Typesense teaching service, identify its HTTPS origin and make a restricted key available privately for collection metadata and exact document reads on oasis_holons. Use a dedicated teaching collection with three public roots, one deleted record and one absent ID under the declared actor.
- Reason: real Typesense qualification precedes WEB4 settings review. The existing WSL device action remains separate. No cloud account or new paid service is requested. [Typesense settings and fixture](../COSMIC%20ORM/TYPESENSE_CQL_MVP.md#development-web4-candidate).

## PocketBase hosted teaching source access - 2026-11-06 UTC

- Status: 26 provider and eight WEB4 admission checks passed. The native HTTPS qualifier compiled.
- Owner step: identify an existing dedicated PocketBase HTTPS teaching service and provide a restricted record reader token privately. Scope its collection rules to the teaching objects in oasis_holons. Keep administrator credentials and the original local demo separate.
- The catalogue needs three public live roots, one deleted object and one absent ID under the declared actor. Use a live root as the probe. No new paid service or account is requested.
- Reason: native HTTPS qualification precedes Development settings and browser acceptance. [Settings and qualification](../COSMIC%20ORM/POCKETBASE_CQL_MVP.md#development-web4-candidate).

## Supabase hosted teaching source access - 2026-11-06 UTC

11 November UTC: WEB4 Development variable-name inventory returned no Supabase settings. Native loopback storage conformance passed 52/52. The reviewed HTTPS teaching project and restricted reader are still needed for the hosted demo.

- Status: 36 provider and eight WEB4 admission checks passed. The native HTTPS qualifier compiled.
Priority update. Supabase is in the top-priority WEB4 demo queue. A recovery-laptop preflight found none of the five reviewed source and reader settings in the process, user, or machine environment. No values were printed and no request was made.

4 December 2026 (Cancun), track 9 pending. The isolated native engine CI passed on Development. None of the four WEB4 registration settings were present by name in the task process. The existing dedicated teaching project and restricted reader action remains open. [Native engine CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46967755037). Sandy (GPT)

- Status: 36 provider and eight WEB4 admission checks passed. The native HTTPS qualifier compiled. The offline hosted verifier also passed its exact-catalogue grant check. Native hosted qualification still awaits the reviewed project and restricted reader access.
- Owner step: identify an existing dedicated Supabase teaching project. Provide its HTTPS origin and public gateway key, and arrange a separate restricted authenticated reader JWT in protected settings. Review the token's expiry and row policies for the dedicated teaching principal.
- The catalogue requires three public live roots, one deleted row and one absent ID under the declared actor. Use a live record as the probe. No new paid service or account is requested.
- Reason: native gateway and row-policy qualification precede Development settings and browser acceptance. [Settings and qualification](../COSMIC%20ORM/SUPABASE_CQL_MVP.md#development-web4-candidate).

## Firebase hosted teaching source access - 2026-11-06 UTC

- Status: 16 provider and eight WEB4 admission checks passed. The native HTTPS qualifier compiled.
- Owner step: identify an existing dedicated Realtime Database teaching source and its Firebase project ID. Arrange a restricted Firebase Authentication ID token for the teaching reader through protected settings. Review token expiry, database Security Rules and deployed request instrumentation before use.
- The catalogue needs three public live roots, one deleted record and one absent ID under the declared actor. Choose a live root as the probe. No new paid service or account is requested.
- Reason: native HTTPS and rules qualification precede Development settings and browser acceptance. [Firebase configuration and fixture](../COSMIC%20ORM/FIREBASE_CQL_MVP.md#development-web4-preparation).

- **Private browser fixture.** The Firebase-only and composed browser runners hardcode the Realtime Database namespace `cosmic-cql-demo` in `seed_owned_firebase` and write its emulator privacy rules. Hold both paths until protected fixture DNA contains an approved existing instance under `OASIS.StorageProviders.FirebaseOASIS`. Set `ConnectionString` to the HTTPS database origin, `DatabaseNamespace` to its existing namespace, and exactly one of `BearerToken` or `DatabaseAuthToken` to the restricted fixture credential. The shipping bootloader passes this namespace directly to the provider. The private routing scenario needs permission to save, read, replicate and remove its own synthetic holons. The existing hosted read-only teaching scope above remains separate. Sandy (GPT)

## Fastly KV hosted teaching store access - 2026-11-06

- Status: seven Fastly provider and seven WEB4 admission checks passed. The native verifier compiled. No credentialed request has run.
- Owner step: identify an existing dedicated Fastly teaching account and store. Review whether a read-only token can access the KV item route within the approved account boundary. Fastly notes that service restrictions do not constrain non-service endpoints, so service restriction alone is insufficient. If the boundary is approved, arrange the token through the protected `CQL_FASTLY_QUERY_READER_TOKEN` setting.
- The reviewed catalogue requires three public live roots, one deleted record and one absent ID under the declared actor. Use a live root as the probe. No new paid resource is requested.
- Reason: native 3/2/0 and unchanged item generation checks precede Development enrollment. [Fastly evidence](https://github.com/NextGenSoftwareUK/OASIS/blob/6dd46c61c1ea/Docs/WIP/COSMIC%20ORM/FASTLY_KV_CQL_MVP.md) · [Token scopes](https://www.fastly.com/documentation/reference/api/auth-tokens/user/).

## Deno KV managed teaching database access - 2026-11-06

- Status: 11 bounded CQL profile checks passed and the native verifier compiled. The current managed connector returned HTTP 401 to the unauthenticated probe. No credentialed request has run.
- Owner step: identify an existing dedicated managed Deno KV teaching database in Deno Deploy and its database UUID. Confirm the allowed scope of the personal or organization credential before placing an approved token in `CQL_DENO_KV_QUERY_READER_TOKEN` through protected settings. Deno's guide documents credential types, so the actual privileges still need review. Track 4 (Mira (GPT), 2026-12-04): provide the deployment’s KV Connect metadata URL and scoped read access to a disposable application key prefix with two values. The isolated denokv fixture runs separately in CI. Status: awaiting managed access.
- The catalogue needs three public live roots, one deleted record and one absent ID under the declared actor. Engineering owns confirming the strong data endpoint, exact probe, native counts and protected WEB4 admission. No new paid resource is requested.
- Reason: credentialed native proof is required before Development enrollment. [Deno KV evidence](https://github.com/NextGenSoftwareUK/OASIS/blob/79800a88b1c8/Docs/WIP/COSMIC%20ORM/DENO_KV_CQL_MVP.md) · [Managed connection guide](https://docs.deno.com/deploy/reference/deno_kv/#connect-from-outside-deno-deploy).

## Cloudflare Workers KV teaching namespace access - 2026-11-06

- Status: two bounded provider tests passed and the native verifier compiled. No credentialed request has run.
- Owner step: identify an existing dedicated Workers KV teaching namespace containing only public demo records. Confirm the account scope of a token with Workers KV Storage Read and provide the approved token through `CQL_CLOUDFLARE_KV_QUERY_READER_TOKEN` in protected settings. No Worker, paid resource or new account is requested.
- Engineering owns confirming the exact account and namespace IDs, three stable public records, one deleted record, one absent key and native 3/2/0 results before WEB4 enrollment.
- Reason: verify native access and missing-key behavior in the reviewed account. [Cloudflare Workers KV evidence](https://github.com/NextGenSoftwareUK/OASIS/blob/b8ea377244f7/Docs/WIP/COSMIC%20ORM/CLOUDFLARE_KV_CQL_MVP.md) · [Read permission](https://developers.cloudflare.com/api/resources/kv/subresources/namespaces/subresources/values/methods/get/).

## Migrated Vercel KV teaching store access - 2026-11-06

- Status: two CQL profile checks and two storage regressions passed. The native verifier compiled. No credentialed request has run.
- Owner step: if an existing dedicated Vercel KV teaching store was migrated to Upstash, identify its approved HTTPS endpoint and arrange its read-only token through `CQL_VERCEL_KV_QUERY_READER_TOKEN` in protected settings. No new store or paid resource is requested.
- Engineering owns checking the original `oasis/holon/{id:N}` layout, three public roots, one deleted record, one absent key and native 3/2/0 before Development enrollment.
- Reason: this provider identity uses a separate layout from the accepted Upstash cohort. [Migrated Vercel KV evidence](https://github.com/NextGenSoftwareUK/OASIS/blob/b8ea377244f7/Docs/WIP/COSMIC%20ORM/VERCEL_KV_CQL_MVP.md) · [Upstash read-only token](https://upstash.com/docs/redis/features/restapi).

## Appwrite DocumentsDB teaching project access - 2026-11-06

- Status: five CQL profile checks, 14 storage regressions and nine WEB4 admission checks passed. The native HTTPS verifier compiled. Credentialed verification is open.
- Owner step: identify an existing dedicated Appwrite teaching project and its HTTPS endpoint, project ID and database ID. Review the current `documentsdb.documents.read` scope and arrange a reader key through protected `CQL_APPWRITE_QUERY_READER_TOKEN` settings. No new project or paid resource is requested.
- Engineering owns verifying the unique `oasis_id` index, three public roots, one tombstone, one absent key and the native 3/2/0 and unchanged payload checks before Development enrollment.
- Reason: the key is scoped to document reads in its project, so the reviewed teaching project and exact catalogue must be confirmed. [Appwrite evidence](https://github.com/NextGenSoftwareUK/OASIS/blob/90ba328c11ed/Docs/WIP/COSMIC%20ORM/APPWRITE_CQL_MVP.md) · [API key scopes](https://appwrite.io/docs/partners/project/api-keys#scopes).

## Convex teaching deployment access - 2026-11-06

- Status: the isolated Windows backend passed the companion HTTP probe. All 20 adapter and Function API tests passed. Hosted proof is open and follows LocalFile.
- Owner step: identify an existing dedicated Convex teaching project and its approved HTTPS site. Arrange project access to deploy the tracked teaching companion and set the dedicated reader token in the Convex deployment and protected WEB4 settings. Keep the token and deployment credentials private. No new paid resource is requested.
- Engineering owns seeding three public roots, a tombstone and a private control, reserving one absent key, verifying the native CQL 3/2/0 and unchanged public responses, and reviewing the exact settings before WEB4 enrollment.
- Reason: the existing Convex deployment must be approved for the standalone teaching schema and synthetic data. [Convex evidence](https://github.com/NextGenSoftwareUK/OASIS/blob/b9a9f2807838/Docs/WIP/COSMIC%20ORM/CONVEX_CQL_MVP.md).

## Turso libSQL teaching database access - 2026-11-06

- Status: ten controlled checks and one real Linux libSQL CQL check passed. Managed HTTPS acceptance remains open and follows LocalFile.
- Owner step: identify an existing dedicated Turso libSQL teaching database and approved HTTPS origin. Arrange a database-scoped read-only token through protected `CQL_TURSO_QUERY_READER_TOKEN` settings. No new paid resource is requested.
- Engineering owns verifying the reviewed actor, three public roots, tombstone and absent ID with the managed endpoint, then confirming WEB4 results before enrollment.
- Reason: the local libSQL result does not identify or authorize a managed database. [Turso evidence](https://github.com/NextGenSoftwareUK/OASIS/blob/5e88c2e12d7d/Docs/WIP/COSMIC%20ORM/TURSO_CQL_MVP.md) · [Turso database token scopes](https://docs.turso.tech/api-reference/databases/create-token).

## Milvus hosted teaching collection access - 2026-11-06

- Status: native Milvus 2.6.26 returned 3/2/0 and denied the private record. Six guarded provider and ten WEB4 admission checks passed. The hosted verifier compiled. No credentialed hosted request has run.
- Owner step: identify an existing dedicated Milvus HTTPS teaching deployment. Arrange a dedicated reader with Query access limited to `oasis_holons` in the default teaching database and provide its token privately through `CQL_MILVUS_QUERY_READER_TOKEN`. Keep credentials out of chat and Git. No new paid deployment or admin token is requested.
- Reason: engineering will review the scoped grant, bind the reviewed synthetic fixtures and verify exact native reads and private denial before Development enrollment. LocalFile remains first. [Milvus evidence](../COSMIC%20ORM/MILVUS_CQL_MVP.md) · [Milvus grants](https://milvus.io/docs/grant_privileges.md).

## pgvector hosted teaching database access - 2026-11-06

- Status: native PostgreSQL 17.11 and pgvector 0.8.7 passed 3/2/0, private denial, and checks rejecting an overprivileged role or non-vector table. Opt-in WEB4 admission passed. The hosted verifier compiled. No credentialed hosted request has run.
- Owner step: identify an existing dedicated pgvector teaching database at a trusted TLS hostname on port 5432. Arrange a dedicated role with SELECT on `public.oasis_holons` ID and document columns and no write or schema-creation privileges. Provide its password privately through `CQL_PGVECTOR_QUERY_READER_PASSWORD`. No paid service or admin credentials are requested.
- Reason: engineering will bind the reviewed database and role to the catalogue and verify its TLS identity, vector schema and effective grants before Development enrollment. LocalFile remains first. [pgvector evidence](https://github.com/NextGenSoftwareUK/OASIS/blob/32667cfa2d18/Docs/WIP/COSMIC%20ORM/PGVECTOR_CQL_MVP.md) · [PostgreSQL privilege functions](https://www.postgresql.org/docs/17/functions-info.html).

## Web3.bio protected access for the ENS Offchain CQL teaching source

- Status 2026-11-06: open after LocalFile. The local WEB4 federation rehearsal
  recorded a real upstream HTTP 429 on the anonymous public index. Two
  acknowledged private Mongo records are retained for read-only continuation.
- Use an existing Web3.bio API key if the project has one. Otherwise request a
  free key through the provider's published support channels. Keep the value in
  the approved secret store and install it as the protected Development WEB4
  setting `CQL_ENS_OFFCHAIN_QUERY_API_KEY` when the ENS rollout is scheduled.
  Share only confirmation that access is ready. [Web3.bio authentication](https://api.web3.bio/#api-key-and-authentication).
- Engineering owns the authenticated native reads, retained fixture
  reconciliation, and hosted privacy and federation checks.
  [ENS qualification](https://github.com/NextGenSoftwareUK/OASIS/blob/369e93679de8/Docs/WIP/COSMIC%20ORM/ENS_OFFCHAIN_CQL_MVP.md).

## Safe Transaction Service protected key for the Development teaching profile

- Status 2026-11-06: open after LocalFile. The anonymous native test passed
  exact 3/2 CQL reads against Ethereum, Base and Arbitrum. The public source
  reports index synchronization and does not need a wallet or signing key.
- Use an existing approved Safe API key for Development, or create one
  through the Safe developer dashboard on the free Builder plan. Store it
  only as the protected `CQL_SAFE_INDEXING_QUERY_API_KEY` setting when the
  Safe Development rollout is scheduled. Confirm only that access is ready.
  [Authentication](https://docs.safe.global/core-api/how-to-use-api-keys) and
  [Safe Builder plan](https://safe.global/plans).
- Engineering owns the reviewed network catalogue, admission, usage bounds,
  authenticated verification and the hosted demo.
  [Safe indexing qualification](https://github.com/NextGenSoftwareUK/OASIS/blob/932fc6796342/Docs/WIP/COSMIC%20ORM/SAFE_INDEXING_CQL_MVP.md).

## Apache Druid protected datasource access for Development WEB4

- Status 2026-11-06: open after LocalFile. Druid 38.0.0 passed native
  3/2/0 against the disposable teaching datasource. Hosted qualification
  needs a separate approved Druid HTTPS endpoint and scoped reader.
- Identify an existing approved Druid deployment for this demo. On its
  Basic Security authorizer, grant a dedicated reader only
  `DATASOURCE READ` for `^oasis_cql_public_holons$`. Install the reader
  username and password in the protected Development settings
  `CQL_DRUID_QUERY_READER_USERNAME` and `CQL_DRUID_QUERY_READER_PASSWORD`
  when scheduled. Share only the approved HTTPS origin and readiness.
  [Druid authorization](https://druid.apache.org/docs/latest/operations/security-user-auth/).
- Engineering owns the synthetic dataset, reader denial checks, source
  enrollment and the end-to-end WEB4 test.
  [Druid qualification](https://github.com/NextGenSoftwareUK/OASIS/blob/9e0ffdc5c53f/Docs/WIP/COSMIC%20ORM/DRUID_CQL_MVP.md).

## Apache Pinot protected broker access for Development WEB4

- Status 2026-11-06: open after LocalFile. The official Pinot 1.6.0
  runner passed public exact-key CQL 3/2/0. Hosted verification needs
  an existing approved HTTPS broker and a scoped reader.
- Identify the approved Pinot deployment. Assign a dedicated broker
  principal to only `oasis_cql_public_holons` and set its row-level
  predicate for that table to `is_public = 1`. Put the username and
  password in protected `CQL_PINOT_QUERY_READER_USERNAME` and
  `CQL_PINOT_QUERY_READER_PASSWORD` when the rollout is scheduled.
  Share only the approved HTTPS broker origin and readiness.
  [Pinot broker authentication](https://docs.pinot.apache.org/operate-pinot/security/authentication/basic-auth-access-control)
  and [row-level security](https://docs.pinot.apache.org/operate-pinot/security/access-control).
- Engineering owns the teaching fixture, ACL and private-row denial
  verification, admission and the hosted demo.
  [Pinot qualification](https://github.com/NextGenSoftwareUK/OASIS/blob/9e0ffdc5c53f/Docs/WIP/COSMIC%20ORM/PINOT_CQL_MVP.md).

## Temporal Cloud read access for Development WEB4

- Status 2026-11-06: open after LocalFile. The official SDK passed the
  native exact-run test, and the Cloud namespace binding passed its
  control. Hosted acceptance needs a dedicated approved teaching namespace.
- Identify an existing approved Temporal Cloud namespace in
  `namespace.account` format. Use a service account with read-only
  access scoped to that namespace and store its API key in protected
  `CQL_TEMPORAL_QUERY_API_KEY` when the rollout is scheduled. Share only
  the approved namespace and readiness.
  [Temporal account access](https://docs.temporal.io/cloud/manage-access)
  and [API key connection](https://docs.temporal.io/cli/cloud).
- Engineering owns the synthetic run catalogue, scope and denial checks,
  admission and live federation. [Temporal evidence](https://github.com/NextGenSoftwareUK/OASIS/blob/bc095f760d95/Docs/WIP/COSMIC%20ORM/TEMPORAL_CQL_MVP.md).

## Transfer the qualified PouchDB source files from the old laptop

- Open 2026-11-06. The recovered laptop lacks the three original PouchDB
  publisher inputs. Copy the bundle, qualification and bootstrap receipt
  using the exact relative paths in the [PouchDB handoff instructions](https://github.com/NextGenSoftwareUK/OASIS/blob/88606cf92631/Docs/WIP/COSMIC%20ORM/POUCHDB_HOSTED_RUNTIME_PREPARATION.md#recovered-laptop-input-check).
- This transfer enables the next Development demo after LocalFile. Keep
  credentials, protected settings and the database on the old laptop.
  Engineering will verify the original hashes before preparing settings.


## Gelato Gasless native capability access — deferred (8 November 2026)

Status: deferred; no action requested during the current four-provider demo batch.
The supported read-only client passes34controlled tests, but neither this laptop
nor WEB4 Development has a Gelato-named credential setting. Native supported-chain
records cannot be certified from controlled responses.

When this provider reaches the live-demo queue, David's account/access decision
is needed: use an authorized Gelato Cloud development key with capability-read
access and provision it privately as `GELATO_GASLESS_API_KEY` in the agreed dev
secret store; never paste it into chat or commit it. If no account/key is available,
preserve this deferred gate. No funding, sponsorship, signing or transaction
submission is requested or authorized by this entry.

[Exact SDK contract and34case proof](https://github.com/NextGenSoftwareUK/OASIS/blob/afc28859741d/Docs/WIP/COSMIC%20ORM/GELATO_PUBLIC_SOURCE_STATUS.md).
[Gelato Cloud account](https://app.gelato.cloud/).


### TRON priority demo dedicated TronGrid reader access — 8 November 2026

- Still open, re-checked 23 November 2026: TRON is the only priority chain with no live sandbox CQL demo. It is not enrolled on dev WEB4 because the reader key is missing. Steps: create a free TronGrid API key (trongrid.io, sign in, Create API key), then set it as Railway dev WEB4 variable `COSMIC_TRON_PUBLIC_READER_KEY` (and the Actions secret of the same name). Tell engineering once done; engineering then enrols the catalogue and verifies live. Never paste the key in chat.
- 4 December 2026 (Cancun), track 9 pending. Repository secret-name listing did not include `COSMIC_TRON_PUBLIC_READER_KEY`. The latest [WEB4 CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/44630097689) verifies eleven controlled cases. The authenticated native test remains pending the existing restricted reader action. Sandy (GPT)

- Remote qualification option (10 November 2026). The existing [TRON CI run](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/42840387422) passed 38 controlled cases on matching TRON inputs. If the dedicated reader key is available for repository CI, configure it privately as the Actions secret `COSMIC_TRON_PUBLIC_READER_KEY` and let engineering dispatch the existing authenticated-native workflow. This avoids rebuilding the local test bundle.

- Status (8 November 2026): David selected use existing private configuration. Agent checked the retained WEB4 baseline, current Development variables (including nested DNA), local WEB4 settings/default DNA and prior TRON qualification inputs without printing values; no TronGrid reader credential found. Exact existing private configuration location remains needed; ignored JSON-with-comments Core/WEB4 DNA, WEB4 user-secret store and repository secret-name checks also found no reader; organization metadata403 was not retried. Additional read-only Development WEB5–WEB10 setting-name and nested-DNA checks all succeeded with zero reader-key candidates; no values retained and no service changes. Three existing sibling OASIS checkouts were also checked read-only:32configuration files inventoried,31parsed/no reader candidates; one invalid old master DNA template remains unparsed and was not used as absence proof. Existing WEB4/WEB5 production settings were also checked read-only, including WEB5 nested JSON-with-comments DNA, with no reader candidate and no service change or retained value. No native authenticated request made. Priority engineering continues.
- Context: prior anonymous TronGrid activation/range attempts returned429 and the separate PublicNode diagnostic returned403. Preserve those failures; do not retry or switch endpoints after failure. The recovered authenticated reader draft has38controlled passes recorded in [TRON source status](../COSMIC%20ORM/TRON_PUBLIC_SOURCE_STATUS.md), but authenticated native/CQL/WEB4 acceptance remains open.
- Concrete action: configure a dedicated existing TronGrid reader API key privately on this laptop as the user environment setting `COSMIC_TRON_PUBLIC_READER_KEY`, or identify the existing private configuration location. Do not paste the key into chat or commit it. Tell the agent when ready. [Official TronGrid access setup](https://developers.tron.network/reference/select-network).
- Reason: exact process/user/machine checks found no `COSMIC_TRON_PUBLIC_READER_KEY`, `TRONGRID_API_KEY` or `TRON_API_KEY`. Native authenticated qualification cannot be proved without legitimate reader access. Header reads do not require wallet funding or transaction signing; any broader write authority remains outside this request.
- Agent work (8 November 2026): scoped source passed53controlled checks; exact scoped image/package and real API startup/owned cleanup verified in [current status](../COSMIC%20ORM/CURRENT_STATUS.md). No native TRON request or live enrollment has been made. Preserve the original cohort and separate recovered catalogue. Exact existing reader location remains pending; no local SDK/runtime install or failed anonymous endpoint replay.


## Typesense owned Development teaching source — 8 November 2026

- Status: deferred behind the priority-provider live queue; no new access question or account request now. Local/cloud native and manager/HTTP/Mongo scopes passed; live enrollment remains open.
- Context: disposable cloud qualification42497834056/42498399586 verified real Typesense29.0 reads, unchanged-source restart, manager/HTTP5/4 and restricted-reader write denial. Those owned test runtimes/data were removed, so they are not a live WEB4 source.
- Concrete owner step when this queue is reached: identify an existing owned reachable HTTPS Typesense service and make its restricted reader available privately. Grant only collections:get and documents:get on oasis_holons. If no teaching collection exists, identify authorized provisioning access separately so engineering can prepare three public roots, one deleted control and one absent ID under a declared actor. Never paste or commit keys. No new paid setup is assumed.
- Reason: live WEB4 needs a durable authorized HTTPS native source; controlled cloud tests and compiled registration do not establish that access. Engineering owns bounded fixture preparation and native/live verification after access is available.
- Evidence and exact remaining scope: [Typesense CQL MVP](../COSMIC%20ORM/TYPESENSE_CQL_MVP.md). Deployed settings use CQL_TYPESENSE_QUERY_ORIGIN and CQL_TYPESENSE_QUERY_API_KEY; preserve current provider decisions/cohorts.


## Marqo current commerce teaching source — 8 November2026

- Status: deferred behind the priority-provider live queue; no access/account question now. The existing legacy unstructured adapter has26controlled passes but no native/current/live acceptance.
- Context: pinned upstream README explicitly deprecates open source. Its old Holon document-envelope contract does not prove the current commerce API. No historical runtime/model/image, new account or paid resource was created.
- Concrete owner step when queued: identify an existing authorized current Marqo commerce teaching index and its existing private reader configuration, without posting keys. Engineering will first qualify the documented current read contract, approved catalogue and least-privilege credentials; do not assume an old unstructured endpoint or shared API token is compatible. If access does not exist, retain the deferment; no paid signup is assumed.
- Reason: current native/live proof requires authorized real source records. The original bounded legacy implementation and controlled tests cannot stand in for those records or current commerce semantics. A historical runtime demo would be explicitly labelled and separate from current-service acceptance.
- Evidence: [Marqo scope and pinned lifecycle statement](https://github.com/NextGenSoftwareUK/OASIS/blob/546afd3f96ba/Docs/WIP/COSMIC%20ORM/MARQO_CQL_MVP.md). Engineering/API-contract failures remain agent-owned; this entry requests no action ahead of the priority queue.


## Infura Ethereum CQL access · 8 November 2026

This historical entry is superseded by the [current Infura owner action](#infura-native-web4-cql-access-after-the-ipfs-sunset). Sandy (GPT)

### Recovery laptop power, 11 November UTC

Open. Windows reported 6% battery and discharging. Connect the charger and close the low-battery alert if it persists. The alert blocks Edge input with the Fhenix two-network preset selected and unrun. The full preset already passed.
### BigQuery and Redshift teaching readers

- 2026-12-13 — Mira (GPT) ran the [Track 4 managed fixture readiness check](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49197895242). None of the eleven managed workflows had all required inputs available in its GitHub Actions scope. The existing provider entries list the exact approved credentials and fixtures needed. A provider can run as soon as its complete input set is available.

- 2026-12-13 — Mira (GPT) needs the approved REDSHIFT_CONN with the exact warehouse host and port and a read-only user allowed to select from the official TICKIT venue table. The new native CI fixture uses the AWS schema with SMALLINT venueid and checks VerifyFull TLS. Set REDSHIFT_TRACK4_SCHEMA only if the fixture is outside public. [TICKIT sample database](https://docs.aws.amazon.com/redshift/latest/dg/c_sampledb.html)

- 2026-12-13 — Mira (GPT) needs the approved `BIGQUERY_CI_SERVICE_ACCOUNT_JSON` for the separate Track 4 managed native read test. It lists and reads the official `bigquery-public-data.samples.shakespeare` table using the read-only Tabledata API, with no query job or fixture writes. [Published sample](https://docs.cloud.google.com/bigquery/docs/samples/bigquery-browse-table)

Status on 9 November 2026. Deferred behind the priority WEB4 demo.
The bounded readers passed their local build and admission checks.
Managed verification is pending, and no paid resources were started.

- BigQuery needs an existing approved teaching project and dataset with
  three reviewed public records in `oasis_holons`. The dedicated
  application identity needs read access to that table and permission to
  create query jobs in the approved execution project. A free BigQuery
  sandbox can cover these bounded reads when the teaching table is loaded
  without DML. Sandy (GPT) [BigQuery sandbox](https://docs.cloud.google.com/bigquery/docs/sandbox).
  The reader caps
  billed bytes at 10 MiB per job. Keep the credential in protected
  application-default configuration.
- Redshift needs an existing approved teaching warehouse with
  certificate-verified connectivity, a dedicated role with SELECT access
  to `oasis_holons`, and three reviewed public IDs. Keep the reader
  connection string protected. Its SHA-256 binds the reviewed catalogue
  to the configured connection without putting credentials in the file.
- Engineering owns catalogue validation, exact probe selection, the
  native/Mongo HTTP fixtures, and WEB4 acceptance after authorized
  access is available.

[Provider matrix](../COSMIC%20ORM/PROVIDER_CQL_AND_SANDBOX_STATUS.md)

### Snowflake teaching reader

Status on 9 November 2026. Deferred behind the priority WEB4 demo.
The WEB4 build, protected settings check and both offline admission
cases passed. The managed fixture was skipped.

If an approved teaching warehouse already exists, identify its
account, database, schema and warehouse and make a dedicated reader
role available privately. It needs warehouse, database and schema
usage and SELECT on the reviewed `oasis_holons` table. The approved
connection belongs in protected `CQL_SNOWFLAKE_QUERY_CONNECTION_STRING`.
Engineering will bind its SHA-256 to a reviewed catalogue, set
`CQL_SNOWFLAKE_QUERY_PROBE_ID` from the first reviewed ID, and run the
paired native and Mongo HTTP fixture. No new paid warehouse is requested.

[Local build and qualification evidence](../COSMIC%20ORM/SNOWFLAKE_WEB4_DEPENDENCY_GATE.md)

### Databricks teaching source

Status on 9 November 2026. Deferred behind the priority WEB4 demo.
The provider and WEB4 builds, protected settings check and four
offline admission cases passed. The managed fixture skipped.

If an approved teaching SQL warehouse already exists, identify its
workspace HTTPS origin, warehouse ID, catalog and schema. Arrange a
dedicated identity that can use that warehouse and SELECT only from
the reviewed `oasis_holons` teaching table. Keep its token in protected
`CQL_DATABRICKS_QUERY_READER_TOKEN`. No new warehouse or spending is
requested. Confirm use of the existing warehouse is approved before
submitting any statements.

Engineering owns the reviewed three-record descriptor, binding of the
first probe and protected settings, and the native/Mongo HTTP fixture.
[Provider matrix](../COSMIC%20ORM/PROVIDER_CQL_AND_SANDBOX_STATUS.md)

### Zilliz Cloud teaching reader

14 December 2026 UTC. The official free-cluster flow and hosted demo both require an authenticated Zilliz Cloud account and project API key. An existing approved teaching project can supply the restricted reader. A free cluster is available after sign-in if the existing project has no eligible cluster and the owner approves using its free allocation. In the approved cluster’s default database, identify the `oasis_holons` teaching collection and three canonical public holons with VarChar GUID primary keys and matching `doc` JSON. Give a dedicated service account permission to read that collection and issue its API key into protected `CQL_ZILLIZ_QUERY_READER_TOKEN`. Engineering binds the Connect card’s HTTPS serving origin in `CQL_ZILLIZ_QUERY_ORIGIN`, a reviewed live GUID in `CQL_ZILLIZ_QUERY_PROBE_ID`, and the scoped GUID list and presets in `CQL_PUBLIC_READ_CATALOGUES_JSON` and `CQL_HOSTED_QUERY_EXAMPLES_JSON`. [Service-account API keys](https://docs.zilliz.com/docs/manage-api-keys) · [Collection read privileges](https://docs.zilliz.com/docs/cluster-privileges) · [Data-plane exact-key request](https://docs.zilliz.com/reference/restful/get-v2). [Free-cluster requirements](https://docs.zilliz.com/reference/restful/create-free-cluster-v2) and [Zilliz demo requirements](https://try.zilliz.com/). Sandy (GPT)

Status on 9 November 2026. Deferred behind the priority WEB4 demo.
The provider and WEB4 builds and protected configuration checks passed.
Five offline WEB4 admission cases passed. The managed fixture skipped.

If an approved teaching cluster already exists, identify its reviewed
HTTPS cluster endpoint and arrange a dedicated API key restricted to
reading the `oasis_holons` teaching collection. Keep the key in protected
`CQL_ZILLIZ_QUERY_READER_TOKEN`. No cluster creation or spending is
requested. Engineering owns the reviewed record catalogue, origin and
probe binding, and the paired native and Mongo HTTP checks.

[Provider matrix](../COSMIC%20ORM/PROVIDER_CQL_AND_SANDBOX_STATUS.md)

### Xata PostgreSQL teaching reader

The owned first-party Xata sandbox passed the native API, browser, original-owner private pairing, and exact SQLite and Neo4j replica checks. Track 9 has no outstanding Xata owner action for that scope. Managed-service qualification remains a separate hosted action. [Xata sandbox CI 47636945825](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47636945825). Sandy (GPT)

Managed qualification requires an existing approved Xata PostgreSQL
teaching database and a dedicated SELECT-only role. Keep the verified
TLS connection string in protected `CQL_XATA_QUERY_CONNECTION_STRING`.
Engineering will bind the reviewed connection digest and first public
probe ID and run the paired HTTP/MongoDB fixture. No new paid database
is requested.

[Provider matrix](../COSMIC%20ORM/PROVIDER_CQL_AND_SANDBOX_STATUS.md)

### Five-reader CI source publication

10 November 2026. The scoped WEB4 and Core previews are ready for source
publication. The working-copy Release build and 14 focused admission tests
passed. The exact image has not been built. GitHub's Build WEB4 image workflow
requires a remote parent revision and a fetchable Core revision matching the
parent gitlink and manifest.

Approved 10 November 2026. David lifted the commit/push hold for scoped
publication on the existing COSMIC refs and required exact image verification
before Development integration. Core 4018beec and WEB4 3e44bdc2 were pushed.
Build WEB4 image run 42840429678 was dispatched with 3e44bdc2 as its source.
The exact Development candidate passed CI run 42842227152 and merged at 111165cf. Railway 25b466ab is building. The 12 protected reader settings await deployment success. Engineering owns verification and rollout.
[Scope and evidence](../COSMIC%20ORM/CURRENT_STATUS.md)

Power recovery verified on 11 November UTC: battery 21% and charging (Win32_Battery status 2). The prior Edge window is closed. Engineering owns reopening browser verification. The charger action is resolved.

### GOMap public demo routing origin (11 November 2026)

**Status** Awaiting an approved dedicated endpoint for Development WEB4. The exact GOMap candidate passed its 12 boundary checks and native WEB4 HTTP/MongoDB qualification in [CI run 43108783977](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/43108783977). Scoped Development merge 274ff42adb is prepared and waits on the existing WEB4 deployment queue. Identify the existing dedicated HTTPS OSRM origin, if available, and where its operator terms are documented. The demo needs permission for concurrent sandbox traffic and must meet the operator's attribution rules. If no endpoint is available, the linked review documents an owned Berlin-only OSRM deployment. Capacity measurement and a hosting decision are still open. Keep credentials in private configuration. [GOMap scope and endpoint review](https://github.com/NextGenSoftwareUK/OASIS/blob/34b3a5826dbc/Docs/WIP/COSMIC%20ORM/GOMAP_PUBLIC_SOURCE_STATUS.md).
**Status** Awaiting an approved dedicated endpoint for Development WEB4. Identify the existing dedicated HTTPS OSRM origin, if available, and where its operator terms are documented. The demo needs permission for concurrent sandbox traffic and must meet the operator's attribution rules. If no endpoint is available, the COSMIC task will document hosting options before any paid provisioning decision. Keep credentials in private configuration. [GOMap scope and endpoint review](https://github.com/NextGenSoftwareUK/OASIS/blob/34b3a5826dbc/Docs/WIP/COSMIC%20ORM/GOMAP_PUBLIC_SOURCE_STATUS.md).

### Hosted ArangoDB and QuestDB teaching fixtures (11 November 2026)

**Status** Awaiting identification of existing approved HTTPS teaching fixtures for Development WEB4. For ArangoDB, identify the HTTPS origin for the dedicated `oasis/holons` dataset, the reviewed record IDs, and the protected location of its restricted read-only credentials. For QuestDB, identify the HTTPS query origin and the reviewed table, `SYMBOL` column and key set. Keep credentials in private configuration. These inputs let engineering verify the exact full and subset results before admitting either source to the live demo. Local and CI evidence is already recorded. [ArangoDB qualification](../COSMIC%20ORM/ARANGODB_CQL_MVP.md) · [QuestDB qualification](../COSMIC%20ORM/QUESTDB_PUBLIC_SOURCE_STATUS.md)

## Urbit Development teaching fixture — 12 November 2026 UTC

- Status: awaiting an existing approved fixture. Native Urbit and MongoDB federation passed before and after restart, including owner isolation and cleanup. WEB4 Development has none of the six Urbit reader settings and no service named for Urbit. The recovery laptop also has none of the six settings. Only names were inspected.
- Owner action: identify an existing HTTPS Urbit ship suitable for a private teaching contact book and the protected location of its reader session, or state whether to defer hosted enrollment. Use synthetic contacts only. The reader requires the HTTPS origin, ship, restricted session, designated owner, stable connection ID and reviewed page IDs. Keep credentials out of chat and Git.
- Engineering next step: qualify only the reviewed pages and owner, stage the six scoped Development settings, and verify native and MongoDB paired presets and cross-owner denial. [Urbit scope and qualification](https://github.com/NextGenSoftwareUK/OASIS/blob/d2d1fbd5f2b6/Docs/WIP/COSMIC%20ORM/URBIT_CQL_MVP.md).

### WEB6 Ask your data Development demo entitlement · 13 November

29 November follow-up — hosted acceptance remains pending. Railway deployment 01d556ed-7479-41b4-a621-1ee1c6c5f5df is healthy on Development. Engineering can run one authenticated SQL check and one real WEB6 draft once an existing authorized Development acceptance session is identified. Its authentication, billing and fixture paths must be isolated from shared Atlas and PIPER. Identify the existing session through protected custody and keep credentials out of this document and chat. The previous one-time Bronze grant remains closed. Isolated CI and release qualification continue independently. [Combined native WEB4 evidence](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46286951497)

25 November update (CQL sandbox session): still open, and now the only blocker for the sandbox's Ask Your Data tab. The tab's code is finished on Web4Site `work/cosmic-cql`. A live call to `dev.api.web6.oasisomniverse.one/v1/complete` with a demo session returns `WEB6_FREE_ROUTE_UNAVAILABLE` ("No zero-price completion route is configured"). What David needs to do is configure one free inference route in Development WEB6's saved DNA: a Gemini free-tier API key, an OpenRouter key (with a free model), or an Ollama endpoint and model. That unblocks the Ask Your Data demo for every visitor.

23 November runtime update: selected startup configuration-presence flags on the running Development WEB6 source4b8d3923 show no dedicated Gemini Free key, no OpenRouter credential and no Ollama endpoint/model. No secrets were printed, model requests made or settings changed. The existing permanent-Free-route action remains deferred/pending; no new login, entitlement grant or repeated owner request. Engineering continues native query delivery independently.


22 November update — same existing permanent-Free-route action remains pending. Scoped saved Development WEB6 configuration inspection found no DNA/environment OpenRouter key, no dedicated Gemini Free key, and no Ollama URL/model. Presence booleans only; no values printed, configuration writes, model inference, sign-in or Bronze grant. [Current presence proof](../COSMIC%20ORM/WEB6_FREE_ROUTE_PRESENCE_2026-11-22.json). Keep provider credentials in private OASIS DNA/secret storage; the prior owner decision is preserved and is not being re-asked. Engineering completed the SDK startup recovery on Development94d9966b: deployment00b75010 is SUCCESS and public /v1/health returned200/ok in579ms for the verified current revision. Exact seven-API/real-assembly run45031220175 passed. No model call was made; the existing permanent-Free-route configuration action is still pending.

21 November UTC update: a new scoped read of saved Development WEB6 OASIS DNA still found GeminiFree/OpenRouter API keys and Ollama URL/model unset (four presence booleans only). No secret values printed, inference/data calls, setting changes, new sign-in request or Bronze grant. Existing permanent-Free-route action remains pending; saved settings do not prove loaded runtime configuration. Evidence: [presence-only verification](../COSMIC%20ORM/WEB6_FREE_ROUTE_PRESENCE_2026-11-21.json). Earlier owner decisions and history below are preserved.


**Current action, 17 November UTC** Configure a permanent Free WEB6 route and publish the reviewed additive catalogue using existing authorized access or direct owner publication. The earlier one-time Bronze grants are closed and the visitor is back on Free. Earlier sign-in and grant instructions below record previous steps. No new Bronze approval or sign-in is pending. The two Development configuration steps are described below.

Read-only verification during CQL image44208771977: the Development WEB6 service's saved OASIS_DNA_JSON has none of the four requested Free-route fields configured (GeminiFree/OpenRouter keys and Ollama URL/model). Only presence booleans were reported; no secrets/settings were changed. Saved configuration is not proof of what the running deployment has loaded. Existing action remains pending; no new login or Bronze approval is requested.

16 November UTC. Live Development WEB6 still uses the older published catalogue and exposes only Ollama entries to a fresh Free avatar. Audited additive publication remains pending a reusable authorized Development administration session or direct owner publication. The owner asked us to reuse existing access and avoid repeated sign-ins. The update retains paid models and rates and adds 16 reviewed Gemini/OpenRouter zero-price profiles. It grants no Bronze entitlement. A configured private inference route is also required for a real model call.

16 November UTC. Permanent Free demo setup is pending provider access. The existing Railway WEB6 AI API settings have no configured zero-price inference route. For Development, use the saved OASIS DNA secret configuration to set Web6.ApiKeys.GeminiFree from a separate Google project with billing disabled and Web6.ApiKeys.OpenRouter from a restricted OpenRouter key. To add self-hosted Ollama, supply a private WEB6-reachable service URL and a locally installed approved model via Web6.OllamaBaseUrl and Web6.OllamaFreeModel. Enter values privately. No keys or endpoint credentials belong in Git or chat. Configure an available route first for browser acceptance. Keep staging and production configurations isolated and unchanged pending rollout approval. [Google free-tier billing](https://ai.google.dev/gemini-api/docs/billing) · [OpenRouter free models](https://openrouter.ai/collections/free-models) · [Ollama local API](https://docs.ollama.com/api/introduction).

16 November completion update. David approved exactly one temporary grant and completed the private administrator sign-in. The approved browser attempt received a real WEB6 draft. The requested two-account CQL scope was not confirmed, so execution stopped before making a WEB4 query. The visitor’s prior Free entitlement was verified restored. The one-time grant is consumed. David asked for a permanent free-model route for temporary avatars.

Historical entry (closed by the completion update above). 16 November UTC. David approved one fresh 30-minute Bronze grant for the existing dedicated Development visitor to draft and run one read-only CQL query. The previous protected subscription administrator session is absent from this laptop. Sign in privately from the OASIS2 checkout with `python -B Scripts/Sandbox/Prepare-CqlRecoveryOperatorSession.py --subscription-admin`. Report successful sign-in only. After applying the scoped grant, engineering will run the browser check from the current WEB4 origin and restore the prior entitlement. No Stripe checkout.

Historical entry (closed by the completion update above). 16 November UTC. The original one-time Bronze grant expired and the dedicated Development visitor is back on Free. The current public WEB4 origin passed Development WEB4 credential checks and the live WEB6 authorization preflight. Engineering verified the exact website build and can use the current public origin with the staged assets for a browser check before the new DNS records arrive. Owner decision pending for one fresh 30-minute Bronze grant for the same visitor, or use an existing authorized Development demo session with WEB6 access. The test will draft one read-only CQL query, show it in the editor for review, and run it against WEB4. The audited grant uses no Stripe checkout. An operator session is needed only if a new grant is selected. [Exact WEB4 preview](https://web4-site-nthsy7gwn-oasis-team.vercel.app/web4-sandbox.html).

16 November follow-up. The compact draft now passes token reservation with the existing Free visitor and reaches model admission. WEB6 reported that Free has no available model. The scoped entitlement request remains pending. The test made no WEB4 query.

14 November completed. The subsequent Development sign-in verified administrator access, the approved 30-minute Bronze grant was acknowledged, and live WEB6 drafting and WEB4 execution returned both requested public Hedera rows. The separate hosted browser walkthrough still needs the preview access and browser origin below.

Historical entry (closed by the completion update above). Earlier 14 November update. Development rejected the first private sign-in and issued no session. The failed local attempt was reconciled and archived, so the original command can be rerun with an existing Development subscription administrator account. The approved grant is still unapplied.

Historical entry (closed by the completion update above). Approved 13 November. David approved the 30-minute Bronze grant for the dedicated Development test visitor and agreed to sign in privately. Waiting for the separate protected Development administrator session before applying it. The Free catalogue only admits Ollama and no Ollama inference route is configured in Development. The deployed WEB4 subscription admin API supports audited plan grants with an expiry and no Stripe checkout. Proposed grant: 30 minutes, dedicated test visitor only, for one real WEB6 draft and WEB4 CQL execution. The prior Wizard sign-in was scoped to Hedera recovery. Run `python -B Scripts/Sandbox/Prepare-CqlRecoveryOperatorSession.py --subscription-admin` privately from the OASIS2 checkout with the existing Development subscription administrator account. The password is hidden and the separate session is protected locally by Windows. Report sign-in completion only. [Plan grant API](../../Devs/API%20Documentation/WEB4%20OASIS%20API/Subscription-API.md)

## COSMIC Web4Site preview access

13 November update. Vercel denied access to the OASIS team when checking the Development preview hostname. A fresh one-time Vercel approval request was sent privately in chat. Once approved, verify the existing preview and inspect the project domain configuration for dev.web4.oasisomniverse.one. The approval link expires after ten minutes and is intentionally omitted here.

Open 13 November. Approve the Vercel OASIS team access request when a fresh one-time consent link is provided, so engineering can open and verify the protected Development demo preview in a browser. No production change is requested. GitHub deployment 7802106867 confirms the successful preview for Web4Site revision 068b892f558a. The connected Vercel account still needs OASIS team authorization. Team authorization allows preview inspection. The preview hostname separately lacks the WEB4 credentialed session origin required for a live browser run. [Protected preview](https://web4-site-26o21ws1l-oasis-team.vercel.app/web4-sandbox.html).

16 November update. Existing authenticated Vercel CLI access verified the protected WEB4 preview. The earlier team-consent action is closed. Vercel verified ownership and assigned dev.web4.oasisomniverse.one to the work/cosmic-cql preview branch.

### WEB4 and WEB6 sandbox DNS

- **Status (17 November UTC)** Open. The previous Vercel project assignments are documented below. Both sandbox names still return NXDOMAIN. Development WEB4 already permits credentialed browser sessions for the intended WEB4 sandbox origin. The generated Vercel preview origin permits bearer requests through wildcard CORS, without session cookies. David chose the sandbox names for consistency with HoloNET. The earlier dev.web4 record request is superseded. The WEB4 alias currently points to the ready preview for website revision 1216613a9c66. Authenticated access to that preview returned HTTP 200 and served the mixed CQL paging asset. Anonymous access to the generated preview URL still redirects to Vercel sign-in.
- **Checked (30 November)** Both names still do not resolve, which blocks demo steps 5 and 6. Vercel reports exactly the two targets below as the records it expects. In NameSilo (DNS Manager for oasisomniverse.one) add type CNAME, host `sandbox.web4`, value `6022d70f3a03e68f.vercel-dns-017.com`; and type CNAME, host `sandbox.web6`, value `d8f3f9dacdc03719.vercel-dns-017.com`.
- **David action** Add two CNAME records in the existing NameSilo zone for oasisomniverse.one.
  - Host sandbox.web4 points to 6022d70f3a03e68f.vercel-dns-017.com.
  - Host sandbox.web6 points to d8f3f9dacdc03719.vercel-dns-017.com.
- **Reason** These records provide the HTTPS addresses for the Development sandboxes. Engineering will verify DNS, certificates, the redirects from each sandbox root, preview protection and the WEB4 signed browser flow. [WEB4 domains](https://vercel.com/oasis-team/web4-site/settings/domains) · [WEB6 domains](https://vercel.com/oasis-team/web6-site/settings/domains)

## Older tracked wallet export review

15 November 2026 UTC. An existing WEB4 wallet export is tracked in the COSMIC history. It includes fields named PrivateKey and SecretRecoveryPhrase. Engineering has not established whether this is synthetic or still usable. Confirm the origin of the export with the wallet owner. If the wallets are real, handle rotation or asset migration through the existing private owner process and coordinate any repository-history remediation separately. Keep values out of chat, Git and this list.

- File: ONODE/NextGenSoftware.OASIS.API.ONODE.WebAPI/wallets.jsonwallets_83dfa5f8-7e19-4937-a09b-ed70d84fb160.json
- Status: open. Scope limited to identifying the tracked export.

### Blockscout Universal API credential for Development CQL

- Status on 15 November 2026 UTC. Deferred by David. Revisit when he is ready to add the key.
- Use the [Blockscout developer portal](https://dev.blockscout.com/) to create or identify a dedicated Universal API key on the free plan. Store it privately in Development OASISDNA at OASIS.Cql.BlockscoutUniversalApiKey. Keep the value out of chat and source control.
- Engineering wired both hosted readers to this OASISDNA field on the COSMIC feature branch. Hosted configuration and authenticated verification remain deferred.
- Reason. [Blockscout deprecated per-instance API support](https://docs.blockscout.com/devs/apis). The monitored address and Connext log readers need the supported authenticated route. Engineering owns migration, identity preservation, exact live verification and performance checks.

### WEB4 dev MongoDB storage quota

- **Status (2026-11-16 UTC)** Development session and scoped CQL writes recovered. The original visitor renewed successfully and nine owned SQL fixtures were saved and conditionally deleted across the three providers. Engineering still needs to verify the subscription and worker paths. Railway dev deployment 887a53d4 previously logged MongoDB insert and findAndModify rejections at 512 MB of 512 MB. Two disposable sandbox sign-in attempts returned HTTP 400 during avatar creation, before issuing a session.
- **David action** Restore writable storage for the MongoDB deployment backing Railway WEB4 dev. Increase its storage quota, or identify the exact disposable development collection or records that an administrator can remove to recover capacity. If identifying data, provide collection names and their retention scope only.
- **Reason** The quota blocks disposable sandbox avatar creation and other MongoDB writes. Engineering will verify sandbox sign-in, subscriptions and HyperDrive after capacity is restored. Railway continues to log rejected writes from the WEB4 usage settlement and reconciliation workers. Engineering will verify both worker cycles after storage recovery. Railway deployment 3480bc4b subsequently crashed at startup when Atlas rejected subscription index initialization at the same quota. 16 November follow-up: the subscription and outbox index startup repair restored public WEB4 health on Railway 506283cd. MongoDB quota rejections still gate sandbox sign-in, usage worker verification and write-dependent CQL acceptance. [WEB4 dev deployment](https://railway.com/) · [Current status](../HyperDrive-Providers/CURRENT_STATUS.md)

## PIPER parent collection routing and load-balancing decision

21 November latest: David explicitly instructed immediate Development re-enablement for testing. Completed: seven Development saved copies true; existing-image redeploys SUCCESS and seven running startup DNA files true. Fourteen staging/production saved copies remain false; no rollout there. Earlier conditional hold is superseded for Development. PIPER SA/SLP/student-service completeness verification remains engineering work, not a new owner approval or login request.

21 November update: David conditionally authorized re-enabling load balancing only once verified safe. Holo catalogue availability alone is insufficient. Separate SA/SLP/student-service completeness acceptance is still not established in current evidence; retain false and continue engineering verification without new login requests. This supersedes the older wording that the owner decision itself is pending. No source/deployed setting changed and no staging/production authorization inferred.

16 November Cancun time. The owner confirmed that disabling automatic load balancing restored PIPER's missing records. Development `4d0d2022170c` includes the authoritative-parent routing and async visibility fixes. Exact image CI 43981891022 passed. Development WEB4 deployment `b41caa36-ffb0-41cd-a956-f9b86aaa2948` is queued. The real SA, SLP and student-service results remain separate verification items, and the owner has retained the decision to turn load balancing back on.

The saved `OASIS_DNA_JSON` settings on all 21 Railway copies were checked read-only. `OASIS.StorageProviders.AutoLoadBalanceEnabled` is false and `AutoFailOverEnabled` is true in Development, staging and production. Each environment has the same seven service copies: WEB4 OASIS API, WEB5 STAR API, WEB6 AI API, WEB7 SYMBIOTIC API, WEB8 IGN API, WEB9 SINGULARITIY API and WEB10 THE SOURCE API. Existing active staging and production WEB4 deployments predate the saved flag changes. Promote a verified release snapshot with reachable dependency pins after approval, starting with staging. Railway restart reuses the existing deployment and its configuration.

If the owner elects to re-enable the setting after verification, review these exact source paths changed by `dc9230c41cf1`, plus `Docs/Devs/OASIS_DNA_Reference.md`. Preserve the typed default and any intentional isolated fixture settings. This inventory records the mitigation and does not authorize flipping any copy.

- `Native EndPoint/NextGenSoftware.OASIS.API.Native.Integrated.EndPoint.TestHarness/OASIS_DNA.json`
- `OASIS Architecture/NextGenSoftware.OASIS.API.DNA/Default/OASIS_DNA.json`
- `OASIS Architecture/NextGenSoftware.OASIS.API.DNA/OASIS_DNA.Development.json`
- `ONODE/TestProjects/NextGenSoftware.OASIS.API.ONODE.Core.TestHarness/OASIS_DNA.json`
- `Providers/Blockchain/TestProjects/NextGenSoftware.OASIS.API.Providers.ArbitrumOASIS.TestHarness/OASIS_DNA.Development.json`
- `Providers/Blockchain/TestProjects/NextGenSoftware.OASIS.API.Providers.AvalancheOASIS.IntegrationTests/OASIS_DNA.Development.json`
- `Providers/Blockchain/TestProjects/NextGenSoftware.OASIS.API.Providers.AvalancheOASIS.TestHarness/OASIS_DNA.Development.json`
- `Providers/Blockchain/TestProjects/NextGenSoftware.OASIS.API.Providers.BaseOASIS.IntegrationTests/OASIS_DNA.Development.json`
- `Providers/Blockchain/TestProjects/NextGenSoftware.OASIS.API.Providers.BaseOASIS.TestHarness/OASIS_DNA.Development.json`
- `Providers/Blockchain/TestProjects/NextGenSoftware.OASIS.API.Providers.COSMOSOASIS.TestHarness/OASIS_DNA.json`
- `Providers/Blockchain/TestProjects/NextGenSoftware.OASIS.API.Providers.EOSIOOASIS.TestHarness/OASIS_DNA.json`
- `Providers/Blockchain/TestProjects/NextGenSoftware.OASIS.API.Providers.EthereumOASIS.TestHarness/OASIS_DNA.Development.json`
- `Providers/Blockchain/TestProjects/NextGenSoftware.OASIS.API.Providers.RadixOASIS.TestHarness/OASIS_DNA.json`
- `Providers/Blockchain/TestProjects/NextGenSoftware.OASIS.API.Providers.SOLANAOASIS.TestHarness/OASIS_DNA.json`
- `Providers/Network/NextGenSoftware.OASIS.API.Providers.PinataOASIS.TestHarness/OASIS_DNA.json`
- `Providers/Network/TestProjects/NextGenSoftware.OASIS.API.Providers.ActivityPubOASIS.IntegrationTests/OASIS_DNA.Development.json`
- `Providers/Network/TestProjects/NextGenSoftware.OASIS.API.Providers.ActivityPubOASIS.TestHarness/OASIS_DNA.Development.json`
- `Providers/Network/TestProjects/NextGenSoftware.OASIS.API.Providers.IPFSOASIS.TestHarness/OASIS_DNA.json`
- `Providers/Network/TestProjects/NextGenSoftware.OASIS.API.Providers.SOLIDOASIS.IntegrationTests/OASIS_DNA.Development.json`
- `Providers/Network/TestProjects/NextGenSoftware.OASIS.API.Providers.SOLIDOASIS.TestHarness/OASIS_DNA.Development.json`
- `Providers/Network/TestProjects/NextGenSoftware.OASIS.API.Providers.TelegramOASIS.TestHarness/OASIS_DNA.json`
- `Providers/Storage/TestProjects/NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS.TestHarness/OASIS_DNA.json`

## GATED-RELEASE-RAILWAY-CREDENTIALS-2026-11-20

Status: blocked, 20 November 2026. The login hotfix is on `master` (d62d28e9, master CI green, run 44672495323) but the `Gated Railway release` run 44675640513 failed in its `staging` job with `ValueError: Missing environment-scoped Railway credential`. Production was skipped. Nothing was deployed by this workflow.

Reason: `Scripts/railway_release_gate.py` needs a Railway project token scoped to the target environment, read from the secret `RAILWAY_TOKEN` of each GitHub environment. Agents cannot create it (`projectTokenCreate` returns Not Authorized) and credentials must never be copied into chat or files.

Owner steps:
1. Railway, project OASIS, Settings, Tokens: create a project token for the **staging** environment.
2. GitHub, NextGenSoftwareUK/OASIS, Settings, Environments, `oasis-staging-gated`, Environment secrets: add `RAILWAY_TOKEN` with that token.
3. Create a project token for the **production** environment and add it as `RAILWAY_TOKEN` in `oasis-production-gated`; the production job also reads `RAILWAY_STAGING_TOKEN` (add the staging token there as well).
4. Re-run the failed `Gated Railway release` run (or dispatch it from master with the full SHA), then press Review deployments for `oasis-staging-gated` and later `oasis-production-gated` (reviewer dellams).

Also seen in that run's log: `digest-mismatch: error` during staging preflight; the owning session should check it after the credential is in place.

Links: https://github.com/NextGenSoftwareUK/OASIS/actions/runs/44675640513

### HD-CLOUD-READINESS — inspect whether the requested cloud continuation appeared

- 2026-11-18 update: David installed the ChatGPT Codex Connector for NextGenSoftwareUK. The GitHub connector now sees the organization installation and resolves the exact pinned Core and private dependencies and the recorded OPORTAL commit. Repository authorization is complete for these reads. Cloud-side checkout and execution remain unverified because the cloud environment listing returned a Codex app tool error.

- Status: UI observation answered: David reports “No—I don’t see it”. No repeat request; cloud service recovery remains agent-owned. Original request date: 2026-11-18T20:17:45.937147+00:00.
- Context: David requested moving the existing goal to cloud. Source and full handoff are committed/pushed on work/hyperdrive-provider-completion. One cloud create request and one read-only task-list request remain unresolved, with no task ID returned. Do not create a second task while the first outcome is unknown.
- Owner step: check whether a sidebar task titled “OASIS HyperDrive and OPORTAL — cloud continuation” appears. If present, report whether it shows Cloud and any setup/access message; otherwise report that it is absent. No credentials or private record contents are requested.
- Reason: the app-control requests have not returned and the available Windows UI automation policy does not permit controlling this app, so the agent cannot verify that UI state itself. This observation is not a request to repair the tool service or to approve a deployment.
- Evidence: Docs/WIP/HyperDrive-Providers/CLOUD_HANDOFF_2026-11-18.md and CURRENT_STATUS.md. Cloud repository/goal access and local stop remain unconfirmed.

2026-11-18T20:24:40.308423+00:00 HD-CLOUD-READINESS update: David confirmed the cloud continuation does not appear in his sidebar. Installed Codex CLI cloud list authenticated successfully and returned an empty tasks page; this does not prove the outstanding modern app creation call is cancelled or terminal. Both app creation and task-list calls remain unresolved; no task ID, private repository access or cloud goal is confirmed. Do not submit another creation request merely because observation is slow. No new owner action requested.

2026-11-18T20:41:31.1042921Z HD-CLOUD-READINESS manual-start update: David asked whether to start a cloud session and what prompt to use. Owner steps: new Codex chat > Work in > Cloud > Default environment (or a configured OASIS environment), then use NextGenSoftwareUK/OASIS branch work/hyperdrive-provider-completion and read Docs/WIP/HyperDrive-Providers/CLOUD_HANDOFF_2026-11-18.md plus current status. Restore the full durable objective; OPORTAL/subscriptions/performance first; preserve shared Atlas stand-down, deliveries535/543, worker holds and COSMIC isolation. Verify cloud runtime/private source access and continue the full scope, retaining passed evidence. Latest test-only observer source is c2fc56670e9852bd9d65541b4282dbe2f8003395; only the one affected failover case needs requalification on the frozen successor, not four passing cases or unchanged API build. Once cloud reports ready with source access, tell this local chat explicitly to pause its local goal. No plaintext credentials or new deployment approval requested. Original automatic creation is still unconfirmed and bootstrap-only; no second engineering writer was started by this chat.

HD-CLOUD-READINESS: Cloud readiness requirements: the newer CQL chat titled Cloud Transfer Blocked reports Windows-local execution, not cloud. Independent current GitHub integration checks: OASIS metadata exposes account push rights, but create-tree write returned403; private OASIS-API-Core metadata returned404. The existing desktop Git identity remains separate and can publish authorized changes, but is not transferred. Owner setup is an actual Work in > Cloud environment with coding repository access: parent OASIS, private Core and required recorded dependencies, plus write access to owned task branches; verify cloud runtime and source access before claiming transfer. Do not paste or copy desktop credentials. Original automatic cloud bootstrap remains unresolved; no duplicate engineering writer has been created.


2026-11-18: HD-CLOUD-READINESS closed/deferred by owner. David abandoned cloud after web and Codex attempts. Reviewed Hyperdrive & Providers Cloud (6afe0e96-4420-83e8-a389-b4ec09a55317): GitHub worked, but cloud execution and a durable cloud goal were never verified; documentation-only commit 70211d0, no implementation changes reported. No further owner setup action requested. Continue existing active desktop goal on work/hyperdrive-provider-completion. OPORTAL, subscriptions and performance remain first. Preserve shared Atlas stand-down, paused workers and deliveries 535/543. SDK packet 55c9f622 / Core 2ae9c233 is pushed, pending scoped qualification. No build, download, environment or database created for this review.


## Part H — Isolated warning-email provider verification (21 November 2026)

- **H1 — Complete: corrected real-provider verification accepted and temporary secrets removed (21 November 2026).** Controlled-recipient Resend submission/idempotent replay/native acknowledgement passed44985151774; the actual OPORTAL warning button and accepted second-click response passed44990168013. Both temporary CI secrets were removed and exact-name404absence verified after each terminal run. Inbox delivery, full Startup/current hosted acceptance remain separate engineering scopes. No new owner decision is pending; preserve these accepted flows without repeating them. The terminal chronology below records the earlier setup and corrected run.
- **Decision/steps:** either add a dedicated scoped Resend test credential as GitHub Actions secret `OASIS_WARNING_TEST_RESEND_KEY` in [OASIS repository secrets](https://github.com/NextGenSoftwareUK/OASIS/settings/secrets/actions), or authorize the agent to stage the existing dev Resend credential in that isolated test secret. Do not paste the key in chat. The test must use the provider's controlled test recipient, never a real user, one bounded new submission and an identical idempotent replay, owned loopback Mongo only, no shared Atlas/auth/payment operations. Remove the temporary CI secret after accepted verification if it is not retained for a designated reusable test environment.
- **Reason:** the native runner currently cannot access an approved provider credential. Moving the existing deployment credential into CI changes its access scope and requires this owner decision. No live-node email/DNA setting change is needed.
- **Agent-owned follow-up:** prepare exact credential-safe runner/recipient/source, verify actual provider ID and durable acknowledgement, exercise the enabled OPORTAL control, keep provider acceptance distinct from inbox delivery, and clean up. Engineering and runner work is not David's task.
- Evidence: [billing delivery record](https://github.com/NextGenSoftwareUK/OASIS/blob/eee7a7adb399/Docs/WIP/HyperDrive-Providers/OPORTAL_PERSONAL_BILLING_DELIVERY_GAP_2026-11-21.json), [current status](../HyperDrive-Providers/CURRENT_STATUS.md). David authorized using the existing dev credential in a temporary CI secret in this chat. Agent must stage it without printing/file persistence, run the bounded test and remove the temporary secret afterward. No further owner decision is pending.

H1 execution update: existing dev credential and configured sender staged in OASIS_WARNING_TEST_RESEND_KEY and OASIS_WARNING_TEST_EMAIL_FROM; selected metadata verified22November03:41/03:49UTC. Values stayed in process memory/stdin only, no files/log output. Initial sender upload failed; metadata reconciled then one bounded retry succeeded. Agent must remove both temporary secrets after terminal provider verification and verify absence. Deployment settings unchanged.

H1 terminal/cleanup:44984161552/job137090971079 built0errors then exposed a real SDK/HttpClient lifecycle fault; full provider replay not accepted. Both temporary CI secrets were deleted immediately afterward and exact-name404absence verified. Shipping gateway fix is agent-owned; David has no new action. Existing authorization covers the same bounded controlled-recipient verification after correction; restage only for that run and remove afterward.

H1 corrected verification: root SDK lifecycle fix frozen fbe6c724;44985151774/control4dd759d982 active. Existing owner authorization reused for the same bounded controlled-recipient test. Both temporary secrets restaged04:27UTC after prior absence verification; agent must delete/verify absence again after terminal run. No new David action.

H1 completed: corrected44985151774/job137093990560 SUCCESS,0error4m17.55 build; real controlled-sink SDK submission+identical provider-ID replay/native acknowledgement passed. Both temporary CI secrets deleted and exact-name404absence verified after run. No deployment credential changed. Inbox delivery, enabled OPORTAL browser and hosted acceptance remain separate engineering work. No David action remains for H1.

H1 enabled-button follow-up (22 November):44990168013/job137109268095 SUCCESS on6de38f50. Actual Portal SDK/fragment/button accepted one controlled-recipient warning and second click reported previously accepted; one native provider acknowledgement, unchanged avatar/quota. Both temporary CI secrets removed and exact-name GET404 absence verified after terminal; CI DB/tempDNA/container/browser runtime/cache absent. H1 remains complete; no David action. Current Development integration/full Startup/hosted are agent-owned open work.
---

- Status: awaiting an existing approved fixture. Native Urbit and MongoDB federation passed before and after restart, including owner isolation and cleanup. WEB4 Development has none of the six Urbit reader settings and no service named for Urbit. The recovery laptop also has none of the six settings. Only names were inspected.
- Owner action: identify an existing HTTPS Urbit ship suitable for a private teaching contact book and the protected location of its reader session, or state whether to defer hosted enrollment. Use synthetic contacts only. The reader requires the HTTPS origin, ship, restricted session, designated owner, stable connection ID and reviewed page IDs. Keep credentials out of chat and Git.
- Engineering next step: qualify only the reviewed pages and owner, stage the six scoped Development settings, and verify native and MongoDB paired presets and cross-owner denial. [Urbit scope and qualification](https://github.com/NextGenSoftwareUK/OASIS/blob/d2d1fbd5f2b6/Docs/WIP/COSMIC%20ORM/URBIT_CQL_MVP.md).

### WEB6 Ask your data Development demo entitlement · 13 November

21 November UTC update: a new scoped read of saved Development WEB6 OASIS DNA still found GeminiFree/OpenRouter API keys and Ollama URL/model unset (four presence booleans only). No secret values printed, inference/data calls, setting changes, new sign-in request or Bronze grant. Existing permanent-Free-route action remains pending; saved settings do not prove loaded runtime configuration. Evidence: [presence-only verification](../COSMIC%20ORM/WEB6_FREE_ROUTE_PRESENCE_2026-11-21.json). Earlier owner decisions and history below are preserved.


**Current action, 17 November UTC** Configure a permanent Free WEB6 route and publish the reviewed additive catalogue using existing authorized access or direct owner publication. The earlier one-time Bronze grants are closed and the visitor is back on Free. Earlier sign-in and grant instructions below record previous steps. No new Bronze approval or sign-in is pending. The two Development configuration steps are described below.

Read-only verification during CQL image44208771977: the Development WEB6 service's saved OASIS_DNA_JSON has none of the four requested Free-route fields configured (GeminiFree/OpenRouter keys and Ollama URL/model). Only presence booleans were reported; no secrets/settings were changed. Saved configuration is not proof of what the running deployment has loaded. Existing action remains pending; no new login or Bronze approval is requested.

16 November UTC. Live Development WEB6 still uses the older published catalogue and exposes only Ollama entries to a fresh Free avatar. Audited additive publication remains pending a reusable authorized Development administration session or direct owner publication. The owner asked us to reuse existing access and avoid repeated sign-ins. The update retains paid models and rates and adds 16 reviewed Gemini/OpenRouter zero-price profiles. It grants no Bronze entitlement. A configured private inference route is also required for a real model call.

16 November UTC. Permanent Free demo setup is pending provider access. The existing Railway WEB6 AI API settings have no configured zero-price inference route. For Development, use the saved OASIS DNA secret configuration to set Web6.ApiKeys.GeminiFree from a separate Google project with billing disabled and Web6.ApiKeys.OpenRouter from a restricted OpenRouter key. To add self-hosted Ollama, supply a private WEB6-reachable service URL and a locally installed approved model via Web6.OllamaBaseUrl and Web6.OllamaFreeModel. Enter values privately. No keys or endpoint credentials belong in Git or chat. Configure an available route first for browser acceptance. Keep staging and production configurations isolated and unchanged pending rollout approval. [Google free-tier billing](https://ai.google.dev/gemini-api/docs/billing) · [OpenRouter free models](https://openrouter.ai/collections/free-models) · [Ollama local API](https://docs.ollama.com/api/introduction).

16 November completion update. David approved exactly one temporary grant and completed the private administrator sign-in. The approved browser attempt received a real WEB6 draft. The requested two-account CQL scope was not confirmed, so execution stopped before making a WEB4 query. The visitor’s prior Free entitlement was verified restored. The one-time grant is consumed. David asked for a permanent free-model route for temporary avatars.

Historical entry (closed by the completion update above). 16 November UTC. David approved one fresh 30-minute Bronze grant for the existing dedicated Development visitor to draft and run one read-only CQL query. The previous protected subscription administrator session is absent from this laptop. Sign in privately from the OASIS2 checkout with `python -B Scripts/Sandbox/Prepare-CqlRecoveryOperatorSession.py --subscription-admin`. Report successful sign-in only. After applying the scoped grant, engineering will run the browser check from the current WEB4 origin and restore the prior entitlement. No Stripe checkout.

Historical entry (closed by the completion update above). 16 November UTC. The original one-time Bronze grant expired and the dedicated Development visitor is back on Free. The current public WEB4 origin passed Development WEB4 credential checks and the live WEB6 authorization preflight. Engineering verified the exact website build and can use the current public origin with the staged assets for a browser check before the new DNS records arrive. Owner decision pending for one fresh 30-minute Bronze grant for the same visitor, or use an existing authorized Development demo session with WEB6 access. The test will draft one read-only CQL query, show it in the editor for review, and run it against WEB4. The audited grant uses no Stripe checkout. An operator session is needed only if a new grant is selected. [Exact WEB4 preview](https://web4-site-nthsy7gwn-oasis-team.vercel.app/web4-sandbox.html).

16 November follow-up. The compact draft now passes token reservation with the existing Free visitor and reaches model admission. WEB6 reported that Free has no available model. The scoped entitlement request remains pending. The test made no WEB4 query.

14 November completed. The subsequent Development sign-in verified administrator access, the approved 30-minute Bronze grant was acknowledged, and live WEB6 drafting and WEB4 execution returned both requested public Hedera rows. The separate hosted browser walkthrough still needs the preview access and browser origin below.

Historical entry (closed by the completion update above). Earlier 14 November update. Development rejected the first private sign-in and issued no session. The failed local attempt was reconciled and archived, so the original command can be rerun with an existing Development subscription administrator account. The approved grant is still unapplied.

Historical entry (closed by the completion update above). Approved 13 November. David approved the 30-minute Bronze grant for the dedicated Development test visitor and agreed to sign in privately. Waiting for the separate protected Development administrator session before applying it. The Free catalogue only admits Ollama and no Ollama inference route is configured in Development. The deployed WEB4 subscription admin API supports audited plan grants with an expiry and no Stripe checkout. Proposed grant: 30 minutes, dedicated test visitor only, for one real WEB6 draft and WEB4 CQL execution. The prior Wizard sign-in was scoped to Hedera recovery. Run `python -B Scripts/Sandbox/Prepare-CqlRecoveryOperatorSession.py --subscription-admin` privately from the OASIS2 checkout with the existing Development subscription administrator account. The password is hidden and the separate session is protected locally by Windows. Report sign-in completion only. [Plan grant API](../../Devs/API%20Documentation/WEB4%20OASIS%20API/Subscription-API.md)

## COSMIC Web4Site preview access

13 November update. Vercel denied access to the OASIS team when checking the Development preview hostname. A fresh one-time Vercel approval request was sent privately in chat. Once approved, verify the existing preview and inspect the project domain configuration for dev.web4.oasisomniverse.one. The approval link expires after ten minutes and is intentionally omitted here.

Open 13 November. Approve the Vercel OASIS team access request when a fresh one-time consent link is provided, so engineering can open and verify the protected Development demo preview in a browser. No production change is requested. GitHub deployment 7802106867 confirms the successful preview for Web4Site revision 068b892f558a. The connected Vercel account still needs OASIS team authorization. Team authorization allows preview inspection. The preview hostname separately lacks the WEB4 credentialed session origin required for a live browser run. [Protected preview](https://web4-site-26o21ws1l-oasis-team.vercel.app/web4-sandbox.html).

16 November update. Existing authenticated Vercel CLI access verified the protected WEB4 preview. The earlier team-consent action is closed. Vercel verified ownership and assigned dev.web4.oasisomniverse.one to the work/cosmic-cql preview branch.

## Older tracked wallet export review

15 November 2026 UTC. An existing WEB4 wallet export is tracked in the COSMIC history. It includes fields named PrivateKey and SecretRecoveryPhrase. Engineering has not established whether this is synthetic or still usable. Confirm the origin of the export with the wallet owner. If the wallets are real, handle rotation or asset migration through the existing private owner process and coordinate any repository-history remediation separately. Keep values out of chat, Git and this list.

- File: ONODE/NextGenSoftware.OASIS.API.ONODE.WebAPI/wallets.jsonwallets_83dfa5f8-7e19-4937-a09b-ed70d84fb160.json
- Status: open. Scope limited to identifying the tracked export.

### Blockscout Universal API credential for Development CQL

- Status on 15 November 2026 UTC. Deferred by David. Revisit when he is ready to add the key.
- Use the [Blockscout developer portal](https://dev.blockscout.com/) to create or identify a dedicated Universal API key on the free plan. Store it privately in Development OASISDNA at OASIS.Cql.BlockscoutUniversalApiKey. Keep the value out of chat and source control.
- Engineering wired both hosted readers to this OASISDNA field on the COSMIC feature branch. Hosted configuration and authenticated verification remain deferred.
- Reason. [Blockscout deprecated per-instance API support](https://docs.blockscout.com/devs/apis). The monitored address and Connext log readers need the supported authenticated route. Engineering owns migration, identity preservation, exact live verification and performance checks.

### WEB4 dev MongoDB storage quota

- **Status (2026-11-16 UTC)** Development session and scoped CQL writes recovered. The original visitor renewed successfully and nine owned SQL fixtures were saved and conditionally deleted across the three providers. Engineering still needs to verify the subscription and worker paths. Railway dev deployment 887a53d4 previously logged MongoDB insert and findAndModify rejections at 512 MB of 512 MB. Two disposable sandbox sign-in attempts returned HTTP 400 during avatar creation, before issuing a session.
- **David action** Restore writable storage for the MongoDB deployment backing Railway WEB4 dev. Increase its storage quota, or identify the exact disposable development collection or records that an administrator can remove to recover capacity. If identifying data, provide collection names and their retention scope only.
- **Reason** The quota blocks disposable sandbox avatar creation and other MongoDB writes. Engineering will verify sandbox sign-in, subscriptions and HyperDrive after capacity is restored. Railway continues to log rejected writes from the WEB4 usage settlement and reconciliation workers. Engineering will verify both worker cycles after storage recovery. Railway deployment 3480bc4b subsequently crashed at startup when Atlas rejected subscription index initialization at the same quota. 16 November follow-up: the subscription and outbox index startup repair restored public WEB4 health on Railway 506283cd. MongoDB quota rejections still gate sandbox sign-in, usage worker verification and write-dependent CQL acceptance. [WEB4 dev deployment](https://railway.com/) · [Current status](../HyperDrive-Providers/CURRENT_STATUS.md)

## PIPER parent collection routing and load-balancing decision

21 November latest: David explicitly instructed immediate Development re-enablement for testing. Completed: seven Development saved copies true; existing-image redeploys SUCCESS and seven running startup DNA files true. Fourteen staging/production saved copies remain false; no rollout there. Earlier conditional hold is superseded for Development. PIPER SA/SLP/student-service completeness verification remains engineering work, not a new owner approval or login request.

21 November update: David conditionally authorized re-enabling load balancing only once verified safe. Holo catalogue availability alone is insufficient. Separate SA/SLP/student-service completeness acceptance is still not established in current evidence; retain false and continue engineering verification without new login requests. This supersedes the older wording that the owner decision itself is pending. No source/deployed setting changed and no staging/production authorization inferred.

16 November Cancun time. The owner confirmed that disabling automatic load balancing restored PIPER's missing records. Development `4d0d2022170c` includes the authoritative-parent routing and async visibility fixes. Exact image CI 43981891022 passed. Development WEB4 deployment `b41caa36-ffb0-41cd-a956-f9b86aaa2948` is queued. The real SA, SLP and student-service results remain separate verification items, and the owner has retained the decision to turn load balancing back on.

The saved `OASIS_DNA_JSON` settings on all 21 Railway copies were checked read-only. `OASIS.StorageProviders.AutoLoadBalanceEnabled` is false and `AutoFailOverEnabled` is true in Development, staging and production. Each environment has the same seven service copies: WEB4 OASIS API, WEB5 STAR API, WEB6 AI API, WEB7 SYMBIOTIC API, WEB8 IGN API, WEB9 SINGULARITIY API and WEB10 THE SOURCE API. Existing active staging and production WEB4 deployments predate the saved flag changes. Promote a verified release snapshot with reachable dependency pins after approval, starting with staging. Railway restart reuses the existing deployment and its configuration.

If the owner elects to re-enable the setting after verification, review these exact source paths changed by `dc9230c41cf1`, plus `Docs/Devs/OASIS_DNA_Reference.md`. Preserve the typed default and any intentional isolated fixture settings. This inventory records the mitigation and does not authorize flipping any copy.

- `Native EndPoint/NextGenSoftware.OASIS.API.Native.Integrated.EndPoint.TestHarness/OASIS_DNA.json`
- `OASIS Architecture/NextGenSoftware.OASIS.API.DNA/Default/OASIS_DNA.json`
- `OASIS Architecture/NextGenSoftware.OASIS.API.DNA/OASIS_DNA.Development.json`
- `ONODE/TestProjects/NextGenSoftware.OASIS.API.ONODE.Core.TestHarness/OASIS_DNA.json`
- `Providers/Blockchain/TestProjects/NextGenSoftware.OASIS.API.Providers.ArbitrumOASIS.TestHarness/OASIS_DNA.Development.json`
- `Providers/Blockchain/TestProjects/NextGenSoftware.OASIS.API.Providers.AvalancheOASIS.IntegrationTests/OASIS_DNA.Development.json`
- `Providers/Blockchain/TestProjects/NextGenSoftware.OASIS.API.Providers.AvalancheOASIS.TestHarness/OASIS_DNA.Development.json`
- `Providers/Blockchain/TestProjects/NextGenSoftware.OASIS.API.Providers.BaseOASIS.IntegrationTests/OASIS_DNA.Development.json`
- `Providers/Blockchain/TestProjects/NextGenSoftware.OASIS.API.Providers.BaseOASIS.TestHarness/OASIS_DNA.Development.json`
- `Providers/Blockchain/TestProjects/NextGenSoftware.OASIS.API.Providers.COSMOSOASIS.TestHarness/OASIS_DNA.json`
- `Providers/Blockchain/TestProjects/NextGenSoftware.OASIS.API.Providers.EOSIOOASIS.TestHarness/OASIS_DNA.json`
- `Providers/Blockchain/TestProjects/NextGenSoftware.OASIS.API.Providers.EthereumOASIS.TestHarness/OASIS_DNA.Development.json`
- `Providers/Blockchain/TestProjects/NextGenSoftware.OASIS.API.Providers.RadixOASIS.TestHarness/OASIS_DNA.json`
- `Providers/Blockchain/TestProjects/NextGenSoftware.OASIS.API.Providers.SOLANAOASIS.TestHarness/OASIS_DNA.json`
- `Providers/Network/NextGenSoftware.OASIS.API.Providers.PinataOASIS.TestHarness/OASIS_DNA.json`
- `Providers/Network/TestProjects/NextGenSoftware.OASIS.API.Providers.ActivityPubOASIS.IntegrationTests/OASIS_DNA.Development.json`
- `Providers/Network/TestProjects/NextGenSoftware.OASIS.API.Providers.ActivityPubOASIS.TestHarness/OASIS_DNA.Development.json`
- `Providers/Network/TestProjects/NextGenSoftware.OASIS.API.Providers.IPFSOASIS.TestHarness/OASIS_DNA.json`
- `Providers/Network/TestProjects/NextGenSoftware.OASIS.API.Providers.SOLIDOASIS.IntegrationTests/OASIS_DNA.Development.json`
- `Providers/Network/TestProjects/NextGenSoftware.OASIS.API.Providers.SOLIDOASIS.TestHarness/OASIS_DNA.Development.json`
- `Providers/Network/TestProjects/NextGenSoftware.OASIS.API.Providers.TelegramOASIS.TestHarness/OASIS_DNA.json`
- `Providers/Storage/TestProjects/NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS.TestHarness/OASIS_DNA.json`

## GATED-RELEASE-RAILWAY-CREDENTIALS-2026-11-20

Status: blocked, 20 November 2026. The login hotfix is on `master` (d62d28e9, master CI green, run 44672495323) but the `Gated Railway release` run 44675640513 failed in its `staging` job with `ValueError: Missing environment-scoped Railway credential`. Production was skipped. Nothing was deployed by this workflow.

Reason: `Scripts/railway_release_gate.py` needs a Railway project token scoped to the target environment, read from the secret `RAILWAY_TOKEN` of each GitHub environment. Agents cannot create it (`projectTokenCreate` returns Not Authorized) and credentials must never be copied into chat or files.

Owner steps:
1. Railway, project OASIS, Settings, Tokens: create a project token for the **staging** environment.
2. GitHub, NextGenSoftwareUK/OASIS, Settings, Environments, `oasis-staging-gated`, Environment secrets: add `RAILWAY_TOKEN` with that token.
3. Create a project token for the **production** environment and add it as `RAILWAY_TOKEN` in `oasis-production-gated`; the production job also reads `RAILWAY_STAGING_TOKEN` (add the staging token there as well).
4. Re-run the failed `Gated Railway release` run (or dispatch it from master with the full SHA), then press Review deployments for `oasis-staging-gated` and later `oasis-production-gated` (reviewer dellams).

Also seen in that run's log: `digest-mismatch: error` during staging preflight; the owning session should check it after the credential is in place.

Links: https://github.com/NextGenSoftwareUK/OASIS/actions/runs/44675640513

---

## Part G — WEB6 model catalogue (22 November 2026)

### G1. Estimated prices in the catalogue (now v13)

**Status:** reviewed by the WEB6 session on 25 November 2026 on your "whatever you recommend"; nothing is needed from you. Catalogue v10/v11 correct the two prices that differed from the providers' published lists.

**Corrected in v10 and v11**
- ElevenLabs `eleven_multilingual_v2`: $0.30 -> $0.08 per 1,000 characters (elevenlabs.io/pricing/api: same dollar price on every plan). WEB6 was charging nearly four times cost.
- Pika: the old integration called an endpoint and 3s duration Pika no longer offers. v11 moves it to Pika's current media API (Pika 2.5, 720p, 5 seconds, `pika-2.5:720p:5s`) at the listed $0.04 per second = $0.20. Untested live until a `PIKA_API_KEY` is configured.

- v12, API shapes checked against the providers' current docs: Runway `gen3a_turbo` is no longer offered and the request used the wrong field (`textPrompt`) and no `ratio`; WEB6 now uses `gen4_turbo` for image-to-video ($0.25 per 5s, unchanged) and `gen4.5` on `text_to_video` for text-only prompts ($0.12/s = $0.60 per 5s). Luma requests now name `ray-2` at 720p, 5s ($0.40 still an estimate: Luma prices in credits only). AssemblyAI `nano` and `speech_model` are gone; WEB6 now sends `speech_models: [assemblyai-stt-3-7]` at the published $0.21 per hour. Stability, ElevenLabs and Deepgram requests match their docs; Kling's docs could not be read.

- v13 (29 November 2026): Kling's old v1 `text2video` API and `kling-v1-5` are gone. WEB6 now calls the current API (`api-singapore.klingai.com` omni-video, Kling 4.0 Flash, 720p, 5 seconds, `kling-4.0-flash:720p:5s`) at 3 units = $0.47. Kling now sells only prepaid unit packages, from $500 for 3,250 units (about $0.154 a unit). Untested live until a Kling key is configured.

**Match published list prices:** StabilityAI stable-image-core $0.03 (3 credits), OpenAI gpt-image-1 1024x1024 medium $0.042, Runway gen4_turbo 5s $0.25 (5 credits per second at $0.01), AssemblyAI assemblyai-stt-3-7 $0.21 per hour, Deepgram nova-3 $0.0043 per minute, Writer palmyra-x-004 $5/$12 per million tokens.

**No public price to check against, kept as estimates:** Luma (prices only in credits, with no dollar rate published), Reka Core $2/$2 (prices only in the logged-in developer console), Meta Llama API Maverick $0.27/$0.85 (the old Llama API page now redirects to a different Meta product), NVIDIA NIM llama-3.3-70b $0.40/$0.40 (no price on the model page), AI71 Falcon 180B $0.50/$0.50 and JAIS 30B $1/$1 (no public price). These cost nothing until a key for the provider is configured; check them against your invoice when one is.

### G2. OpenRouter billing from reported cost

**Status:** decided and implemented 25 November 2026 (you said "whatever you recommend"). Nothing more is needed from you.

What changed: every OpenRouter call now sends the catalogue rate as `max_price`, so OpenRouter never routes to an upstream dearer than the price the request reserved for, and asks for `usage.cost`. The receipt bills the cost OpenRouter reports for that call (`CostSource = openrouter-reported-cost`). A missing cost, or one above the cap, is refused for reconciliation; it is never repriced from the catalogue. Other providers keep the contracted catalogue rate. Effect: WEB6 can no longer bill an OpenRouter call below cost, and price drops are passed on. A model whose upstream price rose above the catalogue rate fails at OpenRouter until the next re-import, which the weekly drift workflow flags.

Still not enabled: router models such as `openrouter/auto` and per-request fees, because the hold is still sized from a fixed catalogue rate.

### G3. Security advisories in shared packages

**Status:** resolved, agent-owned, 25 November 2026. AutoMapper is fixed on `Development` (provider projects no longer reference it; ONODE WebAPI uses 16.3.0). `dotnet list package --vulnerable --include-transitive` on a clean `Development` checkout reports no vulnerable packages for WEB6 WebAPI or ONODE WebAPI, so the `Microsoft.AspNetCore.WebUtilities` advisory no longer applies. Nothing is needed from you.

---

## Part G — Messaging, Edge nearby sync, HerzApp and Our World (added 2026-11-19)

### G1. Messaging branches

- **Status (2026-11-23)** Done. `work/oasis-messaging` is merged into Development in OASIS, OASIS-API-Core and STAR ODK, with gitlinks and `Docker/oasis-dependency-versions.env` repinned.

### G3. Let npm publish the messaging packages

- **Status (2026-11-29)** Open. All messaging branches are merged to `main`. `web4-api` CI tests pass, but npm refused `@oasisomniverse/web4-api@2.1.0` with E404: trusted publishing is not set up for the package (npm still has 2.0.17).
- **David action** On npmjs.com: `@oasisomniverse/web4-api` → Settings → Trusted publishing → GitHub Actions, repository `NextGenSoftwareUK/OASIS-API-Javascipt-Package-WEB4`, workflow `publish.yml`. Then re-run the failed publish run. After that publish the six UI libraries at 1.3.0 (they depend on `>=2.1.0`; they have no publish workflow, so `npm publish --access public` with your 2FA).
- **Reason** Needs your npm account.
- **Context** [Messaging component](../../Devs/OASIS_MESSAGING_COMPONENT.md).

### G4. Our World Unity package and HerzApp wiring

- **Status (2026-12-08)** Open, narrowed. `Edge.NearbySync` and `Edge.Messaging` are in the Unity package build (`Scripts/build_edge_unity_package.ps1`) with the `OASISEdgeUnityMessaging` component, so nothing more is needed from you for packaging: they ship with the next real global release (about 2 hours; no separate dry run). Our World mounts the component once that release refreshes its vendored package (`Our-World/Packages/com.nextgensoftware.oasis.edge`, still the older build). HerzApp still has no repository; the integration is documented (HerzID login, then `OASISChatWidget`).
- **David action** Tell us where HerzApp lives (a new `NextGenSoftwareUK/HerzApp` repository, or an existing one) so the wiring can be added. Nothing else is needed for G4.
- **Reason** Needs your decision on the HerzApp repository.

### G2. Physical-device Bluetooth and mesh acceptance

- **Status (2026-12-08)** Open and ready for you. The Android and iOS GATT ports exist (`Edge.NearbySync.Ble`) and compile in CI (`edge-nearby-ble-compile.yml`, macOS runner with the .NET Android and iOS workloads). The shared stack is verified only with an in-memory radio and real TCP sockets; radio behaviour, MTU negotiation and background limits still need real phones. Also check that Unity's runtime on Android and iOS provides AES-GCM for encrypted messages.
- **David action** Provide two Android phones (and one iPhone for cross-platform) for a test: send a message with Wi-Fi/mobile data off, relay through a third phone, then reconnect and confirm it converges on the server with no duplicate.
- **Reason** Radios, MTU negotiation and background restrictions cannot be proven in software.
- **Context** [Edge offline messaging](../../Devs/EDGE_OFFLINE_MESSAGING.md).

### G5. OChat store accounts and signing

- **Status (2026-12-08)** Open. OChat (private repo `NextGenSoftwareUK/OChat`, `Development` for work, `main` for release) is the OASIS messenger: one web codebase that ships as a PWA, iOS and Android apps (Capacitor) and Windows, macOS and Linux apps (Tauri). CI builds every target unsigned. Engineering needs nothing else from you to build or test it.
- **David action** To publish it to the stores: an Apple Developer Program account (iOS App Store and macOS notarisation), a Google Play Console account (Android), and a Microsoft Partner Center account or Windows code-signing certificate (Windows). Then add the signing keys as OChat repository secrets (we will name them when you are ready). Push to a closed app also needs Firebase (FCM) and the APNs key from the Apple account.
- **Reason** Needs your paid accounts and identity verification.
- **Context** [Messaging ledger item 7](../MESSAGING_REMAINING_WORK.md).

### G6. Switch on push for a closed app (OChat and any messaging client)

- **Status (2026-12-09)** Open. The WEB4 code is in (`api/messaging/push-subscriptions`, PR to Development) and OChat subscribes with it, but push stays off until the live DNA has a VAPID key pair. It is off in every committed copy of the DNA.
- **David action** 1) Generate a pair on any machine: `npx web-push generate-vapid-keys` (prints a public and a private key). 2) In the Railway WEB4 variable `OASIS_DNA_JSON`, inside the `OASIS` object, set `MessagingPush`: `Enabled` true, `VapidSubject` `mailto:<an address you read>`, `VapidPublicKey` the public key, `VapidPrivateKey` the private key. 3) Redeploy WEB4. Keep the private key out of Git and chat; if you would rather not edit the variable by hand, tell the Tech Lead and a hidden-input script will do it.
- **Reason** The private key signs every push, so only you should hold it. Changing it later invalidates existing browser subscriptions (people re-subscribe the next time they open OChat).
- **Context** [Messaging ledger item 7](../MESSAGING_REMAINING_WORK.md). Native iOS and Android push (FCM and APNs, `platform: fcm|apns` on the same routes) still waits on the accounts in G5.

### G7. GitHub Actions billing (all CI is blocked)
- Still blocking 24 Dec 2026 (Atlas, Claude): OPORTAL-JS drafts 21 and 22 and STAR-ODK draft 61 have jobs refused with the same billing message, so those checks cannot run.
- Status 13 Dec 2026: every OChat, STARNET and other private-repo job fails before its first step with "recent account payments have failed or your spending limit needs to be increased".
- Steps: GitHub, Settings, Billing and plans: fix the failed payment or raise the Actions spending limit.
- Why: no CI result (including the OChat Android, iOS and desktop builds and the BLE compile job) can be trusted until jobs run.

### G8. Dev test avatar for the STARNET /messaging browser check
- Status 13 Dec 2026: no seed or fixture file in STARNET or OASIS holds a dev WEB4 test login, and creating an account needs your yes.
- Steps: either say "yes, create a test avatar on dev WEB4" in the OChat/STARNET session, or put a test username and password in a place the session can read (not in Git).
- Why: STARNET PR 1 (head 5669b155) is verified by build and 8 Jest tests only; the real-browser check of the page, safety numbers and push needs a signed-in avatar.

## Google Maps and HERE API keys for the map providers

- Open 2026-11-22. GoogleMapsOASIS and HEREMapsOASIS now call the real vendor APIs. They are verified against recorded vendor responses in `map-platforms-unit-tests.yml`, but not yet live.
- Google: in a Google Cloud project with billing, enable the Routes API, Places API (New) and Geocoding API, create one API key restricted to those three APIs, and store it privately as `OASIS_GOOGLE_ROUTES_API_KEY` wherever the providers run (Railway WEB4 service variables, and the GitHub Actions secret for the live routing test). [Routes API](https://developers.google.com/maps/documentation/routes/compute_route_directions) · [Places Text Search (New)](https://developers.google.com/maps/documentation/places/web-service/text-search) · [Geocoding API](https://developers.google.com/maps/documentation/geocoding/requests-geocoding)
- HERE: in the HERE platform portal, create an API key for an app with Routing v8 and Geocoding & Search v1, and store it privately as `OASIS_HERE_ROUTING_API_KEY` in the same places. [Routing v8](https://docs.here.com/routing/docs/routing-v8-get-started) · [Discover](https://docs.here.com/geocoding-and-search/docs/code-discover-place)
- MapLibre needs no key. It defaults to the public OSRM demo and Nominatim servers, which are limited to one request per second and not for production. For production volume, decide whether to self-host OSRM and Nominatim and pass their URLs.
- Never put the keys in Git or chat. Engineering runs the opt-in live tests once the keys exist.

## Hosted InfluxDB and Weaviate read-only CQL sources

- Open 2026-11-24. WEB4 now registers both sources (`CqlInfluxDbReadSourceRegistration`, `CqlWeaviateReadSourceRegistration`). With the settings below unset they stay off. Their hosted tests (`InfluxDbHostedCqlNativeTests`, `WeaviateHostedCqlNativeTests`) compile but cannot run until a hosted teaching source exists. None of these names exist yet on Railway dev or in GitHub secrets.
- InfluxDB (for example InfluxDB Cloud): create an organization and a bucket, a token with read-only access to that bucket, and seed it with the three public teaching records plus one deleted record. Set, on the Railway WEB4 service (dev first) and as GitHub Actions secrets for the hosted test:
  - `CQL_INFLUXDB_QUERY_ORIGIN` (the HTTPS origin only, for example `https://eu-central-1-1.aws.cloud2.influxdata.com/`)
  - `CQL_INFLUXDB_QUERY_ORGANIZATION`
  - `CQL_INFLUXDB_QUERY_BUCKET`
  - `CQL_INFLUXDB_QUERY_READER_TOKEN` (read-only token)
  - `CQL_INFLUXDB_QUERY_PROBE_ID` (the ID of the first live teaching record)
- Weaviate (for example Weaviate Cloud): create a cluster with an `OasisHolon` collection and a read-only API key, seeded the same way. Set `CQL_WEAVIATE_QUERY_ORIGIN`, `CQL_WEAVIATE_QUERY_READER_API_KEY` and `CQL_WEAVIATE_QUERY_PROBE_ID` in the same places.
- The hosted tests also read a small JSON manifest of the seeded IDs, from `COSMIC_INFLUXDB_HOSTED_CQL_SOURCE` and `COSMIC_WEAVIATE_HOSTED_CQL_SOURCE`. Engineering writes that manifest once the sources exist.
- Never put the tokens in Git or chat.

- 2026-12-13 — Mira (GPT): hosted Weaviate acceptance requires the dedicated read-only source and manifest above. Isolated native and Mongo federation have separate real-engine CI jobs.

## Promote the cleaned WEB4 sandbox page to the public site

- Open 2026-11-25. The public sandbox at https://web4.oasisomniverse.one/web4-sandbox.html still shows 49 "local demo" steps that tell visitors to run `pwsh -File Scripts/TestHosts/*.ps1` from `C:/Source/OASIS-cosmic`. Visitors cannot run those, and PowerShell is no longer used. Every provider those steps mention now runs live in the hosted CQL Playground.
- Fixed on the Web4Site branch `work/cosmic-cql` in commit 6930aff. The same branch now also has f301621: 'Prepare my sample records' gives the built-in MongoDB, SQLite and Neo4j presets real rows for a new demo visitor (they returned zero rows before), verified against the live dev API. And 3099bf0: the 47 'Open local query' links that point at 127.0.0.1 are hidden for public visitors (they still show when the page is opened locally), and changed scripts get new cache-busting versions. Only the launcher command lines were removed: provider descriptions, the C# walkthrough links and the page anchors are kept, and the site's tests pass (two test files need Node 21+ for `JSON.rawJSON`; this laptop has Node 18).
- What David needs to do: approve promoting `work/cosmic-cql` to the public site (Web4Site `main`). That branch is 343 commits ahead of `main` (and `main` has 1 commit the branch lacks), so promoting it ships all the CQL playground work since mid-November, so review the Vercel preview of `work/cosmic-cql` before approving.
- What it unblocks: the public sandbox page stops showing internal instructions.

## Stop docs-only pushes from redeploying WEB4-WEB10 (Railway Watch Paths)

- **DONE** (set 26 Nov 2026): Watch Paths `["**","!Docs/**","!**/*.md","!.github/**"]` on the WEB services. Nothing more needed.
- Open 2026-11-25. Every push to `Development` rebuilds the dev WEB4-WEB10 services, even when only docs change. The new WORK-CLAIMS rule makes every session push `claim:` commits to Development: 11 of about 22 commits in the last two hours were docs-only claims, and 7 WEB4 dev deploys were queued at once. The sandbox keeps restarting, live checks can't find a stable window, and builds pile up.
- What David needs to do: in the Railway dashboard, for each dev service WEB4-WEB10 (Settings, then Build, then Watch Paths), add patterns so changes that touch only docs never deploy, for example `**` plus the exclusions `!Docs/**`, `!**/*.md` and `!.github/**`. The same setting can be applied to production too.
- Why David: this changes Railway service settings, which agents must not change on their own.
- What it unblocks: claims, status and doc updates stop restarting the live sandbox; real code changes still deploy as before.

## GitHub Actions has stalled: 100+ runs queued, one running

- Open 2026-11-25 (about 02:50 UTC). In the OASIS repo, 100+ workflow runs are queued and only one is running: 61 queued from Development pushes, plus every session's branches. CI jobs queued an hour ago have not started. The organisation is on GitHub's Free plan, so the private-repo Actions minutes are probably used up or a spending limit has been hit. Agents cannot check this: it needs the org admin billing scope.
- What David needs to do: open GitHub, NextGenSoftwareUK organisation, Settings, then Billing and plans (Actions usage and spending limit). Either raise the spending limit or upgrade the plan, or decide that sessions must run less CI. Optionally, cancel the stale queued Development runs so the newest ones run first.
- Why David: billing and plan changes are his decision.
- What it unblocks: every session's CI checks (COSMIC ORM rows, HyperDrive providers, the CQL sandbox fixes). Right now no verified batch can reach Development.
## Cloud session `cloud-hyperdrive-A` cannot push to GitHub (2026-11-25)

- Context: the HyperDrive provider loop must push claims to Development and run CI. In this cloud session both `git push` and the GitHub MCP write calls return 403 ("Resource not accessible by integration"). Reads work.
- Steps: connect or reconnect GitHub at https://claude.ai/connect-github, and install the Claude GitHub App on NextGenSoftwareUK/OASIS (or ask an org owner): https://github.com/apps/claude/installations/select_target. Then start a new session with the repo selected.
- Reason: without push there are no claims and no CI runs, so no provider can be marked done.
- Status: DONE 2026-11-25. GitHub reconnected; claim and this entry pushed to Development (b025d919).

## Hosted-only providers: accounts needed for native storage tests (cloud-hyperdrive-A, 2026-11-25)

- Context (corrected 2026-11-29): this list requests managed-service acceptance, not proof that every product lacks a local engine. Official local Fauna and Deno KV, the shipping FlyIO PostgreSQL adapter and the Aura compatibility constructor now have scoped native52/52 evidence; their managed-service gates remain separate. Nile now passes52/52native checks on its official local engine through the verified builtin-type/fresh-session Npgsql profile (sourceb16869c2; rollout tracked separately). Netlify's explicit runtime path also passes52/52 on its unmodified official local server (CI46238679086); original API-prefix qualification and managed service gates remain distinct. Cloudflare D1 now has a scoped official local Miniflare/workerd52/52baseline (final coupled46241178097, SDK count0/cleanup true); managed API/authentication and populated legacy migration remain separate. Fastly KV now has a scoped 52/52 run on Fastly's official local runtime Viceroy 0.22.0 through the OASIS KV Compute service (Compute KV Store API; see FASTLY_KV_NATIVE_2026-11-30.md); the management-API path and the managed KV service remain separate. Each hosted test still needs a dedicated empty project/database that CI may fill and clear. Never reuse a production database. Put credentials in the secret store, never Git or chat.
- Steps, one account each (free tiers are enough):
  - Nile (thenile.dev): create a database `oasis-ci`, create a database user; secret `NILE_CI_CONNECTION_STRING`.
  - Cloudflare D1: create a D1 database `oasis-ci`; an API token with D1 edit on that account; secrets `CLOUDFLARE_ACCOUNT_ID`, `CLOUDFLARE_D1_DATABASE_ID`, `CLOUDFLARE_D1_TOKEN`. Track 4 (Mira (GPT), 2026-12-04): add a disposable application table with a single TEXT or INTEGER primary key and three sample rows. A read credential scoped to that database enables hosted import and virtual query verification. Status: awaiting managed fixture. [Official local CI receipt](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47474774137)
  - Cloudflare Workers KV (Mira (GPT), 2026-12-04): provide a disposable hosted namespace with three sample keys under an application prefix and make a Workers KV Storage Read credential available through protected CI settings. The hosted check needs account ID, namespace ID and the application key prefix. [Workers KV read permission](https://developers.cloudflare.com/api/resources/kv/subresources/namespaces/subresources/keys/methods/list/)
  - Netlify Blobs: create a site `oasis-ci`, a personal access token; secrets `NETLIFY_SITE_ID`, `NETLIFY_BLOBS_TOKEN`. Track 4 (Mira (GPT), 2026-12-04): provide a disposable site store and a sample prefix with one UTF-8 blob and one binary blob. Hosted signed-URL and optional uncached-runtime acceptance require approved site credentials in protected settings. [Netlify Blobs site stores](https://docs.netlify.com/build/data-and-storage/netlify-blobs/#getstore)
  - MotherDuck: create database `oasis_ci`, an access token; secret `MOTHERDUCK_CI_TOKEN`.
  - Cloudinary: create a product environment `oasis-ci`; secrets `CLOUDINARY_CLOUD_NAME`, `CLOUDINARY_API_KEY`, `CLOUDINARY_API_SECRET`.
  - Deno Deploy (KV): create a project `oasis-ci` with a KV database, an access token; secrets `DENO_DEPLOY_PROJECT`, `DENO_DEPLOY_TOKEN`.
  - Fly.io: create an app `oasis-ci` with the storage the FlyIOOASIS provider uses (Postgres/LiteFS per its README), a deploy token; secrets `FLY_CI_APP`, `FLY_CI_TOKEN`.
  - Neo4j Aura: create a free AuraDB instance `oasis-ci`; secrets `NEO4J_AURA_CI_URI`, `NEO4J_AURA_CI_USER`, `NEO4J_AURA_CI_PASSWORD`. (Neo4jOASIS itself already passes on a local Neo4j; Aura only adds the hosted path.)
  - LanceDB Cloud: embedded SDK52/52 plus persisted-key/derived-record proofs are accepted separately. For managed acceptance, create a dedicated empty project and API key, explicitly provision `oasis_records_v2` with non-null UTF8 `key`/`value`, and store `LANCEDB_CLOUD_URI`/`LANCEDB_CLOUD_API_KEY` in CI secrets. Keep legacy document tables intact; any retained-data migration requires a separately reviewed engineering plan. No credential is needed for the already accepted embedded checks. Track 4 (Mira (GPT), 2026-12-04): add a disposable application table with three rows and a unique UTF-8 `id`, and allow the CI credential to read that table. This enables managed native import and virtual mapping acceptance after the cloud reader is implemented. Status: awaiting managed project and scoped CI access. [LanceDB Enterprise connection guide](https://docs.lancedb.com/enterprise/quickstart)
  - Lens v2 (LensV2OASIS): a Lens profile on a test wallet and an access token from Lens auth; secrets `LENS_CI_PROFILE_ID`, `LENS_CI_ACCESS_TOKEN`. Not verified: the Lens v2 API may have been replaced by Lens Chain (LensOASIS already reads Lens Chain 232 publicly); if so, retire LensV2OASIS instead.
  - BigQuery: a test project with an empty dataset `oasis_ci` and a service account limited to it; secrets `BIGQUERY_CI_PROJECT_ID`, `BIGQUERY_CI_DATASET`, `BIGQUERY_CI_SERVICE_ACCOUNT_JSON`.
  - Databricks: a workspace, a SQL warehouse and an empty schema; secrets `DATABRICKS_CI_WORKSPACE_URL`, `DATABRICKS_CI_TOKEN`, `DATABRICKS_CI_WAREHOUSE_ID`.
  - Redshift: an empty test database (Serverless is enough); secret `REDSHIFT_CI_CONNECTION_STRING`.
  - Snowflake: a trial account, an empty database/schema and a role limited to it; secret `SNOWFLAKE_CI_CONNECTION_STRING`.
  - Xata: an empty test database; secrets `XATA_CI_WORKSPACE_URL`, `XATA_CI_API_KEY`.
  - Fastly KV: an empty KV store used only by CI (not the teaching store); secrets `FASTLY_CI_API_TOKEN`, `FASTLY_CI_KV_STORE_ID`.
  - Tigris: an empty bucket `oasis-ci` and a key limited to it; secrets `TIGRIS_CI_ACCESS_KEY`, `TIGRIS_CI_SECRET_KEY`, `TIGRIS_CI_BUCKET`. Track 4 (Mira (GPT), 2026-12-04): add a disposable application prefix with a JSON object and a text object, then make read-only bucket access available to CI. Status: awaiting managed fixture. [S3 protocol CI receipt](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47474441674)
  - Algolia: an empty test application (not the teaching index) and an admin-scoped API key; secrets `ALGOLIA_CI_APP_ID`, `ALGOLIA_CI_API_KEY`.
  - Story Protocol: an API key; secret `STORY_CI_API_KEY`. Not verified: it is an IP-asset registry API and may not be a record store at all, in which case it will be classified rather than tested.
- Decision needed, services that appear to be discontinued: Fauna (FaunaDB shut down in 2025), Vercel KV (sunset; existing stores moved to Upstash, which UpstashOASIS already covers) and Polybase (testnet no longer reachable; please confirm). Options: (a) mark FaunaOASIS, VercelKVOASIS and PolybaseOASIS as retired and remove them from the provider matrix, or (b) keep them as historical code with no test target. Engineering's recommendation is (a).
- Reason: these accounts are needed for the listed managed-service acceptance, not for already accepted local/adapter proofs. Credentials alone do not close missing record contracts, social capability mismatches or unqualified hosted semantics. Preserve the decisions below; do not rerun accepted native suites merely to update this list.
- Status: OPEN 2026-11-25. Claims marked BLOCKED in WORK-CLAIMS.md.

## Live CQL sandbox: demo databases and indexer keys (cloud-cql-C, 2026-11-25)

- Context: about 40 self-hostable database providers already have CQL adapters with local or CI proof, for example Redis, Valkey, KeyDB, Dragonfly, Garnet, PostgreSQL, TimescaleDB, CockroachDB, SQL Server, Cassandra, ScyllaDB, Elasticsearch, OpenSearch, Solr, Meilisearch, Typesense, Qdrant, Weaviate, Milvus, Chroma, CouchDB, Couchbase, ArangoDB, SurrealDB, RavenDB, InfluxDB and Memcached. They are not live in the dev sandbox only because Development WEB4 has no running instance of them to read. The public chains are mostly done, and the remaining keyless public sources are being added by the cloud sessions (Rootstock, Story, Lens, QuestDB on 25 Nov).
- Decision needed: may the CQL sessions add small demo database services to the Railway **development** environment only (one service per provider, using Railway's own templates where they exist, for example Redis and PostgreSQL), seeded with the same three public teaching records each provider already uses in CI?
  - If yes: create a project token scoped to the development environment and store it as the GitHub Actions secret `RAILWAY_DEV_DEMO_TOKEN`, not in Git or chat. The sessions then add each service, seed it, set its `CQL_*` variable and verify that its presets return 3 and 2 records.
  - If no: these providers stay CI-verified only and are not shown live.
  - Nothing has been created or changed yet. This entry only asks for approval.
  - Cost: yes, this adds Railway cost. Railway bills usage around the clock, even for idle services. Published rates checked 25 Nov 2026 ([railway.com/pricing](https://railway.com/pricing), [docs](https://docs.railway.com/reference/pricing/plans)): RAM $10 per GB-month, CPU $20 per vCPU-month, volume storage $0.15 per GB-month, egress $0.05 per GB. Memory held while idle is most of the cost. These estimates are for an idle demo with three records each, not measured:

    | Group | Providers | Idle memory each | Rough cost each |
    | --- | --- | --- | --- |
    | Light | Redis, Valkey, KeyDB, Dragonfly, Garnet, Memcached, PostgreSQL, TimescaleDB, CouchDB, Meilisearch, Typesense, Qdrant, Chroma, SurrealDB, PocketBase, InfluxDB | 50-200 MB | about $1-3 a month |
    | Medium | ArangoDB, RavenDB, CockroachDB, SQL Server | 300-800 MB | about $4-9 a month |
    | Heavy (JVM or multi-process) | Cassandra, ScyllaDB, Elasticsearch, OpenSearch, Solr, Couchbase, Milvus | 1-2 GB | about $11-25 a month |

    All of them together: roughly $150-300 a month, most of it from the heavy group. The light group alone: roughly $25-50 a month.
  - Ways to keep it small:
    1. Recommended first batch: only the light group (16 services, about $25-50 a month). It covers most of the list.
    2. Railway's serverless (sleep when idle) setting cuts idle cost a lot. The first query after a sleep waits while the database wakes, so the sandbox looks slow or briefly unavailable for that provider.
    3. Share one service where the adapter allows it, for example one PostgreSQL for the PostgreSQL, TimescaleDB and pgvector demos, as separate databases.
    4. Leave the heavy group CI-verified only. They already pass in CI.
- Keyed indexer APIs (free tiers are enough, read-only): Alchemy, QuickNode, Ankr, Covalent (GoldRush), Moralis, Dune, Zapper, Tenderly, Goldsky and Nansen. Each needs one read-only key. Save each key on the Railway development WEB4 service as `CQL_<PROVIDER>_PUBLIC_READER_KEY`, for example `CQL_ALCHEMY_PUBLIC_READER_KEY`. These are lower priority than the demo databases.
- GOMap routing origin: WEB4 deliberately refuses the public OSRM demo servers (`router.project-osrm.org`, `routing.openstreetmap.de`), because their usage policies forbid this use. Choose one option: (a) a small OSRM container on Railway development with the Berlin extract (fits the same demo-database approval above), or (b) a hosted routing API account. Then set `CQL_GOMAP_ROUTE_QUERY_SOURCE_ORIGIN` and `CQL_GOMAP_ROUTE_QUERY_SOURCE_OWNER`.
- Retirement decision (same question as Fauna, Vercel KV and Polybase above). Checked from the cloud session on 25 Nov 2026, one read-only attempt each, no retries:
  - **Loom / Basechain** (BasechainOASIS, LoomOASIS use `https://basechain-mainnet.dappchains.com`): both `basechain-mainnet.dappchains.com` and `basechain.dappchains.com` were unreachable. The network proxy could not open a connection to either; it reports the host down or the name missing from public DNS. A web search found no official shutdown notice. Loom's last published update ([Q3 2024](https://medium.com/loom-network/loom-network-update-q3-2024-1367ef9458bd)) still described Basechain as live, and 2020 reporting covered Loom's pivot away from games ([Cointelegraph](https://cointelegraph.com/features/loom-network-responds-to-rumors-of-the-projects-demise)). So the public endpoint is gone, but no retirement has been announced.
  - **Polybase** (`https://testnet.polybase.xyz/v0`): the host answers, but with a TLS certificate for an unrelated site (`usertour.twig.bio`), so the domain no longer serves Polybase. No official notice was found.
  - **Fauna** (hosted FaunaDB shutdown announced in 2025) and **Vercel KV** (retired; stores moved to Upstash, which UpstashOASIS covers) match public announcements; not re-probed.
  - Recommendation: retire all five (BasechainOASIS, LoomOASIS, PolybaseOASIS, FaunaOASIS, VercelKVOASIS) from the provider matrix, keeping their code as historical, because none has a reachable service. Options: (a) retire as recommended, or (b) keep them listed and accept that they can never return live records.
  - **Decision (David, 29 Nov 2026): retire all five as recommended.** Done: `Scripts/Providers/update_provider_matrix.py` now has an explicit `RETIRED` list, so `PROVIDER_MATRIX.md` shows these five as `Retired` with the reason, never as pending work. Their code and `ProviderType` values are kept as historical, and no new work will be claimed for them.
- Reason: without these, the providers above cannot return real records in the live sandbox. Everything that needs no account is being done meanwhile.
- Status: OPEN 2026-11-25.

## ONODE Manager release, signing and alerts - 2026-11-25

Status: code work continues without these; only David can do them.

1. Code signing (optional; unsigned builds still ship). Add these GitHub Actions secrets to NextGenSoftwareUK/OASIS. `release-onode-manager.yml` signs automatically once they exist:
   - Windows: `WINDOWS_CERT_PFX_BASE64` (base64 of the .pfx) and `WINDOWS_CERT_PASSWORD`.
   - macOS: `MACOS_CERT_P12_BASE64`, `MACOS_CERT_PASSWORD`, `MACOS_SIGN_APP_IDENTITY`, `MACOS_SIGN_INSTALL_IDENTITY`, `APPLE_ID`, `APPLE_TEAM_ID`, `APPLE_APP_PASSWORD` (app-specific password).
2. First public ONODE Manager release. Run Global OASIS Release with `optional_components` including `onode_manager` and `publish=true`. It takes about 2 hours and creates a public GitHub release. Until it runs, the ONODE Manager download links on the sites stay dead.
3. Dependabot: GitHub reports 669 alerts on the default branch (47 critical). Authorise the GitHub connector in Claude Code (`/mcp`) so a session can list and triage them.

## GitHub Actions queue stall blocks COSMIC row merges - 2026-11-25 (cloud-cosmic-B)

- Context: the COSMIC native qualification runs for O18 local view ([45519967748](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/45519967748), queued since 00:40 UTC), M24 defaults/computed values ([45524783092](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/45524783092), queued since 01:18) and O17 model diagnostics (branch `work/cloud-cosmic-o17`) have not started. Runners are occupied by full `OASIS CI/CD Pipeline` and `Subscription usage protocol` runs that every push to Development starts, including one-line claim commits; several have run for over an hour.
- All three rows pass their native MongoDB/SQLite/Neo4j journeys locally; they merge to Development as soon as their CI is green. Nothing is needed from you for the code.
- Decision for you (optional): either raise the account's concurrent-runner limit, or approve adding `paths-ignore: ["Docs/**"]` (or a concurrency group with cancel-in-progress) to `ci-cd.yml` and `subscription-usage-protocol.yml` so documentation-only claim commits stop queuing full pipelines. Agents will not change these deployment workflows without your go-ahead.
- Status: RESOLVED for these rows 2026-11-25 07:45 UTC: all four runs eventually ran and passed (O18 finished 02:20, M24 03:08, O17 03:15, M19 03:14; up to 1h40m queued) and were merged. The docs-only-push decision above remains open for you.

## Loom Basechain hosted teaching reads

- **Track 9 owner action (2026-12-06 UTC).** Supply a current HTTPS read-only Loom Basechain RPC and the known chain identity or authorize a dedicated hosted test node. The repository default `basechain-mainnet.dappchains.com` and the documented `basechain.dappchains.com/eth` did not resolve on the qualification host. The separately claimed CI fixture uses the official Loom image and remains on the isolated network. [Loom Basechain RPC documentation](https://loomx.io/developers/en/dapp-metrics-website-info.html). Sandy (GPT)

## HoloWebOASIS roster identity for WEB4 CQL

- Status (2026-12-06 UTC, Sandy (GPT)): open. The historical inventory lists a separate HoloWebOASIS row. The current Core enum and WEBAPI provider roster still contain that name. The provider tree has no HoloWebOASIS implementation or native source registration. HoloOASIS already has its own native sandbox receipt and its own row.
- Owner decision: identify the HoloWeb service and repository or deployment that this row is intended to cover, or approve a correction to the historical inventory. If HoloWeb was an internal name, give its intended mapping and a reference. This keeps the published count at 157/226 until a named provider has fresh end-to-end evidence or the roster is formally corrected.

## Galadriel devnet native state for WEB4 CQL

**Track 9 update, 12 December 2026.** The owner approved retirement and PR [554](https://github.com/NextGenSoftwareUK/OASIS/pull/554) removed GaladrielOASIS from Development. Its historical Track 9 slot still requires an approved archival chain source or an explicit change to the Track 9 roster. The endpoint request below records the earlier investigation. Sandy (GPT)

- Status (2026-12-06 UTC, Sandy (GPT)): open. The shipping `devnet.galadriel.com` name did not resolve. The [public thirdweb relay](https://thirdweb.com/galadriel-devnet) returned chain ID 696969, then returned native JSON-RPC errors for genesis, finalized block, and current height. Galadriel marks its [L1 contracts repository](https://github.com/galadriel-ai/contracts) deprecated.
- Owner decision: provide an approved Galadriel devnet RPC or a verifiable archival node and checkpoint for the original chain, or approve correcting the historical provider roster if the L1 is retired.

## Infura native WEB4 CQL access after the IPFS sunset

15 December 2026 UTC. The bounded ethers community route returned all three reviewed Ethereum headers in [native CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49488150180), and its [commit-only WEB4 image](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49490578539) built successfully. The dedicated credential request below covers stable authorized quota for hosted use. The retired IPFS scope still requires a roster decision. Sandy (GPT)

**Credential setup.** In the Infura dashboard, create a dedicated test project enabled for Ethereum mainnet reads. Store its project key and API secret as `CQL_INFURA_API_KEY` and `CQL_INFURA_API_SECRET` in protected OASIS GitHub Actions settings for the Track 9 workflow. Keep both values out of the ledger and workflow inputs. Sandy (GPT)

- Status (2026-12-06 UTC, Sandy (GPT)): open. The shipping unauthenticated Ethereum RPC returned HTTP 401 invalid project ID. The previous Infura IPFS hostnames did not resolve. MetaMask ended all Infura IPFS access on 15 August 2026. [Official sunset notice](https://support.metamask.com/develop/ipfs)
- Owner step: supply a dedicated read-only Infura Ethereum RPC project key through the protected CI and WEB4 development settings. This enables exact public Ethereum records over Infura’s own service; the retired IPFS surface needs a separate product decision if it remains in scope.
- 2026-12-13 — Mira (GPT) recorded HTTP 429 from Infura’s shared Ethereum project during the Track 4 merge check. For a dedicated quota, the Track 4 work branch accepts the same approved `CQL_INFURA_API_KEY` and `CQL_INFURA_API_SECRET` in protected GitHub Actions settings. [Focused CI 49125462225](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49125462225) · [Infura throughput limits](https://docs.infura.io/how-to/avoid-rate-limiting/) The isolated follow-up also returned HTTP 429 after backoff. [Focused CI 49127510415](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49127510415)

- 2026-12-14 UTC — The documented ethers community profile returned the three exact public Ethereum headers in a bounded diagnostic. [The sandbox candidate](https://github.com/NextGenSoftwareUK/OASIS/commit/6d3c5302d717dadc3f8d574215364c48db085c50) corrects two swapped checkpoint hashes. The candidate still needs an owned browser receipt. The dedicated-project action remains open for a supported request allocation. Sandy (GPT)

## Orion Protocol market-data endpoint for WEB4 CQL

**December 12 refresh.** The configured info route still returned HTTP 521. The archived public order-book endpoint timed out. Orion marks the legacy repositories archived, and Lumia’s current product page describes its successor without publishing an exact compatible market-data route. The outstanding step is the maintained endpoint and approved teaching pairs, or a roster decision. Sandy (GPT) [Orion archive](https://github.com/orionprotocol) and [Lumia Stream](https://lumia.org/products/lumia-stream).

- Status (2026-12-06 UTC, Sandy (GPT)): open. The configured trade.orionprotocol.io info route returned HTTP 521. The successor endpoint published by the Orion SDK timed out on four bounded Ethereum mainnet order-book reads. [Official Lumia Stream SDK](https://github.com/orionprotocol/sdk/tree/9e3689bd1b7fafd57310475654bff49d35d92083)
- Owner step: identify a working authorized Orion/Lumia Stream native market-data endpoint and three approved public teaching pairs, or approve a roster correction if the original provider product has been retired.

- 2026-12-14 UTC — Track 4 verified the exact historical Orion Ethereum Exchange settlement receipt, ABI values and scoped projection in [CI 49085481967](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49085481967). These finalized settlement records provide a verified native source for import. The hosted market-data path still needs the maintained endpoint and teaching pairs above for the existing Track 9 scope. Sandy (GPT)

## Onion native import hosted Tor listener

- 2026-12-13 — For hosted WEB4 use, approve a host-owned loopback Tor SOCKS listener and a disposable v3 Onion storage fixture. Configure `OASIS_ONION_IMPORT_SOCKS_PORT` if the listener uses a port other than 9050. Keep fixture access tokens and encryption keys in protected settings. Track 4 owned Tor and OrbitDB CI already passed. — Mira (GPT) [CI 49089324634](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49089324634) [Tor Onion services](https://community.torproject.org/onion-services/setup/)

## Ankr native WEB4 CQL access

- 2026-12-13 — Mira (GPT) verified that the public Celo RPC serves chain ID, genesis and finalized blocks and passed Track 4 [CI 49092038897](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49092038897). The keyed Ethereum teaching contract remains a separate owner action. [Ankr supported chains](https://www.ankr.com/docs/rpc-service/chains/chains-list/c-i/)


- 2026-12-14 — The keyless Ankr Celo source passed native API, the original-owner browser, replicas, visible routing and exact browser SQL in owned CI. The keyed Ethereum teaching scope remains open. [Ankr Celo browser CI 49209431322](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49209431322). Sandy (GPT)

**Credential setup.** In Ankr RPC, sign in to a dedicated test project, select the approved network, generate its API key, and save the key as the protected OASIS GitHub Actions secret `ANKR_API_KEY`. Include the network and an approved deployed teaching contract address in the handoff. The public-plan transition requires sign-in for the Ethereum and other common EVM networks checked here. Sandy (GPT) [Ankr public-tier changes](https://www.ankr.com/docs/changelog/public-tier-chains-2026-08-31/).

**Owner action for David.** Supply an authorized, read-only Ankr RPC project as a CI secret for the keyed Ethereum teaching scope. On 2026-12-06 UTC, the public Ethereum, Polygon, BNB Chain, Base, Arbitrum, Optimism, and Avalanche Ankr URLs all returned JSON-RPC `-32000` requiring an API key. The officially documented demo access is scoped to interactive API reference requests. The first-party Celo scope has a separate owned browser qualification. — Sandy (GPT)

Sources: [Ankr API reference](https://www.ankr.com/docs/api-reference/) and [Ankr public plan documentation](https://www.ankr.com/docs/rpc-service/getting-started/basics-public/).

## Nile restricted database credentials for WEB4 CQL

**Hosted WEB4 settings.** Supply the scoped ADO.NET connection string as protected `CQL_NILE_QUERY_CONNECTION_STRING`. Its signed teaching catalogue must match `CQL_NILE_QUERY_HOST`, `CQL_NILE_QUERY_DATABASE`, `CQL_NILE_QUERY_PROBE_ID` and the Nile entry in `CQL_PUBLIC_READ_CATALOGUES_JSON`. The WEB4 reader checks TLS with VerifyFull and requires the native database to confirm SELECT access, deny write grants and return the exact public probe. The [local image](https://thenile.cc/docs/getting-started/postgres_docker) documents only one bootstrap user. The supported [managed credential route](https://www.thenile.dev/blog/announcing-nile-apis) requires an approved workspace. Sandy (GPT)

**Credential setup.** In the approved Nile workspace, select the teaching database and provision a separate credential that can read the teaching relation and cannot write to it. Save its certificate-verified PostgreSQL connection string as the protected OASIS GitHub Actions secret `NILE_CI_CONNECTION_STRING`. The local container exposes one configurable bootstrap user. Nile’s PostgreSQL compatibility table lists CREATE ROLE and CREATE USER as unsupported SQL operations. Sandy (GPT) [Nile local container configuration](https://thenile.cc/docs/getting-started/postgres_docker) · [Nile PostgreSQL compatibility](https://thenile.cc/docs/postgres/postgres-compatibility).

**Owner action for David.** Provide an owned Nile workspace or a credential-provisioning route that can create a reader for the sandbox catalogue without giving the API the database owner credential. CI run [47616354541](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47616354541) started the pinned first-party testing engine and created the teaching relations. The native server rejected `CREATE ROLE` with SQLSTATE `0A000`. Nile documents credential provisioning through its console and management API. The local fixture currently exposes only its bootstrap credential. Sandy (GPT)

Sources: [Nile PostgreSQL compatibility reference](https://thenile.cc/docs/postgres/postgres-compatibility) and [Nile management API](https://www.thenile.dev/blog/announcing-nile-apis).

## HostedOASISSync identity in the historical WEB4 CQL roster

**Owner action for David.** Confirm whether this row should represent an authenticated ONET HyperDrive sync host over an owned backing provider, or identify its intended separately registered CQL source. The `HostedOASISSync` enum exists. The implementation found in ONODE is `ONETHyperDriveSyncHostedService`, a composition host that requires its default store to implement `IHostedHyperDriveSyncStore` and durable peer bindings. No separately registered provider with the roster name was found. Sandy (GPT)

## Retired OpenZeppelin Defender in the historical WEB4 CQL roster

**Owner action for David.** Decide whether this row should remain tied to the retired hosted Defender API or adopt a specified first-party self-hosted successor. OpenZeppelin retired hosted Defender on July 1, 2026. The shipping default `defender-api.openzeppelin.com` returned HTTP 403 for both the root and relayer route in the anonymous probe. Self-hosted Relayer and Monitor are supported successors with different capabilities and APIs. Sandy (GPT)

Source: [OpenZeppelin Defender sunset FAQ](https://www.openzeppelin.com/news/defender-sunset-faq).

## Cargo native NFT catalogue for WEB4 CQL

**December 12 refresh.** DNS still returned no result for `api2.cargo.build` and `docs.cargo.build`. A maintained Cargo endpoint and a teaching catalogue or roster decision remain necessary. Sandy (GPT)

**Owner action for David.** Identify a maintained Cargo API and authorized teaching catalogue, or decide the historical roster treatment. On 2026-12-06 UTC, `cargo.build`, `api2.cargo.build`, and `docs.cargo.build` all failed DNS resolution. The shipping Cargo request handlers depend on the first-party marketplace API for contract, showcase, and token records. No exact Cargo catalogue or maintained replacement contract was verified. Sandy (GPT)

## Legacy Niantic Lightship Maps identity for WEB4 CQL

**Owner action for David.** Decide whether to retain the unavailable legacy Maps scope or nominate a specific Niantic Spatial API and teaching project for this roster row. The shipping `NianticLightshipOASIS` implements the retired Maps provider and reports unavailability. Niantic Spatial migrated Lightship VPS projects to Scaniverse. Its new VPS and SDK capabilities need a recognized project and are distinct from the former Maps endpoints. Sandy (GPT)

Source: [Niantic Spatial Lightship migration guide](https://ardk-documentation.nianticspatial.com/docs/nsdk/migration_guide/index.html).

## Authorized Mapbox teaching styles for WEB4 CQL

- 2026-12-13 — Mira (GPT) added the exported style-file profile. The hosted native catalogue still requires the approved Mapbox credential in this action. [Mapbox style layers](https://docs.mapbox.com/style-spec/reference/layers/)

**Owner action for David.** Provide an approved Mapbox account token scoped to `styles:read` through protected CI settings for the teaching style check. The existing provider reads `OASIS_MAPBOX_ACCESS_TOKEN`. The official Streets v12, Light v11, and Outdoors v12 Styles API requests each returned HTTP 401 without authorization. Sandy (GPT)

Sources: [Mapbox access tokens](https://docs.mapbox.com/help/getting-started/access-tokens/) and [Mapbox style guides](https://docs.mapbox.com/map-styles/guides/).

## Authorized native analytics and Privy teaching access for WEB4 CQL

**Credential setup.** Save the approved credentials in the OASIS repository’s protected Actions secrets. Use `MORALIS_API_KEY` for Data API and Streams if the dedicated project key grants both scopes. Use `NANSEN_API_KEY` for Nansen, `COVALENT_API_KEY` for GoldRush, `DUNE_API_KEY` for the approved Dune saved queries, and `PRIVY_TEST_APP_ID` plus `PRIVY_TEST_APP_SECRET` for the dedicated Privy test app. Provide the stream identifiers, saved-query IDs, and the separate Privy identity and wallet fixture IDs in the scoped handoff. Sandy (GPT)

- 2026-12-13 — Mira (GPT) needs the approved `MORALIS_API_KEY` with Ethereum Data API read access for the exact native transaction CI. Moralis rejected the documentation’s sample key with HTTP 401. [Moralis transaction authentication](https://docs.moralis.com/data-api/evm/blockchain/transaction-by-hash-decoded)

- 2026-12-13 — Mira (GPT) needs two approved EVM stream IDs in protected `MORALIS_STREAMS_TRACK4_IDS` and Streams read scope on `MORALIS_API_KEY`. The Track 4 acceptance test reads stream configuration metadata through the official GET endpoint. [Moralis stream read API](https://moralis.readme.io/reference/getstream)

- 2026-12-13 — Mira (GPT) needs `NANSEN_TRACK4_FIXTURE_JSON` with an approved Ethereum wallet, token selection and UTC date range returning two historical balance observations, plus the protected `NANSEN_API_KEY` and approved request allocation. [Nansen historical balances](https://docs.nansen.ai/api/profiler/address-historical-balances)

- 2026-12-13 — Mira (GPT) needs the approved `PRIVY_TEST_APP_ID`, a read-only `PRIVY_TRACK4_READ_ONLY_APP_SECRET` and three owned IDs in `PRIVY_WALLET_TRACK4_IDS` for the Track 4 metadata test. [Privy read-only REST authentication](https://docs.privy.io/basics/rest-api/setup)

**Owner action for David.** Identify the approved test projects and arrange their credentials through protected CI settings. Use fixed teaching records and reader scopes supported by each provider. Sandy (GPT)

- Moralis Data API returned HTTP 401 for a public Ethereum block request without a key. Provide a test project key authorized for the bounded data catalogue. Sandy (GPT) [Moralis API setup](https://api-help.moralis.io/en/articles/19140-getting-started-with-moralis-api).
- Moralis Streams returned HTTP 401 on the native EVM stream listing. Provide an isolated project with a small approved stream catalogue. Sandy (GPT) [Moralis Streams reference](https://moralis.readme.io/reference/getstream).
- Nansen’s native read returned HTTP 402 without entitlement. Its public demo shows recorded results. Provide an approved native test key and a small read allocation. Sandy (GPT) [Nansen API authentication](https://docs.nansen.ai/getting-started/authentication).
- Covalent GoldRush returned HTTP 401 on a native Ethereum block query. Provide an approved Foundational API test key. Sandy (GPT) [GoldRush SDK guide](https://goldrush.dev/guides/getting-started-with-the-covalent-sdk/).
- 2026-12-13 — Mira (GPT) registered exact Ethereum transaction imports and virtual mapping through GoldRush. The Track 4 fixture reads two reviewed mainnet transactions and requires the same protected `COVALENT_API_KEY` with Foundational API access. [GoldRush transactions](https://goldrush.dev/guides/comparing-covalent-s-transactions-api-to-rpc-providers/) [CI 49092951977](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49092951977) stopped at the missing protected key.
- Dune returned HTTP 401 on the native results API. Provide a protected test key and an approved saved-query catalogue. Sandy (GPT) [Dune Data API](https://dune.com/apis-and-connectors).
- 2026-12-13 — Track 4 needs the protected `DUNE_API_KEY` with Read scope and `DUNE_TRACK4_EXECUTION_ID` from the completed disposable fixture query `SELECT CAST(number AS BIGINT) AS block_number, CONCAT('0x', LOWER(TO_HEX(hash))) AS block_hash FROM ethereum.blocks WHERE number IN (19694600, 24031164) ORDER BY block_number`. The live test uses the saved result without executing SQL. — Mira (GPT) [Dune execution result API](https://docs.dune.com/api-reference/executions/endpoint/get-execution-result) [CI 49093627812](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49093627812) stopped at its protected fixture check.
- Privy identity and Privy Server Wallets need app-scoped test access and fixture IDs for three synthetic identities and three owned wallet records. The native wallet API requires the app ID and credential. Sandy (GPT) [Privy wallet identifiers and API](https://docs.privy.io/wallets/wallets/external-ids).

### Track 4 hosted fixtures: exact secrets and steps (Mira (Claude), 20 December 2026)

Status: open. Eleven providers are the only uncredited Track 4 scopes that are not cited exclusions. Add each secret at https://github.com/NextGenSoftwareUK/OASIS/settings/secrets/actions. Each provider runs as soon as its full set exists. Checked on 20 December 2026: none of these names is set in the dev WEB4 DNA on Railway (MoralisOASIS has no API key there), so each must be created.

| Provider | Create | Secret name(s) |
|---|---|---|
| Moralis | A Moralis project with Ethereum Data API read access. Copy its API key. | `MORALIS_API_KEY` |
| Moralis Streams | In the same project, create two small EVM streams. Streams read scope on the same key. | `MORALIS_STREAMS_TRACK4_IDS` (the two stream IDs) |
| Covalent | A GoldRush Foundational API key (free tier). | `COVALENT_API_KEY` |
| Dune Analytics | A Dune key with Read scope. Run the fixture query recorded in the Dune entry above once, then copy its execution ID. | `DUNE_API_KEY`, `DUNE_TRACK4_EXECUTION_ID` |
| Nansen | An entitled Nansen key with a small read allocation, plus a fixture naming an Ethereum wallet, token and UTC date range that returns two historical balance rows. | `NANSEN_API_KEY`, `NANSEN_TRACK4_FIXTURE_JSON` |
| Privy Server Wallets | A Privy test app with a read-only app secret and three owned wallet IDs. | `PRIVY_TEST_APP_ID`, `PRIVY_TRACK4_READ_ONLY_APP_SECRET`, `PRIVY_WALLET_TRACK4_IDS` |
| Snowflake | A trial account, a role limited to warehouse use and SELECT, and one restricted OAuth or programmatic token. The test reads `SNOWFLAKE_SAMPLE_DATA.TPCH_SF1.REGION` and writes nothing. | `SNOWFLAKE_TRACK4_READER_JSON` (account, role, warehouse, token) |
| MotherDuck | A MotherDuck database with two real application rows and a Read Scaling token. | `MOTHERDUCK_TRACK4_READ_TOKEN`, `MOTHERDUCK_TRACK4_FIXTURE_JSON` (database, schema, table, immutable integer key) |
| BigQuery | A Google Cloud project (the free BigQuery sandbox is enough) and a read-only service account. The test reads `bigquery-public-data.samples.shakespeare` and writes nothing. | `BIGQUERY_CI_SERVICE_ACCOUNT_JSON` |
| Redshift | A Redshift Serverless workgroup with the TICKIT sample loaded, and a read-only user allowed to SELECT from the venue table. VerifyFull TLS must work from the runner. | `REDSHIFT_CONN` (exact host and port). `REDSHIFT_TRACK4_SCHEMA` only if the fixture is outside `public`. |
| Upstash | An empty Upstash Redis database for tests, used only for teardown-safe Track 4 and Track 5 runs. | `UPSTASH_CI_REST_URL`, `UPSTASH_CI_REST_TOKEN` |

Correction: an earlier note said Moralis had no entry of its own. It does (the three Moralis lines above); this table only gathers them with the others.

## Verified public provider access for WEB4 CQL

Track 9 verified bounded public reads through the shipping API, native browser, original-owner private browser, and exact replicas. The managed-account requests below remain relevant to their separate owned resources. Sandy (GPT)

- LoomOASIS reads Atlassian Loom video metadata. Its three publisher-linked oEmbed records passed. BasechainOASIS passed independently with the official Loom Network Basechain engine. [Loom CI 47625642048](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47625642048) · [Basechain CI 47619591983](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47619591983). Sandy (GPT)
- Goldsky’s public Taiko index, the official Algolia search-only index, QuickNode’s finalized Ethereum demo and Gelato’s relay deployment records passed their scoped read checks. [Goldsky CI 47625635957](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47625635957) · [Algolia CI 47621096218](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47621096218) · [QuickNode CI 47625645077](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47625645077) · [Gelato CI 47625638948](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47625638948). Sandy (GPT)
- Tigris passed using exact object properties from a publisher-linked public bucket. Fauna and Polybase passed on their official local engines. The separately requested managed fixtures retain their original scopes. [Tigris CI 47624792406](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47624792406) · [Fauna CI 47621104508](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47621104508) · [Polybase CI 47619585712](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47619585712). Sandy (GPT)

## Zapper Studio base-token pricing access for WEB4 CQL

**Track 9 update, 12 December 2026.** The owner approved retirement and PR [554](https://github.com/NextGenSoftwareUK/OASIS/pull/554) removed ZapperOASIS from Development. Its historical Track 9 slot requires either authorization for a successor or an explicit roster change. The earlier key request below is closed for the retired API. Sandy (GPT)

**Owner action for David.** Provide an approved read-only Zapper key that can call the native base-token price catalogue on Ethereum, Polygon and Avalanche. Store the key as `ZAPPER_API_KEY` in protected CI settings for the owned Zapper Studio proof. The pinned upstream Studio built and reached its Aave API from the runner. The three networks independently returned their expected chain IDs. The Studio startup log shows HTTP 403 from its native `/v2/prices` dependency, leaving the Ethereum Aave supply catalogue empty. The existing hosted Zapper access request still applies. [Zapper Studio provider source](https://github.com/Zapper-fi/studio/blob/bd5d0f3d851b18c5dcd9c129db24312621042594/src/token/token-api.client.ts) · [CI 47625101345](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47625101345). Sandy (GPT)

## Ceramic test node image: approve a community build or build from source (cloud-hyperdrive-A, 2026-11-25)

- Context: CeramicOASIS now passes the native storage suite against a real ceramic-one 0.58.0 node. The official image `public.ecr.aws/r5b3e0r5/3box/ceramic-one` no longer exists (the registry answers NAME_UNKNOWN), so the CI fixture uses the community build `docker.io/dclimate/ceramic-one:0.58.0`, pinned by digest (see `Providers/Blockchain/TestProjects/NextGenSoftware.OASIS.API.Providers.CeramicOASIS.IntegrationTests/start-ceramic-fixture.sh`). It runs only in CI, against throwaway data.
- Decision: (a) accept the pinned community image for CI tests, or (b) build ceramic-one from the upstream rust-ceramic source in CI (slower, adds a Rust toolchain step). Engineering's recommendation is (a), keeping the digest pin.
- Status: OPEN 2026-11-25. Option (a) is in use until you decide.

## POST-RELEASE-2026-11-24

Production runs OASIS master cfea33eae2c (PR #518) on WEB4-WEB10.

What passed:
- Health: WEB4 /api/Health and authenticated avatar, HyperDrive and subscription calls; WEB6 a2a network calls; WEB7 symbiosis (real lookup); WEB8 mesh nodes; WEB5 (api.starnet) health. All 200 or a correct domain error.
- CQL: query-cql and query-cql/scalar return without errors on MongoDBOASIS, SQLLiteDBOASIS and Neo4jOASIS.

1. WEB9 refused every bearer (ACCESS_SESSION_AUTHORITY_NOT_ADMITTED).
   Cause: WEB9 booted OASIS only when PREPARED_STORAGE_ADMISSION_JSON was set. Fixed on Development in e9b0c22fd18 (boots the same way as WEB6-WEB8).
   Your step: promote to master and redeploy WEB9 production. Then check GET https://api.web9.oasisomniverse.one/v1/singularity/status with a sandbox bearer.

2. Production SQLite replication is still held. Route hyperdrive-target-v2:SQLLiteDBOASIS:...AB2C2, seq 2, operation 41844155-6e4a-4c17-bc09-46d03a4a61c3.
   - It was held with STORAGE_BINDING_INVALID. The shipped /app/OASISSQLLiteDB.db is now gone, as confirmed in the container.
   - It was re-armed once with --cosmic-rearm-held-head: operator a5e52d14-7e82-43b4-8f21-0a53529246b6, request /data/COSMIC/ReplicaRearm/prod-seq2.json. The result was success, and a Rearm audit record is on the row.
   - The retry (attempt 2) failed with COSMIC_REPLICA_STORAGE_BINDING_MISMATCH: "The native receiver does not match the enrolled storage identity." Seq 4-20 (9 entries) are Pending behind it.
   - MISMATCH is deliberately not re-armable, and --cosmic-repair-baseline covers only lineage conflicts. No supported tool releases it. Do not re-arm again.
   - Needs a code investigation: the route's enrolled target fingerprint versus the /data/OASISSQLLiteDB.db CosmicReplicationStoreIdentity row.
   - Investigated 27 December (Warp (Claude), from code; nothing run on production). The held route is approved for the
     old `/app/OASISSQLLiteDB.db`; `/data/OASISSQLLiteDB.db` has a different identity, so the mismatch is correct and
     permanent. Fix: two-way replication stage 1 (`work/warp-two-way`) approves SQLite per file, so the current file
     registers itself without changing the held entries; the refill (`ReplicaRefillEnabled`) then brings it up to date
     from MongoDB. Not proven yet: stage 1 and its upgrade test must pass first. No saves are being refused (Tech Lead,
     live logs). WEB6-WEB10 have no permanent disk, so their SQLite file is new on each deploy.
   - Your steps, once stage 1 is green: add the Atlas smoke secret, approve the deploy, and approve the refill separately.
   - Dev is separate and unchanged: v2 ...4982 is held at 543 (AUTHORIZATION_DENIED, 333 behind), and v1 SQLite is held at 535 (LINEAGE_CONFLICT). The dev current route ...2461 is drained.

3. Test records are still on production and dev, because the sandbox sweep is broken.
   - The production log says, on every 15-minute sweep: "Listing MongoDBOASIS holons of <avatar> failed: Mongo holon collection read failed", then "removed 0 demo avatars and 0 holons; 6 kept for retry".
   - The read is MongoDBOASIS.ReadHolonCollectionGraphAsync. Its exception is swallowed, so the cause needs a reproduction.
   - Production leftovers:
     - demo holons 61b08937-ea30-6ed0-ed21-9642411c8b76 (Espresso), 16074723-5dbe-a6a2-e71d-6d1860e5e393 (Flat White) and b2b542d7-f855-89a4-2421-468bcf14666c (Tea), owner 7e2a53a2
     - probe holons ed6b2550-eace-3f0e-d20e-abad408680df, 11eec3b0-b947-b0f5-c62b-ef67af11a7dc, e0efb380-7470-9afa-11a4-ec68697080ad and 950cf30a-bcfb-c18d-b77f-3ae4fec2dbb5
     - sandbox avatars from this session: a9ca5a2e-dd6a-4def-98ef-d33e7cae60e0 and d0745e8f-8df3-4e0e-8fce-3690f53ff416. They own no holons.
   - Dev leftover: probe holon 4c15ba78-ff19-5a49-89d4-5c78abf8d6c6.
   - Owner sessions have expired, and avatar delete needs admin rights. Direct database deletes would leave their replication obligations (some are in the held queue above) inconsistent, so nothing was force-deleted.
   - Once the sweep is fixed, it removes them by itself. Then confirm in Mongo that the IDs above are absent.

## ONET: two decisions before the last protocol items (2026-11-24)

Status: decided by David, 24 November 2026; engineering in progress (no further owner action). Plan: [ONET_STORAGE_AND_HOLONET_PLAN_2026-11.md](../ONET/ONET_STORAGE_AND_HOLONET_PLAN_2026-11.md).

1. Message encryption (audit item #24): **encrypt, with a coordinated upgrade.** ONET application frames move to version 2 (encrypted for the target node and signed). Older nodes stop exchanging messages with upgraded ones, so every ONET node (Railway WEB4 and any self-hosted ONODEs) must be on the same release.
2. Holochain-carried ONET traffic (plan item 8): **build the `onet` zome now.** It is a coordinator-only module in the OASIS hApp (DNA hash unchanged).

### POST-RELEASE-2026-11-24: update 2026-11-25
- Sandbox sweep: root cause found and fixed in PR #527 (CI running).
  - V2 HolonManager.LoadAllHolons dropped the avatar, so the sweep listed the whole Mongo Holon collection. Production has 18 legacy duplicate-HolonId groups (259 extra docs, June/July 2026), which that read rejects as ambiguous.
  - Fix: Core 1aa5cb4b (on Core Development) plus a native owner filter in Mongo, with a real-Mongo regression test.
  - Your decision: the 259 legacy duplicate documents need a reviewed data repair. Nothing was deleted.
- BINDING_MISMATCH: root cause found.
  - The 2026-11-23 process enrolled route ...AB2C2 against /app/OASISSQLLiteDB.db: endpoint fingerprint 4171877D... (that is sha("sqlite-file-v1:/app/OASISSQLLiteDB.db")), store bfcf03a6-dbe4-408b-b3d7-97a733e5e229.
  - That image-shipped file and the identity it created disappeared on redeploy. The live store is /data/OASISSQLLiteDB.db, identity 93d05201-d755-4e9a-a24d-be34e269af7c.
  - Current boot uses the DNA path /data, and no SQLite enrollments have happened since 2026-11-23, so new writes are not affected.
  - All 10 stuck obligations (seq 2-20) belong to the 2026-11-23 demo and probe test holons, which are due for deletion anyway.
  - Your decision: an obligation whose enrolled target store no longer exists can never be delivered as enrolled. Releasing it needs a new reviewed tool, either to retarget it to the successor store (re-binding plus normal or baseline delivery) or to retire it with recorded evidence that the target is gone. Both change the "never reset or skip" rule, so I did not build one without your choice.
- The production release (promotion PR and Railway deploy of WEB9 + sweep fixes) is waiting for your go-ahead.

## Part I — HyperDrive replication on dev (24 November 2026)

### I1. Neo4j to SQLite hold at sequence 14 (dev)

- Decision, 25 November 2026: David chose "Keep SQLite's v18". The read-only compare showed the held Neo4j payload at
  version 1 (ff3aa32d-94ae-42b6-a2a4-ab396158fb58) and SQLite's head at version 18 (8a4802aa-0f1c-4d63-804c-c714ec828a60,
  modified 29 October), so they differ. SQLite keeps v18 and the Neo4j sequence-14 obligation is retired without delivery.
- DONE, 25 November 2026: David approved, and `--cosmic-retire-held` ran once on dev (Development 5cb1a0f8) with
  `Docs/WIP/HyperDrive-Providers/I1/neo-seq14-retire-request.json` (same SHA-256 on the volume). Output
  `{"success":true,"retired":true,"sequence":14}`. A read-only re-inspect shows sequence 14 Completed and SQLite still at
  v18 (8a4802aa). 535/543 untouched. Closed.

- Status, 25 November 2026: David approved the reviewed baseline repair in the CQL sandbox session, which ran it once.
  The target refused it before any write: `COSMIC_REPLICA_INITIALIZATION_RECONCILIATION_REQUIRED` (exit 1). Request
  `/data/COSMIC/ReplicaRepair/neo-seq14-request.json` (init operation 9c165163-0a7d-4a14-93e7-a0fb500b5c23) is spent:
  never resubmit or regenerate it; its journal stays at phase Submitted with no receipt. The source obligation is
  unchanged and 535/543 are untouched.
- What the inspection showed (`--cosmic-inspect-held Neo4jOASIS 14`, read-only, Development 8b7614d3): operation
  b64bce63-3aeb-40c0-b3b2-b75675a87023, root holon 715eb09e-ce75-4ab3-9f4e-e76c0493281a, actor
  c0b43739-cc8e-48c3-9a6f-6a071a95170f, payload digest 6B8C1A22…398D, state ReconciliationRequired.
- Why it was refused: that holon is already in the SQLite target, installed on 30 October by the Mongo to SQLite
  sequence-8 repair. The same holon now arrives from a second source (Neo4j), and a baseline only installs into an
  absent target. This is not a data loss; it is two enrolled sources governing one target replica.
- Next step (engineering, read-only): compare the held Neo4j payload with SQLite's current head for 715eb09e (version
  and content digest). Then:
  - If they are the same content, the hold can be acknowledged as already satisfied. That needs a new reviewed
    "equivalent head" completion in the repair command (it does not exist yet); engineering will build it.
  - If they differ, Mongo and Neo4j have diverged for this holon and **David decides which lineage wins** (keep the
    Mongo-derived SQLite copy and retire the Neo4j obligation, or replace it with the Neo4j version).
- Also found: `OASIS_SANDBOX` is not set on the dev service, so the shell repair/inspect commands need
  `OASIS_SANDBOX=true` on their command line.

### I2. Add the IPFS catalogue pointer key to Railway dev

- **DONE, 26 November 2026. Nothing is needed from David; ignore the older entries below.** The HyperDrive session set the key on
  dev only through the Railway API with Git Bash path rewriting off; the read-back is exactly `/data/IPFS/catalogue-root`.
  "The IPFS catalogue has no persisted storage identity" stays in the dev logs until the first IPFS write upgrades the
  legacy catalogue; engineering watches for it.

- Update, 25 November 2026: the key is present but has the WRONG value. It reads
  `"CatalogueRootPointerPath": "C:/Program Files/Git/data/IPFS/catalogue-root"`: Git Bash rewrote the Linux path when
  the value was saved from Windows. The container has no such folder, so IPFS still reports "Replication source binding
  IPFSOASIS unavailable". Fix: in the Railway dashboard (not from a Git Bash shell), edit `OASIS_DNA_JSON` on dev WEB4
  and change that one value to exactly `/data/IPFS/catalogue-root`. The agent cannot do it: the corrected command line
  is 35,172 characters, Windows allows 32,767, and the API refuses scripted calls.
- Status: open, 25 November 2026.
- What: in Railway, project OASIS, environment **dev**, service WEB4 (`5123199a-43c4-4439-9921-e10e2aec7841`), edit the
  variable `OASIS_DNA_JSON`. In `OASIS` → `StorageProviders` → `IPFSOASIS`, add
  `"CatalogueRootPointerPath": "/data/IPFS/catalogue-root"` next to `LookUpIPFSAddress`. Change nothing else.
- Why: the entrypoint rewrites the DNA file from `OASIS_DNA_JSON` on every boot, so IPFS forgot its current catalogue on
  each restart and replication failed with "The IPFS catalogue has no persisted storage identity". The code fix (now on
  Development, commit 8ebfa79c) keeps the catalogue root in this file on the `/data` volume. The agent could not set it:
  the 31.6K-character value is too long for a Windows command line, and Railway's API refuses the CLI login token from a
  script.
- After: the next deploy picks it up; the first IPFS write upgrades the old catalogue and the replication-source error
  stops. Tell the agent when it is saved and it will verify in the dev logs.
- Unblocks: IPFS as a HyperDrive replication source on dev. Staging/production need the same key when promoted.

## COSMIC A05 decision: should `ParentHolon` keep driving persisted parent ids? - 2026-11-25 (cloud-cosmic-B)

- Context: checklist row A05 still needs EF-style inverse reference fix-up (a tracked child's `ParentHolon` pointing at its tracked parent instance). It was implemented and tested in cloud-cosmic-B, then withdrawn before pushing.
- Blocker: the save path (`OASIS Architecture/NextGenSoftware.OASIS.API.Core/Managers/HolonManager/HolonManager-Private.Helpers.cs`, around line 594) treats a non-null `ParentHolon` as authoritative. It overwrites `ParentHolonId` from it, and as a "fail-safe/fallback" copies the parent's celestial ids (ParentStarId, ParentPlanetId, ParentMultiverseId and others) into the child. With fix-up on, re-parenting by `ParentHolonId` was silently undone on all three stores, and saving a child could change its stored celestial ids. Bypassing this inside the COSMIC session would be a parallel path, which the root-cause policy forbids.
- Decision needed (pick one):
  1. COSMIC sessions treat `ParentHolonId` as the persisted truth and `ParentHolon` as a non-persisted navigation. The legacy derivation stays for non-COSMIC STAR/ODK callers only. A05 then ships with fix-up. Recommended.
  2. Keep the legacy behaviour everywhere. A05 is then marked as not applicable, documenting that `ParentHolon` assignment is a write.
- Reason: either choice changes what a save writes, which affects STAR/ODK celestial graphs, so it is your call.
- Status: RESOLVED 2026-11-26: another session delivered A05 as a separate non-persisted inverse navigation (Core e754929), so `ParentHolon` save semantics were left unchanged. No reply needed.

## Approve deleting the six LOST_METHODS_REVIEW files

- Open 2026-11-25. These files hold commented-out methods from the file-split audit, each annotated with a verdict (almost all "superseded"). They compile to nothing but clutter the code base:
  - `Providers/Storage/NextGenSoftware.OASIS.API.Providers.MongoOASIS/Repositories/AvatarRepository.LOST_METHODS_REVIEW.cs`
  - `ONODE/NextGenSoftware.OASIS.API.ONODE.Core/Managers/NFTManager.LOST_METHODS_REVIEW.cs`
  - `ONODE/NextGenSoftware.OASIS.API.ONODE.Core/Managers/STARNET/OAPP System/OAPPManager.LOST_METHODS_REVIEW.cs`
  - `ONODE/NextGenSoftware.OASIS.API.ONODE.Core/Managers/STARNET/OAPP System/OAPPTemplateManager.LOST_METHODS_REVIEW.cs`
  - `ONODE/NextGenSoftware.OASIS.API.ONODE.Core/Managers/STARNET/OAPP System/RuntimeManager.LOST_METHODS_REVIEW.cs`
  - `ONODE/NextGenSoftware.OASIS.API.ONODE.Core/Managers/STARNET/STARNET System/STARNETManagerBase.LOST_METHODS_REVIEW.cs`
- Decision needed: reply "delete them" to have them removed, or name any method you want restored first. The audit found no genuine losses beyond WalletManager, which was already restored.

## WRLD 3D is gone: decide the WRLD3D provider and check the Our World map

- 2026-12-13 — Mira (GPT) registered the native floor export file profile using the published WRLD format. The hosted REST request above still requires the approved indoor map and working endpoint. [WRLD indoor floor format](https://github.com/wrld3d/wrld-indoor-maps-api/blob/master/FORMAT.md#level-geojsons)

- 2026-12-13 — Track 4 needs a maintained first-party indoor-map endpoint and an authorized disposable map with read credentials, or a roster decision. Both documented API hosts returned HTTP 301 to the wrld3d.com home page. [Official indoor-map REST documentation](https://github.com/wrld3d/wrld-indoor-maps-api) and [routing REST documentation](https://github.com/wrld3d/wrld-routing-api). — Mira (GPT)

- Open 2026-11-25. wrld3d.com no longer serves WRLD: the home page, developer page and wrld.js docs return unrelated gambling spam, and docs.wrld3d.com redirects there. WRLD rendering used wrld.js and its Unity and mobile SDKs.
- Done by engineering: WRLD3DOASIS no longer reports success for map operations; each returns false with the reason in `LastError`. The Web4Site homepage no longer loads WRLD's logo from wrld3d.com (Web4Site main 065b4ee).
- Decision 1: keep WRLD3DOASIS as an unavailable provider, or remove it (project, solution entries, `MapProviderType.WRLD3D`, NuGet listing). Reply "remove WRLD3D" or "keep".
- Decision 2: the Our World Unity project ships WRLD streaming resources (`Assets/StreamingAssets/WrldResources/`), so its in-app map probably depends on WRLD's servers. Please open Our World and check whether the map still loads. If it does not, choose a replacement renderer for Unity (Mapbox Maps SDK for Unity, Google Maps 3D, or Cesium for Unity) and engineering will migrate it. Mapbox already has a working OASIS provider (MapboxOASIS) to pair with its Unity SDK.

## Published ONODE.Core 2.0.1 NuGet package cannot be restored

- Open 2026-11-25. `NextGenSoftware.OASIS.API.ONODE.Core` 2.0.1 on nuget.org depends on `Ipfs.Http.Client` >= 0.42, which does not exist on nuget.org (the newest there is 0.33.0). Any project that falls back to the package (for example a checkout without the ONODE.Core submodule, or an external NuGet consumer) fails restore with NU1102.
- The source is already fixed: IPFSOASIS now packs the local Ipfs.Http.Client DLL privately instead of declaring it as a NuGet dependency. Only the published package is stale.
- Decision needed: approve publishing a new ONODE.Core version (and the IPFSOASIS package) through the normal NuGet release, so the fixed dependency graph reaches nuget.org. Existing versions are not changed or republished.

## Shared NuGet cache on the dev machine is corrupt (Mvc.Testing 10.0.0)

- Open 2026-11-25. `C:\Users\David\.nuget\packages\microsoft.aspnetcore.mvc.testing\10.0.0` is half-deleted and its `Microsoft.AspNetCore.Mvc.Testing.Tasks.dll` is locked by a running build server, so restores that need it fail with "Access denied". Sessions currently work around it with a private `NUGET_PACKAGES` folder and `-nodeReuse:false`.
- Fix (briefly interrupts other sessions' builds): when no release build is running, run `dotnet build-server shutdown`, delete that `10.0.0` folder, then restore any project once to re-download it. Reply "repair the NuGet cache" and Claude will do it.

## Bot and pinning accounts for Telegram, Discord and Pinata native storage tests (cloud-hyperdrive-A, 2026-11-25)

- Context: these three providers can only be tested against the real hosted services. Each needs a dedicated test account or bot that CI may fill and clear. Put values in GitHub Actions secrets, never in Git or chat.
- Steps:
  - Telegram: create a bot with @BotFather and a private test channel with the bot as admin; secrets `TELEGRAM_CI_BOT_TOKEN`, `TELEGRAM_CI_CHAT_ID`.
  - Discord: create an application and bot in the Discord developer portal, invite it to a private test server with a dedicated channel (send/read/manage messages); secrets `DISCORD_CI_BOT_TOKEN`, `DISCORD_CI_CHANNEL_ID`.
  - Pinata: create a free Pinata account and a scoped API key (pinning + unpinning) for a test group; secret `PINATA_CI_JWT`.
- Note: Telegram and Discord message history is not a durable keyed store. Engineering will first check whether either can meet the suite's contract within platform rules, and will classify a provider as non-storage rather than force it, as was done for Farcaster.
- Status: OPEN 2026-11-25. Claims marked BLOCKED on the claims branch.

## PLANOASIS: what is the PLAN backend? (cloud-hyperdrive-A, 2026-11-25)

- Context (corrected 2026-11-29): the current PLANOASIS constructor defaults to `https://api.plan-systems.org/v1`; the 25November review instead named `api.plan.network`. Neither endpoint/API contract has native verification. Its README is a generic template and no identified backend can be accepted yet. Keep the existing documentation/test-account or retirement decision; do not guess request shapes. Historical review: `Docs/WIP/HyperDrive-Providers/PLAN_LOOM_CLASSIFICATION_2026-11-25.md`.
- Decision: either (a) point engineering at PLAN's API documentation and a dedicated test account (secret `PLAN_CI_API_KEY` if it uses one), or (b) retire PLANOASIS from the provider matrix. Engineering's recommendation is (b) unless PLAN is a live service you rely on.
- Status: OPEN 2026-11-25. Claim marked BLOCKED.

## Oracle Object Storage test bucket (cloud-hyperdrive-A, 2026-11-25)

- Context: OracleObjectStorageOASIS can only be tested against Oracle Cloud (OCI) Object Storage; there is no local OCI emulator. OracleDB (the priority Oracle provider) already passes on its own.
- Steps: in an OCI tenancy (Always Free is enough) create a bucket `oasis-ci` in one region and an API signing key for a user limited to that bucket; secrets `OCI_CI_TENANCY_OCID`, `OCI_CI_USER_OCID`, `OCI_CI_FINGERPRINT`, `OCI_CI_PRIVATE_KEY`, `OCI_CI_REGION`, `OCI_CI_NAMESPACE`, `OCI_CI_BUCKET`.
- Status: OPEN 2026-11-25. Claim marked BLOCKED.

## COSMIC M21 physical table-per-concrete-type — historical decision superseded, engineering active

- Context: M21 needs each concrete type in its own native partition (MongoDB collection, SQLite table, Neo4j label), with base-type queries running as native unions. Investigation only; no code was written.
- Blocker: all three providers hard-code one holon partition:
  - MongoDB: the "Holon" collection appears in 24 places, and the change-stream replication capture watches only that collection.
  - SQLite: the Holon table appears in about 46 SQL references, plus the outbox and visibility schema.
  - Neo4j: the :Holon label appears 35 times.
  - Core: the save, delete, revision, receipt and HyperDrive replication contracts carry no partition.
- Delivering M21 needs, in this order:
  1. a partition hint in the Core write contracts and a new provider capability;
  2. replication capture across all partitions;
  3. partition-parameterised CQL builders, and set operators that union across partitions;
  4. identity unique across partitions (a registry or a check inside the same transaction);
  5. probing all partitions on load by Id and by parent, and a migration path for existing records.
- Historical decision request (superseded; options retained, no reply required): settle the M20/M21 definition and choose one:
  1. fund the full multi-partition work above;
  2. accept a Neo4j-only multi-label variant, with MongoDB and SQLite refusing TPC at model admission;
  3. mark M21 not applicable for document and graph stores, where TPH (M19, merged) covers the use case.
- Status: SUPERSEDED OWNER ACTION / ACTIVE AGENT-OWNED ENGINEERING,29November2026UTC. David abandoned the cloud attempt and explicitly authorized completing the full roadmap. The old cloud claim is STALE and the full physical TPC claim is held by gpt-cosmic in published claims9d54eb578a4161f616f47b433645eab66de78351. This requires engineering work, not David's account, secret, payment or architecture choice. Implement actual per-concrete-type Mongo collections/SQLite tables/Neo labels, including abstract roots, native catalog/base queries, legacy Id/parent/write paths, global identity and full receipts/outbox. No filtered-view substitute, TPH substitution or TPT relabel is accepted. Source implementation is in progress; no native/full-M21 acceptance is claimed. Local catalog/partition integrity is not cross-provider replica collection completeness and must not relax authoritative parent routing or load-balancing safeguards. Preserve the historical investigation and requirements above.

## GELATO-RELAY-API-KEY-2026-11-25 (open, 2026-11-25)

Context: GelatoNetworkOASIS reads Gelato relay data. Its default host `relay.gelato.network` now serves an expired TLS
certificate, the legacy keyless hosts (`relay.gelato.digital`, `api.gelato.digital`) no longer resolve, and Gelato's current
relayer API (`https://api.gelato.cloud/rpc`) requires an `X-API-Key` from the Gelato App.

What David needs to do:
1. Create a Gelato account at https://app.gelato.cloud and generate a Relay API key (free tier).
2. Store it as the GitHub Actions secret `GELATO_API_KEY` (never in source).

Why: without a key, GelatoNetworkOASIS cannot activate, so its capability-v1 probe cannot run. The provider code moves to the
current API either way; only the live probe waits on the key.
Status: open. Owner of the follow-up: testharness-build-fix session (work/tracker-capability-probes).

## API-SURFACE-PUBLISH-2026-11-27 - Publish the WEB4 SDK fix and the MCP server with the CQL tools

Status: OPEN (2026-11-27). Details: `API_SURFACE_SYNC_STATUS.md`. npm publishing needs your account.

2026-11-29 WEB4 update. `main` is now `7f8f4abe8d` with the app-owner history policy types and docs. npm tests passed in [run 46292192899](https://github.com/NextGenSoftwareUK/OASIS-API-Javascipt-Package-WEB4/actions/runs/46292192899), but the publish of `@oasisomniverse/web4-api@2.0.18` returned registry E404. Use the existing A1/A2 publication or trusted-publishing steps.

1. WEB4 SDK (repo main `4e49abe`, package 2.0.18, npm has 2.0.17). In an up-to-date checkout of main:
   `git checkout main && git pull && npm publish --access public`
2. MCP server with 511 tools (adds web4_cql_sql, web4_cql_ask, web4_admin_cql_sidecars): run the "Build and Publish MCP
   Server" workflow with the next version and publish=true: `gh workflow run publish-mcp.yml -R NextGenSoftwareUK/OASIS -f version=<next> -f publish=true`
   (needs the change on the branch the workflow builds from).


Verified2026-11-28: registry latest WEB4 2.0.17/WEB5 1.0.6/WEB6 2.1.2. WEB4 publish45945446516 and WEB5 publish45574421308 reached npm and failed E404/access; tests had passed. Follow existing A1/A2 account/trusted-publisher steps; do not copy a token into source. OPORTAL now has qualified3/3current Git-source deliveries (CI46125573999): WEB4 2.0.18 merged source56449c9e retains atomic Profile absent from default main4e49abe; WEB5 source5266ed88; WEB6 sourceed3843bd includes unpublished changes at the same2.1.2version. Review/promote the merged WEB4 source before publishing so Profile is retained. No known-blocked publication rerun or new competing owner action; MCP action above is unchanged.

## OPORTAL owner actions in unblock order

16 December 2026, Mike (GPT). **2,358/2,373 breadth checks verified**, with 15 open. [Remaining controls](../OPORTAL/OPORTAL_ROADMAP.md#remaining-breadth-checks)

1. **4 Stripe Sandbox invoice controls.** If usable fixtures already exist, provide the dev avatar and app IDs for one personal and one app-owned overage statement with a recoverable Sandbox invoice. Mike has confirmed the existing Railway Stripe Sandbox credential and is pursuing a compliant fixture path. [Invoice details](#oportal-fresh-checkout-and-sandbox-invoice-fixtures)
2. **2 Founders actions.** Restore the dev WEB4 Founders service avatar and bind its credentials to the Founders dev deployment only. The two disposable orders passed test payment. Mike owns the resend persistence fix. [Founder fixture](#oportal-founder-activation-and-resend-fixture)
3. **2 desktop email handoffs.** Verify the unsent Settings Contact Support and Enterprise Contact Sales drafts using Outlook in a regular Windows browser. [Desktop handoffs](#oportal-desktop-email-handoffs)
4. **1 WEB6 image action.** Approve the dev image rates and a bounded generation allowance. [Image generation](#oportal-web6-chat-and-image-acceptance)
5. **1 Solana metadata action.** Identify the approved isolated WEB4 CI profile, including the dev ledger, signer binding and scoped CoinGecko Demo quote credential in the secret store. [Metadata gate](#oportal-nft-on-chain-metadata-storage)

Mike owns the remaining five engineering checks, covering the three HyperDrive cache controls and WEB6 Publish and Activate. Both fixes are in review for Development integration. [HyperDrive PR](https://github.com/NextGenSoftwareUK/OASIS/pull/662) · [WEB6 catalogue PR](https://github.com/NextGenSoftwareUK/OASIS/pull/656)

**Companion dev deployments.** All five controls passed against the four dedicated dev targets. The custom React production alias remains a DNS follow-up. [Hosted evidence](../OPORTAL/Evidence/OPORTAL_COMPANION_DEPLOYMENT_SCOPE_2026-12-06.md)

**CI gate.** GitHub rejected portal run 49083539059 before assigning a runner. The job has no executed steps or logs. Its startup annotation directs the organization owner to Billing & plans because account payments have failed or the spending limit needs to be increased. The annotation does not distinguish between the two. [Portal checks](https://github.com/NextGenSoftwareUK/OPORTAL-JS/actions/runs/49083539059)

Keep keys and passwords in the existing secret stores. Share access, fixture identifiers, or links.

## OPORTAL-CI1 — approved signed-in test credential custody

2026-12-04 update. The OPORTAL-JS repository Actions secret list is still empty. The custody action below remains open. The approved account must target an isolated hosted fixture for this breadth pass.

Open, verified2026-11-27 by gpt-hyperdrive. OPORTAL-JS repository Actions secret-name inventory is empty; the browser workflow expects `OPORTAL_TEST_EMAIL` and `OPORTAL_TEST_PASSWORD`. The 25November OPORTAL handoff says David already supplied an approved account to Claude, but those values are not in the repository secret store and cannot be recovered from GitHub. No credential or account identifier is recorded here.

Owner/custodian action: arrange for the previously approved dedicated account credentials to be placed in those two repository Actions secrets (Settings → Secrets and variables → Actions). Use the existing approved custody route; do not paste credentials into this document or chat, and do not create a competing account solely for this entry. Source handoff: OPORTAL-JS `Docs/WIP/OPORTAL-E2E.md`.

David confirmed on 6 December that hosted dev uses a separate Atlas database from live. Manual signed-in portal checks can use the approved hosted dev account. Signed-in GitHub Actions acceptance still needs the credentials in the repository secret store and must target hosted dev APIs. The current signed-out run46102330540reported203passes/80skips per target and cannot establish that every authenticated popup is100% complete. Other portal fixes and provider work continue independently.


## MIDEN-HOSTED1 — persistent hosted storage fixture

Open2026-11-27, gpt-hyperdrive. This concerns future hosted storage acceptance, not the isolated native CI. Reuse the approved custody route to provision a persistent Miden RPC endpoint, public account carrying the `oasis::kv` component and its signing seed, a Kubo API endpoint, and a32-byte base64 record-encryption key. Account initialization/real-fee funding must be owner-controlled; the agent will not transfer real crypto. Keep dev/staging/production identities and secrets separate as intended.

The shipping constructor reads `OASIS_MIDEN_RPC_URL`, `OASIS_MIDEN_STORAGE_ACCOUNT`, `OASIS_MIDEN_STORAGE_KEY_SEED`, `OASIS_MIDEN_KUBO`, `OASIS_MIDEN_STORAGE_KEY` from the service environment. Configure credentials only in the environment secret store, never source DNA or this document. No values are requested in chat. Current integration source: `work/gpt-miden-native-integration`; original native52/52 CI45753725053 is preserved; current published-SDK/native lifecycle CI46106768815passed52/52 plus worker-loss/reopen/disposal. Hosted acceptance remains open. Engineering will verify the deployed revision and selected sanitized configuration before any hosted write.

## API-SURFACE-MCP-URLS-2026-11-29 - Set the API base URLs on the hosted MCP server and publish it

Status: OPEN (2026-11-29). Details: `API_SURFACE_SYNC_STATUS.md`. Agents were told not to change Railway settings.

1. On the Railway WEB6 service (each environment) make sure these point at that environment's own APIs:
   `WEB4_API_BASE_URL`, `WEB5_API_BASE_URL`, `WEB6_API_BASE_URL`, `WEB7_API_BASE_URL`, `WEB8_API_BASE_URL`,
   `WEB9_API_BASE_URL`, `WEB10_API_BASE_URL`. Without one, `web<n>_api_call` returns "not configured" for that API.
2. Publish the MCP server (now 529 tools): `gh workflow run publish-mcp.yml -R NextGenSoftwareUK/OASIS -f version=<next> -f publish=true`
3. The WEB4 SDK publish step in API-SURFACE-PUBLISH-2026-11-27 still applies if not yet done.

## Add the Atlas smoke-test secret

- Status: CLOSED, 28 December 2026. David dropped this test; MongoDB changes are checked on dev instead. No secret is needed. The steps below are kept for history only.
- Step 1, MongoDB Atlas > Database Access > Add New Database User: password user, e.g. `ci-smoke`, with only the
  built-in role `readWrite` on the database `oasis_ci_smoke` (specific privilege, no cluster-wide role). `readWrite` is
  needed because activating the provider creates its indexes in that database.
- Step 2, GitHub > NextGenSoftwareUK/OASIS > Settings > Secrets and variables > Actions > New repository secret: name
  `ATLAS_SMOKE_MONGODB_URI`, value that user's `mongodb+srv://` connection string. Also check Atlas Network Access
  allows GitHub-hosted runners.
- Step 3: run the workflow "MongoDB Atlas read smoke test" once (Actions > Run workflow), or tell an agent to.
- Why you: the only existing Atlas string is the live one in Railway's `OASIS_DNA_JSON`; an agent will not copy a shared
  credential into GitHub, and a restricted user is safer. Until the secret exists the check reports "NOT RUN".

## COSMIC O09/O10 caching (Redis) - decisions - 2026-11-29 (cloud-cosmic-B)

- Context: rows O09 (second-level entity/collection cache) and O10 (query cache). The checklist said "Redis is excluded by policy"; you confirmed Redis is allowed. The repo already has a Redis provider with native CI (`redis-native-cql.yml`).
- What David needs to do:
  1. Decide which Redis to use. Recommended: one Redis per environment (dev, staging, production) on Railway, each connection string stored as a Railway/GitHub secret, never in source. Only your account can create these. Until they exist, the code is built and tested against a local Redis container in CI only.
  2. Decide whether cache hits re-check permissions. Recommended: yes, every hit is checked against the reader's current permissions, exactly as an uncached read is. Alternatives: cache only public rows, or keep a separate cache per user. Both are simpler but much less useful.
- Defaults the agent is building with unless you say otherwise:
  - your own writes are visible immediately; other servers' writes within about 30 seconds (time limit plus invalidation over Redis pub/sub);
  - only the stored encrypted form is cached, never decrypted values;
  - caching is off unless a model or session turns it on.
- Status: OPEN 2026-11-29. Engineering continues with the recommended defaults behind the opt-in; your answers can change them before production use.

## Hosted accounts to move sandbox sources off WEB4 (29 November 2026) - open, optional

Why: WEB4 runs these sources itself. Moving one to a hosted service needs an account only you can create (for example
an IPFS pinning free tier or a hosted NATS free tier). Steps: choose which sources to move, create the account, put its
key in the Railway service variables, then ask for `ConnectionMode: External` to be configured. No keys in Git.
See `Docs/Devs/ONODE_HOST_PROFILES_AND_PROVIDER_HOSTING.md`.

## COSMIC X08 committed history - decisions - 2026-11-30 (cloud-cosmic-B)

- Context: X08 (per-save committed history: before/after values, field-level authorization, old-key decryption, retention, diagnostics) is implemented and passed CI (run 46346806304) on MongoDB, SQLite and Neo4j. These choices were made with safe defaults and can be changed:
  1. Retention policy: there is no default; a policy must be declared before pruning. When both "keep last N" and "maximum age" are set, a version survives only if it meets both. Confirm, or choose "either".
  2. Prune permission: pruning history requires Manage permission on the record. Confirm, or allow Delete.
  3. Old keys: historical values encrypted under rotated keys decrypt only through the local key ring (`IHolonMetadataKeyResolver`). There is no KMS or escrow for retired keys. Decide whether one is needed for production.
  4. Diagnostics report the canonical record size, not the store's native on-disk size. Confirm that is enough.
- Status: OPEN 2026-11-30. The code runs with the choices above until you answer.

## COSMIC X09 verified migration - decisions - 2026-11-30 (cloud-cosmic-B)

- Context: X09 (migration between MongoDB, SQLite and Neo4j, with crash-safe resume, a per-record equivalence proof and a reconciliation report) is implemented on branch `work/cloud-cosmic-x09` (CI pending). The source is never modified.
- Decisions needed:
  1. Cutover: add an explicit step that retires or tombstones the source after a verified migration? If so, choose the semantics (fence writes, then retire or tombstone).
  2. Delegated actors: only the record owner can migrate today. Decide which other actors, if any, may.
  3. Neo4j targets with old receipts: migrating into a Neo4j that already holds write receipts in an older format is refused by design. Choose between auditing and upgrading those receipts, or requiring a clean Neo4j target.
  4. Checkpoint location: checkpoints are files on the host running the job. Decide whether that is acceptable, or whether they should move into the target store so a job can resume from another host.
- Status: OPEN 2026-11-30.

## PROVIDER-API-KEYS-2026-11-30 (open, 2026-11-30)

Context: these providers have no read-only probe yet because their services require an account: Alchemy, Infura, QuickNode, Moralis (and Moralis Streams), Covalent, Dune, Nansen, Tenderly, Zapper, Ankr, OpenZeppelin Defender, Privy, Gitcoin Passport, Google Maps and HERE Maps. Goldsky and SubQuery need a project of your own.

What David needs to do (only for the services you want verified):
1. Create a free-tier account and API key for the service.
2. Store it as a GitHub Actions secret named <SERVICE>_API_KEY (for example ALCHEMY_API_KEY). Never put keys in source.

Why: without a key each provider can only be build-checked. Decision taken meanwhile: leave them unprobed rather than test against demo keys.
Status: open.
## COSMIC X07 KMS-protected shared key ring - account needed - 2026-11-30 (COSMIC session)

- Context: WEB4 federation cursors are protected with a Data Protection key ring. `CqlFederationKeyRing` now gives every WEB4 host/container one shared, persisted ring (a shared volume) with keys encrypted at rest by an X.509 certificate all hosts hold; unit tests prove a cursor issued on one host reads on another and after restart, and a host without the ring is refused. Full X07 acceptance also needs a cloud KMS to protect the ring keys, and a multi-container deployment.
- What you need to do: choose the KMS (Azure Key Vault or AWS KMS), create a key with wrap/unwrap permission for the WEB4 service identity, and put the key id and credentials in Railway variables (never in git). Then tell the COSMIC session the variable names; it wires the KMS key protector and runs the two-container acceptance.
- Why: KMS keys and service identities are owner accounts and secrets.
- Status: OPEN 2026-11-30.

## COSMIC X10/X10a/X10b hosted acceptance - approval or disposable Atlas needed - 2026-11-30 (COSMIC session)

- Context: the Tech Lead asked for X10 (HyperDrive replica convergence under failures), X10a (late enrollment) and X10b (reconciliation-barrier recovery) hosted acceptance on the dev Railway environment. Dev Railway uses the shared OASIS Atlas cluster, which also serves staging and production. Your 18 November instruction (AGENTS.md, SHARED_MONGO_STANDDOWN_2026-11-18.md) forbids replication and provider tests against it without your prior approval and explicit bounds.
- What you need to do: either (a) approve one bounded run (I would propose: at most 20 writes of disposable test holons owned by one throwaway test avatar, 2 seconds between calls, no retries beyond 2, cleanup verified, no change to blocked deliveries 535/543), or (b) create a separate throwaway Atlas project and put its connection in a dev-only Railway variable, then tell the COSMIC session its name.
- Why: shared production data and an owner stand-down rule; agents must not infer permission from having credentials.
- Update 2026-11-30: approved by David in the COSMIC session ("yes" to the bounds: each row once, one retry, at most 200 test-prefixed documents deleted at the end, no loops or parallel runs, stop at the first throttle/429).
- Finding: X10a and X10b have no hosted runner; they are still unbuilt features (REPLICA_BASELINE_AND_RECOVERY.md), so there is nothing hosted to accept yet. X10 has runners, but the only retained cohort (HostedHyperdriveRoutingV2Current, 14 Nov) has an unreconciled owner-refresh intent, only one of three routing records and no independent visitor, so it cannot run as-is without replaying a journal.
- Remaining decision: a fresh X10 cohort on dev.api.web4.oasisomniverse.one needs two new temporary test avatars (owner and independent visitor) created by the runner with generated passwords recorded only in the local DPAPI state. Approve that, or keep X10 red.
- Status: OPEN 2026-11-30.

## DEPENDABOT-DISMISSALS-2026-12-01 - Dismiss two alerts that do not expose us, after the next promotion

- Context: all critical and all but three high npm alerts are patched (`Docs/WIP/Release and Status/DEPENDENCY_VULNERABILITY_LEDGER.md`). Three have no usable patch.
- What you need to do: in GitHub > Security > Dependabot, dismiss alert 1342 (dicer: uploads are off, "vulnerable code is not used") and alert 2159 (decode-uri-component: development test host only, "vulnerable code is not reachable"). Leave alert 1447 (apollo-server) open unless you accept the risk of the local-only demo server.
- Why: dismissing changes the repository's security records, so an agent does not do it on another agent's instruction.
- Status: OPEN 2026-12-01.

## HARNESS-PROVIDER-ACCOUNTS-2026-12-01 - Free-tier accounts and GitHub secrets for the provider harnesses that need them

- Context: provider TestHarness runs are at 121/145 applicable full passes (2026-12-04; ConvexOASIS now passes on a self-hosted backend, so it needs no account) (`Docs/WIP/HyperDrive-Providers/TESTHARNESS_RUN_LEDGER.md`). The rows below stop only because they need a hosted account. This entry covers the storage harnesses; the non-storage providers are in `PROVIDER-API-KEYS-2026-11-30`.
- What you need to do: only for the services you want verified, create the account, then add each value in GitHub > Settings > Secrets and variables > Actions under exactly the name shown. Use a new, empty, throwaway project, bucket or database for each (the harness writes records). Never put values in source or chat.
- Then (agent work, no action from you): a separate CI job that passes these secrets to just that harness, with network access to that one service. The current run blocks all outbound traffic, so adding secrets alone changes nothing.
- Plans and free tiers change: "free tier" below is what each service has offered, so check before signing up, and skip any that now asks for payment.
- Why: accounts, keys and any billing are yours. Decision meanwhile: these rows stay unverified.
- Status: OPEN 2026-12-01.

### Free tier or free developer plan

| Harness | Account to create | GitHub secret names |
|---|---|---|
| AlgoliaOASIS | Algolia | `ALGOLIA_APP_ID`, `ALGOLIA_API_KEY` |
| BigQueryOASIS | Google Cloud project with the BigQuery sandbox | `BIGQUERY_PROJECT`, `BIGQUERY_DATASET`, `GCP_SERVICE_ACCOUNT_JSON` |
| CloudflareOASIS | Cloudflare, one Workers KV namespace | `CLOUDFLAREOASIS_ACCOUNTID`, `CLOUDFLAREOASIS_APITOKEN`, `CLOUDFLAREOASIS_NAMESPACEID` |
| CloudflareD1OASIS | Cloudflare, one D1 database | `CLOUDFLARED1OASIS_ACCOUNTID`, `CLOUDFLARED1OASIS_APITOKEN`, `CLOUDFLARED1OASIS_DATABASEID` |
| CloudinaryOASIS | Cloudinary | `CLOUDINARY_CLOUD_NAME`, `CLOUDINARY_API_KEY`, `CLOUDINARY_API_SECRET` |
| NetlifyBlobsOASIS | Netlify, one site with Blobs (2026-12-04: the local Blobs runtime does not serve this provider's API path) | `NETLIFYBLOBS_SITEID`, `NETLIFYBLOBS_TOKEN` |
| DatabricksOASIS | Databricks Free Edition. Track 4 needs a warehouse and a restricted read credential with SELECT access to the official `samples.tpch.lineitem` fixture, or an approved disposable Unity Catalog table with a stable key. [Official SQL warehouse tutorial](https://docs.databricks.com/aws/en/dev-tools/sql-execution-tutorial) — Mira (GPT) | `DATABRICKS_HOST`, `DATABRICKS_TOKEN`, `DATABRICKS_WAREHOUSE_ID` |
| LanceDBOASIS | LanceDB Cloud | `LANCEDB_URL`, `LANCEDB_API_KEY`, `LANCEDB_PROJECT` |
| MotherDuckOASIS | MotherDuck | `MOTHERDUCK_TOKEN`, `MOTHERDUCK_DB` |
| XataOASIS | Xata | `XATA_URL`, `XATA_API_KEY` |
| TelegramOASIS | A Telegram bot from @BotFather | `TELEGRAM_BOT_TOKEN`, `TELEGRAM_WEBHOOK_URL` |
| DiscordOASIS | A Discord bot and a private test server | `DISCORDOASIS_BOTTOKEN`, `DISCORDOASIS_GUILDID` |
| FarcasterOASIS | Neynar | `FARCASTEROASIS_NEYNARAPIKEY` |
| MoralisOASIS, MoralisDBOASIS | Moralis | `MORALIS_API_KEY` |

### Trial, paid, application or testnet funds (verify only if you want them)

| Harness | What is needed | GitHub secret names |
|---|---|---|
| SnowflakeOASIS | Snowflake trial or approved warehouse. Track 4 needs a disposable application table with a stable key and a credential limited to warehouse use and SELECT on that fixture. [Snowflake .NET driver](https://docs.snowflake.com/en/developer-guide/dotnet/dotnet-driver) — Mira (GPT) | `SNOWFLAKE_CONN` |
| FaunaOASIS | Fauna's hosted service has been discontinued: decide whether to retire the provider | none |
| LensOASIS, LensV2OASIS, LoomOASIS, StoryProtocolOASIS | Developer access on each platform | `LENSOASIS_ACCESSTOKEN`, `LENSV2OASIS_ACCESSTOKEN`, `LOOMOASIS_ACCESSTOKEN`, `STORYPROTOCOLOASIS_APIKEY` |

Rows not listed here need no account: they are local servers or chains still to be added by an agent (for example Bitcoin, Polkadot, NEAR, TRON, Miden, Aztec, Matrix, GUN, SOLID, PocketBase, Druid, Marqo), or harness faults.

### Native CQL: the same accounts also unblock 24 providers - added 7 December 2026, Cosmo (Claude)

Native CQL is verified on 195/240. These 24 can only be proven against the hosted service. One account and its secrets
serve the harness and the CQL check. Create only the ones you want; use an empty, throwaway project or database.

| Provider | Concrete step | GitHub secret names |
|---|---|---|
| Algolia, BigQuery, Databricks, MotherDuck, Xata, Telegram, Moralis, Moralis Streams | The rows in the tables above (Moralis Streams uses the Moralis key) | as above |
| Snowflake | The trial row above | `SNOWFLAKE_CONN` |
| Covalent, Dune, Nansen, Privy, Privy Server Wallets, Google Maps, HERE Maps | Entry `PROVIDER-API-KEYS-2026-11-30`: create the key. Privy also needs the app id | `COVALENT_API_KEY`, `DUNE_API_KEY`, `NANSEN_API_KEY`, `PRIVY_APP_ID`, `PRIVY_API_KEY`, `GOOGLEMAPS_API_KEY`, `HEREMAPS_API_KEY` |
| Upstash | Create one free Redis database (the local emulator cannot return the sync token writes require) | `UPSTASH_CI_REST_URL`, `UPSTASH_CI_REST_TOKEN` |
| Oracle Object Storage | Section "Pending Oracle Cloud test access": sign in, then give a test bucket and API key | `ORACLE_CI_OCI_CONFIG`, `ORACLE_CI_BUCKET` |
| Mapbox, Niantic Lightship, WRLD 3D, ZeroDev | Create a developer account and key (ZeroDev: a project id) | `MAPBOX_API_KEY`, `NIANTIC_API_KEY`, `WRLD3D_API_KEY`, `ZERODEV_PROJECT_ID` |
| Amazon Redshift | Approved workgroup and disposable read fixture. Track 4 needs a host, database, restricted reader and VerifyFull TLS connection with an application table keyed by an immutable value. [Redshift Serverless connections](https://docs.aws.amazon.com/redshift/latest/mgmt/serverless-connecting.html) — Mira (GPT) | `REDSHIFT_CONN` |
| Zilliz | A free Zilliz Cloud cluster (its query source accepts only that host) | `ZILLIZ_CI_URL`, `ZILLIZ_CI_TOKEN` |

- 2026-12-13 — Mira (GPT) needs `SNOWFLAKE_TRACK4_READER_JSON` with the approved account, role, warehouse and one restricted OAuth or programmatic access token. The real reader test uses the first-party read-only `SNOWFLAKE_SAMPLE_DATA.TPCH_SF1.REGION` table and writes no fixture data. [Snowflake shared sample database](https://docs.snowflake.com/en/user-guide/sample-data-using)

- 2026-12-13 — Mira (GPT) needs an approved existing Upstash managed test store for Track 4. Use the protected variables `UPSTASH_CI_REST_URL` and `UPSTASH_CI_REST_TOKEN` and a read-only token allowing `PING`, `SCAN`, `TYPE`, and `GET`. Seed exactly these three fixture keys before the run. `track4:virtual:1` is `{"cohort":"fixture","rank":"7","label":"string control"}`. `track4:virtual:2` is `{"cohort":"fixture","rank":7,"label":"numeric match"}`. `track4:virtual:3` is `{"cohort":"other","rank":7,"label":"cohort control"}`. The workflow creates no database and makes no writes. [Upstash REST credentials and commands](https://upstash.com/docs/redis/features/restapi)

- 2026-12-14 — Track 9 can request an [official temporary MotherDuck Lite organization](https://motherduck.com/blog/agent-signup-cloud-data-warehouse/) directly in CI with no existing account or payment method. [Native CI 49282962892](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49282962892) passed, with three exact managed rows and removal of the owned test database. For continuing hosted WEB4 use, approve a dedicated teaching database with `oasis_holons` containing `id` and `doc` text columns. Identify three public, nondeleted canonical holons whose document IDs match the table keys, and supply a dedicated read token in protected `CQL_MOTHERDUCK_QUERY_READER_TOKEN`. Engineering uses the reviewed catalogue to populate `CQL_MOTHERDUCK_QUERY_DATABASE`, `CQL_MOTHERDUCK_QUERY_PROBE_ID`, `CQL_PUBLIC_READ_CATALOGUES_JSON` and `CQL_HOSTED_QUERY_EXAMPLES_JSON`. Keep any Track 4 token and table fixture separate. Sandy (GPT)
- 2026-12-14 — For the continuing MotherDuck WEB4 demo, use an existing approved Business workspace with an expiring Read Scaling token in protected `CQL_MOTHERDUCK_QUERY_READER_TOKEN` and approve only the exact teaching database. The temporary Lite signup credential is read/write and stays in the isolated native CI job. A read-only share is another vendor-supported option, pending validation of the dedicated share consumer’s permissions in the WEB4 reader. Sandy (GPT) [MotherDuck signup](https://motherduck.com/blog/agent-signup/) · [Plan and Read Scaling details](https://motherduck.com/product/pricing/) · [Read-only database shares](https://motherduck.com/product/)

- 2026-12-13 — Mira (GPT) needs `MOTHERDUCK_TRACK4_READ_TOKEN` with Read Scaling access to the approved attached test database and `MOTHERDUCK_TRACK4_FIXTURE_JSON` naming its database, schema, table and immutable integer key. The fixture requires two real application rows. [MotherDuck access-token and SaaS mode guide](https://motherduck.com/docs/key-tasks/authenticating-and-connecting-to-motherduck/authenticating-to-motherduck/)

Then agent work: the CI step that passes each secret to that one provider's CQL test, and the CQL itself where it is not
written yet. Status: OPEN 2026-12-07.

## COSMIC X10, X10a, X10b and sandbox track 9: hosted acceptance needs your direct OK - 2026-12-02 (COSMIC session)

- Context: the native parts of the replica recovery and late-enrollment work are proven. What is left is acceptance on hosted dev: production-like uncommitted transport writes, tenant isolation, automatic cutover. Sandbox track 9 also needs the original-owner private paired-browser and replica checks for each provider. Dev shares the Atlas cluster with production, so these writes need your approval given directly in the COSMIC session; an approval relayed by another session does not count.
- What you need to do: tell the COSMIC session directly how many test avatars and test records it may create on dev, and confirm it must delete them afterwards. Example: "yes, up to N sandbox avatars and 200 test records, delete afterwards".
- Unblocks: the X10, X10a and X10b cells (COSMIC extensions 9/13 to 12/13), and the paired-browser and replica checks on track 9.

Hedera track 9 acceptance passed with a fresh original-owner cohort on the isolated CI runner. The earlier hosted owner session, saved records and acknowledgements remain separately identified in the historical evidence. [Hedera evidence](../COSMIC%20ORM/HEDERA_PUBLIC_SOURCE_STATUS.md) · [Real shipping-browser CI 47492167478](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47492167478). Sandy (GPT)

The earlier hosted SOLID and IPFS cohorts still need the isolated target and access to their original prepared owner sessions and receipts for historical paired-browser verification. Preserve their saved records. EOSIO and TON met track 9 acceptance with fresh, exact original-owner cohorts on the owned CI runner. Their earlier hosted cohorts are retained separately. [SOLID and IPFS evidence](../COSMIC%20ORM/PROVIDER_CQL_AND_SANDBOX_STATUS.md) · [EOSIO and TON CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47488339206). Sandy (GPT)

IPFS completed Track 9 on an isolated native Kubo runner with fresh original-owner private browser pairing and exact SQLite and Neo4j replicas. The historical hosted IPFS cohort is retained under the original evidence above. [Real shipping-browser CI 47595877254](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47595877254). Sandy (GPT)

SOLID completed Track 9 on the pinned Community Solid Server with fresh original-owner private browser pairing and exact SQLite and Neo4j replicas. The earlier hosted cohort remains separately identified. [Real shipping-browser CI 47597067870](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47597067870). Sandy (GPT)

Solana’s original browser owner and exact copy IDs are recorded. The isolated target must preserve those copies so engineering can read them back as that owner on SQLite and Neo4j. The earlier HTTP cohort’s replica receipt covers different copies. [Solana evidence](../COSMIC%20ORM/SOLANA_PUBLIC_ACCOUNT_QUERY_STATUS.md). Sandy (GPT)

Base and Avalanche also need access to their original prepared owners and two saved copies each on the approved isolated target. The ledger lists the historical protected session and save journals, but their directories are absent from the available checkouts. [Base MVP](../COSMIC%20ORM/BASE_CQL_MVP.md) · [Avalanche MVP](../COSMIC%20ORM/AVALANCHE_CQL_MVP.md). Sandy (GPT)

## COSMIC phase 2: cloud-only providers need test accounts - 2026-12-02 (COSMIC session)

- Context: these providers implement CQL or native import in source, but they only run against a hosted service, so native CI acceptance needs a free or test account and API key: LanceDB Cloud, Zilliz, Snowflake, Redshift, Databricks, MotherDuck, Tigris, Vercel KV, Pinata, Cloudinary, ENS (mainnet RPC key), The Graph and Blockscout (API keys).
- What you need to do: for any you want covered, create a free or test account and put its key in a GitHub Actions secret named `OASIS_<PROVIDER>_TEST_KEY` (never in git), then tell the COSMIC session the secret names.
- Unblocks: native CQL cells for those providers on track 3.

## PROVIDER-COMPLETENESS-ACCOUNTS-2026-12-02 - Accounts and keys that real end-to-end tests need (provider completeness track)

Status: open, 2 December 2026. Not urgent: these providers keep their implemented methods but cannot get a passing CI end-to-end test until a test account exists. Engineering continues with providers that have local engines meanwhile. Never paste the keys in chat; add them as GitHub Actions secrets in the OASIS repo.

1. Livepeer Studio: create a free account at https://livepeer.studio, make an API key, and add it as the secret `LIVEPEER_STUDIO_API_KEY`. Needed for LivepeerOASIS SaveHolon/SaveHolons (asset and stream creation) tests.
2. Lens (v2 / Lens API): a test profile on the Lens testnet with an API access token, added as `LENS_TESTNET_ACCESS_TOKEN`. Needed for LensV2OASIS SaveHolon/SaveHolons tests.
3. Waku needs nothing from you: CI runs a local nwaku node container (its test now passes).
4. Discord: create a bot in the Discord Developer Portal, invite it to a test server, and add its token as the secret `DISCORD_TEST_BOT_TOKEN` (plus the test server's channel id as `DISCORD_TEST_CHANNEL_ID`). Needed for DiscordOASIS avatar-detail and message tests.
5. Privy: create a Privy app (dashboard.privy.io) for testing and add its app id and app secret as `PRIVY_TEST_APP_ID` and `PRIVY_TEST_APP_SECRET`. Needed to implement and test PrivyOASIS avatar methods against Privy's real user API. The same app also unblocks PrivyServerWalletsOASIS: its new Guid/email methods have an integration test (PrivyServerWalletsOASIS.IntegrationTests, added 2026-12-05 by Atlas (Claude)) that creates and deletes a throwaway user with these two secrets.

## GitBook docs are stale: re-point its GitHub sync (added 2026-12-04, open)

Context: https://oasis-web4.gitbook.io/oasis-web4-docs still says "50+ providers", shows 2017-2025 milestone ranges and a "Last Updated: December 2024" status page, and its docs badge points at the old `max-build2` branch. The repo docs now say 238 provider projects, 531 MCP tools and the correct timeline (designed 2018, development 2019, alpha October 2020, v2.1 May 2022).
Steps: in GitBook, open the space's Integrations > GitHub Sync and point it at `NextGenSoftwareUK/OASIS`, branch `master`, root `Docs/`. Then resync.
Why it needs you: only the GitBook space admin can change the sync source.

## lumina-j5-bootstrap licence wording (added 2026-12-04 by Docs Auditor (Claude), open)

Context: `lumina-j5-bootstrap/README.md` says the project is MIT-licensed and links to a `LICENSE` file that does not exist in that folder. The repository root `LICENSE` is the HoloSource License v1.1.
Decision needed: is lumina-j5-bootstrap MIT (then add an MIT `LICENSE` file to the folder) or covered by HoloSource (then the README line should point to `../LICENSE`)? I have not changed it because it is a licensing decision.
## SECURITY: rotate leaked secrets - 2026-12-04 (security audit session)

- Context: the security audit found live secrets committed in `Providers/Network/TestProjects/NextGenSoftware.OASIS.API.Providers.TelegramOASIS.TestHarness/OASIS_DNA.json` and avatar wallet files in `ONODE/NextGenSoftware.OASIS.API.ONODE.WebAPI/wallets*.json`. They are removed from the current tree on branch `security/audit-2026-12-04` but remain in git history (no history rewrite without your OK).
- What you need to do:
  1. Rotate the MongoDB Atlas user `OASISWEB4` password (oasisweb4 cluster), then update Railway `OASIS_DNA_JSON` and anywhere else it is used.
  2. Revoke/regenerate the Telegram bot token (bot id 7927576561) in @BotFather and update deployed config.
  3. Treat the wallets in the committed `wallets*.json` files as compromised: move any funds and stop using them.
  4. Decide whether to purge these from git history (needs a force-push of shared branches).
- Details: `Docs/WIP/Security/AUDIT_2026-12-04.md`.
- Status: closed 2026-12-05. David's decision (relayed by the Tech Lead session): these secrets are old, so no rotation is needed and history will not be purged. Removed from the current tree only.

## SECURITY: old tokens found in git history - 2026-12-05 (security audit session (Claude))

- Context: a full-history gitleaks scan found credentials in files that are no longer in the tree (history only): GitHub personal access tokens in `TimoRides/quick-push.sh`, `SmartContractGenerator/ScGen.UI/GITHUB_TOKEN_SETUP.md` and `UniversalAssetBridge/contract-generator-ui/GITHUB_TOKEN_SETUP.md`; Paystack secret keys in TimoRides scripts and `Docs/Strategic/TimoRides_Paystack_FIAT_Integration.md`; Google API keys in TimoRides `.env` files. Dates Nov 2025 to Oct 2026. Submodule scans (2026-12-05) added: a Pinata API key, secret and JWT in OASIS-ONODE-Core history (`STARNETManagerBase.Publish.Build.cs`, Aug 2026) and a CoinGecko demo API key in OASIS-API-Core history (`CoinGeckoExchangeRateService.cs`, Aug 2026).
- What you need to do: in GitHub Settings > Developer settings > Personal access tokens, delete any token you no longer recognise or use (the repo is public, so treat them as exposed). In the Paystack dashboard, roll the secret key if a live key was ever used in those files. Restrict or delete old Google API keys in the Cloud console. Revoke the Pinata key in the Pinata dashboard and regenerate the CoinGecko demo key if they are still in use. If these are as old as the earlier Atlas/Telegram secrets and you decide no action is needed, say so and this entry will be closed.
- Details: `Docs/WIP/Security/AUDIT_2026-12-04.md` (third pass). The CI report is the `gitleaks-report` artifact of run 47474004982 (redacted).
- Status: open.

## OPORTAL Founder activation and resend fixture

20 December 2026, Mike (GPT). **Service credential binding complete.** A dedicated development WEB4 Wizard was created and independently authenticated. The four TEST settings were updated solely in the dedicated Founders dev Vercel project, whose only domains are dev domains. The exact dev revision was redeployed READY. Activation, email and durable expired-link resend remain engineering work. [Dev deployment](https://vercel.com/oasis-team/nft-founders-landing-page-dev/dpl_6hcR4dri7m6fRtx1K4nFtuDW4V7p). Dev owner mail is now routed only to the Resend simulated-delivery sink. The new paid test order is in mint_unknown after a deterministic missing buyer-wallet link refusal; no finalized wallet activity was found. A dev admin must authorize retry of that exact order after the existing wallet-link repair deploys and its mint lock expires. The current admin credential is a non-readable Vercel Secret; Mike has preserved the paid order.

## OPORTAL Settings password-reset email fixture

Closed for hosted breadth, 2026-12-06, Mike (GPT). The exact shipping Settings action delivered one native development reset email to the connected owned inbox. The exact link served the development reset form. [Hosted delivery evidence](../OPORTAL/Evidence/OPORTAL_HOSTED_SETTINGS_RESET_DELIVERY_2026-12-06.md) The separate isolated CI receipt covers token issuance.

## OPORTAL subscriber warning email fixture

Open 2026-12-06, Mike (GPT). Provide an isolated WEB4 email-delivery configuration and an approved owned inbox for the subscriber Usage action Email current warnings. Only send to the approved mailbox. The native service exposes the action when usage email is enabled and its delivery provider is configured. Isolated CI verified warning preferences and the exact enabled send action, including a durable acknowledgement from the real Resend test sink. The remaining owner input applies to hosted delivery into an approved mailbox. [Isolated send evidence](../OPORTAL/Evidence/OPORTAL_ISOLATED_USAGE_WARNING_EMAIL_2026-12-06.md) [Native preferences evidence](../OPORTAL/Evidence/OPORTAL_ISOLATED_SUBSCRIBER_WARNING_PREFERENCES_2026-12-06.md)

## OPORTAL fresh checkout and sandbox invoice fixtures

Open 6 December 2026, Mike (GPT). The existing dev WEB4 deployment and Stripe Sandbox are already verified for catalogue pricing, existing paid plan switching, billing portal access, subscriber invoice documents, and period-end cancellation and restoration. David confirmed separation of the development database. The authorized dev account was restored to active Bronze. [Hosted billing receipts](../OPORTAL/Evidence/OPORTAL_HOSTED_DEV_PLANS_AND_BILLING_2026-12-06.md)

An existing spare dev avatar passed the four checkout actions without requiring signup. The separate personal and application overage invoice fixtures remain open. [Checkout evidence](../OPORTAL/Evidence/OPORTAL_HOSTED_STRIPE_SANDBOX_CHECKOUT_2026-12-06.md)

20 December 2026, Mike (GPT). **Sandbox credential and account setup complete.** The verified dev Stripe Sandbox key, fresh disposable test avatar and pooled Bronze app credentials are bound to protected CI secrets. App ownership was independently verified. The remaining four invoice actions need the two controlled settled overage statements, an engineering fixture task. [Checkout provisioning CI](https://github.com/NextGenSoftwareUK/OPORTAL-JS/actions/runs/50597035612).

## OPORTAL WEB6 chat and image acceptance

16 December 2026, Mike (GPT). Dev WEB6's OpenAI account lists GPT Image 2.6 Flare, now selected in OPORTAL. At medium quality, OpenAI estimates $0.04347 in image output for 1024×1024 and $0.03396 for 1536×1024 or 1024×1536, plus prompt input. WEB6 charges an approved flat unit per model, size and quality. Approve those three dev unit rates and a bounded generation allowance. [OpenAI output cost estimator](https://developers.openai.com/api/docs/guides/image-generation#calculating-costs)

Open 2026-12-06, Mike (GPT). Provide an approved WEB6 image-generation configuration and permitted test limits for OpenAI or Stability. Use the service secret store and record the approved test models or limits without recording credentials. The current portal already renders the real WEB6 catalogue, memory, orchestration and reasoning agent data. A positive image-generation call through either gateway needs that approved environment. The hosted authenticated catalogue returned all 35 OpenServ entries with positive rates and no Free-tier or zero-rate entry. [Hosted catalogue evidence](../OPORTAL/Evidence/OPORTAL_HOSTED_WEB6_OPENSERV_AVAILABILITY_2026-12-06.md) The Open billing settings action from the real hosted Chat consent notice passed and loaded Usage. Hosted chat now passes on the spare Bronze avatar with both requests metered within its allowance. Image generation remains open. [Hosted chat evidence](../OPORTAL/Evidence/OPORTAL_HOSTED_WEB6_CHAT_ALLOWANCE_2026-12-06.md) With credentials absent, native completion returned provider unavailable (HTTP 503) before exposing the notice. [Isolated WEB6 CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47607759996)

## OPORTAL hosted OpenSea collection handoff

Closed for the public link on 6 December 2026, Mike (GPT). The exact shipping control opened the public collection and the interactive browser rendered the collection heading and item count. The Windows and Linux CI outcomes remain recorded as timeouts. [Browser evidence](../OPORTAL/Evidence/OPORTAL_HOSTED_WINDOWS_OPENSEA_FOLLOWUP_2026-12-06.md)

## OPORTAL public dev sandbox aliases

14 December 2026, Mike (GPT). Confirm the intended public dev sandbox domains for Web4Site and Web6Site and publish their Vercel-provided DNS records in the authoritative DNS zone. The configured `sandbox.web4.oasisomniverse.one` and `sandbox.web6.oasisomniverse.one` returned DNS ENOTFOUND, as did `dev.web4.oasisomniverse.one`. Their branch-preview URLs require Vercel sign-in. OPORTAL currently opens the public WEB4 and WEB6 sandbox pages from both portal environments. Agent work after the alias change is to wire the environment-specific URLs and verify both configurations in the browser. [Hosted sandbox evidence](../OPORTAL/Evidence/OPORTAL_HOSTED_SANDBOX_LINKS_2026-12-14.md)

## OPORTAL desktop email handoffs

20 December 2026, Mike (GPT). Both hosted browser contact controls passed their exact generated mailto recipient and Enterprise subject in desktop Edge after real sign-in. The Tech Lead accepted URI validation for these actions. [Focused CI](https://github.com/NextGenSoftwareUK/OPORTAL-JS/actions/runs/50597361556).

**Closed for functional breadth, 20 December 2026, Mike (GPT).** No owner action is required for Settings Contact Support and Enterprise Contact Sales. Native mail-client handoff is outside the automated browser contract; no messages were sent. [Hosted functional evidence](../OPORTAL/Evidence/OPORTAL_HOSTED_FUNCTIONAL_BREADTH_2026-12-20.md).

## OPORTAL NFT Last Sale explorer

Closed 6 December 2026, Mike (GPT). The canonical public explorer rendered the exact archived signature as Success and Finalized. [Paired browser evidence](../OPORTAL/Evidence/OPORTAL_NATIVE_NFT_LAST_SALE_COPY_2026-12-06.md)

## OPORTAL NFT Devnet catalogue fixture

Closed 6 December 2026, Mike (GPT). The spare dev avatar had a populated WEB4 Collection field. The exact portal link reached the real OASIS Founders Collection mint on Solana Devnet. [Hosted NFT evidence](../OPORTAL/Evidence/OPORTAL_HOSTED_NFT_DEVNET_EXPLORER_2026-12-06.md)

## OPORTAL NFT on-chain metadata storage

Open 2026-12-06, Mike (GPT). Identify the approved WEB4 CI profile that prepares Solana for holon persistence for Store NFT Metadata On-Chain. The NFT mint manager uses the chain provider for metadata storage even when an external JSON URL is supplied. [Native dependency trace](../OPORTAL/Evidence/OPORTAL_NFT_ONCHAIN_METADATA_STORAGE_GATE_2026-12-06.md) The isolated private-ledger browser submitted the exact visible toggle. WEB4 rejected the selected provider during metadata persistence. The existing off-chain NFT metadata and delivery checks have separate passing receipts. [Native admission CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47613389792)

## OPORTAL HyperDrive read-through cache availability

- 20 December 2026, Mike (GPT). **Hosted functional verification passed.** The combined cache and idle fix landed in Development and the shipping portal saved, read back and restored all three cache controls. Full browser CI approval is held by the runner-access issue above. [WEB4 image CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49782094692) · [Hosted receipt](../OPORTAL/Evidence/OPORTAL_HOSTED_FUNCTIONAL_BREADTH_2026-12-20.md).

## OPORTAL production My Avatar entry

Promote a portal build that includes the existing /avatar alias fix (add32be) to oportal.oasisomniverse.one through the normal production release process. Production currently serves the standalone Avatar page at this path and returns signed-out visitors to the landing page. Both the feature card and footer link reach Beam In on the hosted dev alias. After promotion, verify that /avatar redirects to /avatar-popup, /avatar/ still serves the standalone page, and both landing links reach Beam In. [Hosted browser proof](../OPORTAL/Evidence/OPORTAL_HOSTED_LANDING_NAV_2026-12-04.md)

## CI-RUNNER-CAPACITY-2026-12-05: more CI runner capacity (decision, paid)

- 2026-12-13 — Mira (GPT) observed the normal Development pipeline still queued 31 minutes after publishing, while the separate public-chain workflow had started and the provider and API surface jobs had passed. [Main pipeline 49111990736](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49111990736) · [Public-chain workflow 49111990556](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49111990556)

**Status:** open, waiting on David's decision (5 December 2026).

**Track 4, 13 December 2026.** QuickNode Solana, Onion, Ankr Celo, signed Holochain and current ZKsync OS passed real-engine CI. Provider CI remains queued for later scopes. Keep the existing runner-capacity decision open. [CI 49090695264](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49090695264) · [CI 49089324634](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49089324634) · [CI 49092038897](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49092038897) · [CI 49093580424](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49093580424) · [CI 49093580425](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49093580425) — Mira (GPT)

**Context:** the team stalls while CI jobs queue for free GitHub-hosted runners (for example harness run 47478478253 sat queued for hours). The GitHub API limit problem is separate and is fixed by the no-polling rule.

**Options:**
- **Standard GitHub runners (now):** free for public repositories, but concurrency is capped, so jobs queue.
- **Larger GitHub runners:** about $0.012 a minute for 4-core Linux, up to about $0.25 a minute for 96 cores. Always billed, even on public repositories, and the included minutes don't apply. At about 3,000 runner-minutes a day on 4 cores, that's about $36 a day, roughly $1,100 a month.
- **Self-hosted runner on a rented server (recommended):** GitHub charges nothing (the announced $0.002 a minute fee was postponed). A rented server with 4–16 cores costs about $15–60 a month. It's a fixed cost, it keeps the load off David's PC, and it adds capacity alongside the free runners.
- **Not recommended:** a self-hosted runner on David's PC, because it brings back the disk and slowdown problems.

**Steps if approved:** David picks a provider and opens the account (paid, so only he can). The Tech Lead then installs the GitHub Actions runner in a container on it, registers it with a repository runner token, labels it `oasis-self-hosted`, and points the heavy provider workflows at it, keeping the hosted runners as well.

**Sources:** https://resources.github.com/actions/2026-pricing-changes-for-github-actions/ and https://docs.github.com/en/enterprise-cloud@latest/billing/reference/actions-runner-pricing


## PLANOASIS-RETIRE-OR-REWRITE-2026-12-05 - Decide whether to retire PLANOASIS (provider completeness, Atlas (Claude))

Status: closed 2026-12-05 - David (via Tech Lead): "PLAN is fine"; no rewrite, no retirement. Do not re-ask.

Context: PLANOASIS calls REST APIs that do not exist (api.plan-systems.org does not resolve, api.plan.network does not answer; found by the TestHarness session, ledger entry "PLANOASIS: closed without a harness"). PLAN never had a REST API: its node (github.com/plan-systems/plan-pnode, last commit October 2019) speaks gRPC (RepoGrpc / VaultGrpc in plan-protobufs, last commit September 2022), and its core library repo plan-core has been deleted from GitHub (only old v0.0.x/v0.1.x copies survive on the Go module proxy). The project looks abandoned.

Recommendation: retire PLANOASIS from the provider catalogue (same as the Zapper finding), because a rewrite would target a dead network with no running nodes. The alternative is a gRPC rewrite built against the archived plan-core v0.0.3 from the Go proxy, with a pnode started in CI; that is several days of work for a provider nobody can use.

Decision: keep PLANOASIS as it is.

Track 4 records the retained REST adapter as a cited native and virtual scope exclusion. The PLAN reference service publishes the Repo gRPC API. — Mira (GPT) [Official PLAN pnode API](https://github.com/plan-systems/plan-pnode#about)

## READYPLAYERME-CLOSED-2026-12-05 - Ready Player Me shut down; retire or re-point ReadyPlayerMeOASIS (provider completeness, Atlas (Claude))

Status: open, 2026-12-05.

Context: Netflix bought Ready Player Me in December 2025 (https://techcrunch.com/2025/12/19/netflix-acquires-gaming-avatar-maker-ready-player-me/). Its public avatar creator and developer APIs went offline on 31 January 2026 (https://learn.framevr.io/blog/rpm-closure). ReadyPlayerMeOASIS calls that API, so it cannot work and its 7 remaining stub methods cannot be implemented against a live backend.

Recommendation: retire ReadyPlayerMeOASIS from the provider catalogue, or re-point it to another avatar service (for example Avatar SDK) if you want a 3D-avatar provider.

What I need from you: "retire RPM", "re-point RPM to <service>", or "keep RPM as is".

## RESERVOIR-CLOSED-2026-12-05 - Reservoir NFT API shut down; retire or re-point ReservoirOASIS (provider completeness, Atlas (Claude))

Status: open, 2026-12-05.

Context: Reservoir announced in April 2025 and carried out on 15 October 2025 the shutdown of its NFT API (https://crypto.news/reservoir-infra-provider-for-coinbase-and-metamask-shuts-down-nft-services/). ReservoirOASIS calls that API, so none of its methods can work.

Recommendation: retire ReservoirOASIS, or re-point it to a live NFT market data API (for example OpenSea or Alchemy NFT API).

What I need from you: "retire Reservoir", "re-point Reservoir to <service>", or "keep Reservoir as is".

## TRONGRID-READER-KEY-2026-12-05: free TronGrid API key for TRON native CQL in CI (added by Cosmo (Claude), open)

**Context:** TRON's native CQL test reads three solidified mainnet blocks through TronGrid. From GitHub's shared runner IPs the anonymous API returns 429 (Too Many Requests) on every run (runs 47484179236 and 47487400790), so TRON can't go green. The source already supports a dedicated reader key (`TronPublicHeaderMetadataSource.FromAuthenticatedJson`); no code change is needed for the key itself.

**Steps:**
1. Sign in at https://www.trongrid.io/ and create a free API key (read-only; no payment or wallet needed).
2. Add it to the OASIS repository as the Actions secret `TRONGRID_API_KEY` (Settings > Secrets and variables > Actions). Never paste it in chat or a file.
3. Nothing else: the public-chain workflow and the TRON test already read `TRONGRID_API_KEY` (passed to the TRON job only, masked, wired 2026-12-06), so the next run uses it.

**Why:** TRON is one of the 240 providers in track 3 and is otherwise ready. Status: open, 2026-12-05.

## TRACK5-BLOCKCHAIN-TEST-KEYS-2026-12-06: keys and endpoint decisions for the new Blockchain/Network integration tests (added by Warp (Claude), open)

**Context:** the new IntegrationTests projects fail with a clear message (never skip) when a key is missing. Causes found 2026-12-06:
- Test-wallet keys missing: Fhenix, ImmutableZkEVM, Ronin (`OASIS_<NAME>_PRIVATE_KEY`, a throwaway testnet key funded by nobody).
- API keys missing: Ankr, Covalent, DuneAnalytics, Goldsky, Nansen, QuickNode, Zapper, MoralisStreams, Pimlico, Tenderly.
- Dead public endpoints (no key helps): Gelato (`api.gelato.digital` no longer resolves), Reservoir (host gone), Biconomy (timeout), ZeroDev (404), Fhenix Helium testnet RPC (unreachable), Subquery default project (404).
- External outages, retry later: Chainflip quote (503 maintenance), Synapse bridge quote (500).

**Steps:** add keys you are happy to create as Actions secrets; for each dead endpoint say "retire", "re-point to <service>" or "keep".
**Why:** track 5/test-gap coverage. Status: open, 2026-12-06.

Update 2026-12-06 (Warp (Claude)): checked replacements. Gelato's legacy host api.gelato.digital no longer resolves; Gelato's current Relayer API is JSON-RPC at https://api.gelato.cloud/rpc with an `X-API-Key` header (docs.gelato.cloud), a different API from the one GelatoNetworkOASIS wraps, so re-pointing needs a rewrite and a Gelato key. Fhenix Helium (`api.helium.fhenix.zone`) and its successor Nitrogen (`api.nitrogen.fhenix.zone`) both fail to connect from here. Say "re-point Gelato to the new Relayer API", "retire", or "keep".

Update 2026-12-06 (Warp (Claude)), keyless-replacement search for the dead endpoints: none found. Gelato's new Relayer API needs an `X-API-Key`; Biconomy and ZeroDev bundlers are project-key gated; Reservoir's host is gone and its successors need keys; Fhenix Helium and Nitrogen RPCs refuse connections; SubQuery's old `api.subquery.network/sq/subquery/subql-starter` returns 404 and I found no public keyless project URL (the OnFinality sample also 404s). So these stay on this list: a free key for Gelato, Biconomy, ZeroDev (then the rewrite for Gelato is mine), or a "retire" decision.

Update 2026-12-06 (Warp (Claude)), new dead endpoints found by the Identity/AI/Maps integration tests: Galadriel devnet (`devnet.galadriel.com` does not resolve), ReadyPlayerMe (`api.readyplayer.me` does not resolve) and The Sandbox (`api.sandbox.game/v1` returns 404). No keyless replacement is known. Say "retire", "re-point to <service>" or "keep" for each.

## PROVIDER-TEST-KEYS-2026-12-06: keys for the key-gated Maps and Oracle provider tests (added by Warp (Claude), open)

**Context:** GoogleMaps, HEREMaps and OracleObjectStorage now have unit tests and harnesses; their integration tests and harness runs fail with a clear message until real accounts are provided. Existing GoogleMaps and HEREMaps live tests already read the same variables.

**Steps:** add Actions secrets (never paste them in chat): `OASIS_GOOGLE_ROUTES_API_KEY` (Routes, Places (New) and Geocoding APIs enabled), `OASIS_HERE_ROUTING_API_KEY` (HERE Routing v8 and Geocoding & Search), and an Oracle Cloud test tenancy API key for OracleObjectStorage (tenancy, user, fingerprint, private key, region, namespace, bucket). Free tiers exist for Google and HERE.
**Why:** provider test coverage (every provider has unit, integration and harness tests). Status: open, 2026-12-06.
## STORY-API-KEY-2026-12-06 - Story Protocol API key to repair StoryProtocolOASIS (provider completeness, Atlas (Claude))

Status: open, 2026-12-06.

Context: StoryProtocolOASIS calls https://api.storyprotocol.xyz/api/v3/ipassets, which does not resolve. Story's docs now list the Protocol API as POST /assets (v3 and v4; production base https://api.storyapis.com/api/v4, header X-Api-Key, filter in `where` with ipIds, owner address or token contract, paging in `pagination`). Without a key every route answers 404 or "Missing Authentication Token", so the live request and response shapes cannot be checked, and I will not write them from guesses.

What I need from you: create a free Story API key (https://docs.story.foundation, API reference, "Get an API key") and add it as the GitHub Actions secret `STORY_API_KEY` in the OASIS repo (never paste it in chat).

Then I re-point the provider, port the reads to POST /assets, and add a CI test that reads real IP assets. Lit (api.litprotocol.com) and LensV2 (api-v2.lens.dev) are dead the same way; see Docs/WIP/Provider-Completeness/WORK_LOG.md.

## ZAPPER-CLOSED-2026-12-06 - Zapper API wound down; retire or re-point ZapperOASIS (provider completeness, Atlas (Claude))

Status: answered 2026-12-06 - David (via Tech Lead): retire dead services. ZapperOASIS removed in PR 554; no Railway key refers to it.

Context: Zerion's migration guide (https://developers.zerion.io/migrate-from-zapper.md) says Zapper wound down all of its services on 3 August 2026, including the GraphQL API at build.zapper.xyz. This agrees with what I see: api.zapper.xyz and public.zapper.xyz both return HTTP 525 today, and Zapper's docs return 403 to automated reads. The Tech Lead's suggestion to port ZapperOASIS to the GraphQL API therefore cannot work. Zerion is a competitor, so this rests on one third-party statement plus the dead endpoints.

Recommendation: retire ZapperOASIS, or re-point it to Zerion (REST, HTTP Basic auth, 40+ EVM chains and Solana, same wallet balances, positions and NFTs) which needs a Zerion key from https://dashboard.zerion.io.

What I need from you: "retire Zapper", "re-point Zapper to Zerion" (and a Zerion key), or "keep Zapper as is".

## LIVEPEER-STUDIO-RETIRED-2026-12-06 - Livepeer Studio shut down; retire or re-point LivepeerOASIS (provider completeness, Atlas (Claude))

Status: open, 2026-12-06.

Context: https://livepeer.studio/api/asset, /api/stream and /api/user/me all return HTTP 410 with the message "Livepeer Studio has been retired. This API is no longer available." The site itself says Livepeer Studio shut down in December 2026 and that stored video and account data were deleted. LivepeerOASIS calls exactly those routes, so none of its methods can work.

Recommendation: retire LivepeerOASIS, or re-point it to the Livepeer network directly (Livepeer's own docs now describe the network, Streamplace and gateways rather than a hosted REST API, so this needs a design decision and likely a different provider shape).

What I need from you: "retire Livepeer", "re-point Livepeer to <service>", or "keep Livepeer as is".

## TRACK5-REMAINING-HYPERDRIVE-CELLS-2026-12-06 (Warp (Claude))
- Context: the HyperDrive matrix shows 408/411 proven. The providers still outside it (see REMAINING_PROVIDER_ELIGIBILITY_2026-11-29.json) have no free local engine, so CI cannot prove them.
- Need an account or hosted service (David): Algolia, BigQuery (real project; the emulator reports no DML row counts), Cloudinary, Databricks, MotherDuck, Redshift, Snowflake, Xata, OracleObjectStorage (OCI), Pinata, Discord, PLAN. Existing entries above hold the concrete steps for each; this line only records that track 5 is waiting on them.
- Not storage providers (no HyperDrive cells apply): Web3Core, HoloOASIS.Desktop, HoloOASIS.Edge, EdgeSQLite, EAS, CloudflareOASIS and ThreeFold (controlled-only), Farcaster, Lens, LensV2, Loom, StoryProtocol, Polybase (no record store).
- Status 2026-12-06: open; engineering side done.
## GALADRIEL-DEVNET-GONE-2026-12-06 - Galadriel devnet does not exist; retire or re-point GaladrielOASIS (provider completeness, Atlas (Claude))

Status: answered 2026-12-06 - David (via Tech Lead): retire dead services. GaladrielOASIS removed in PR 554; no Railway key refers to it.

Context: devnet.galadriel.com does not resolve (NXDOMAIN from my PC) and fails from a GitHub Actions runner too (workflow provider-endpoint-probe, run 47665057802, where the control endpoint query.main.net.espresso.network answered 200 in the same run). GaladrielOASIS targets that host by default, so none of its methods can work.

Recommendation: retire GaladrielOASIS unless you know the network's current public RPC; I could not find one.

What I need from you: "retire Galadriel", "re-point Galadriel to <RPC URL>", or "keep Galadriel as is".

## API audit: set up trusted publishing for npm and PyPI (API Audit (Claude), 6 Dec 2026)

- Status: waiting on David (you have said yes to both publishes). Neither publish can run until each registry trusts the GitHub workflow; there is no token to create. Context: `Docs/WIP/API_AUDIT_2026-12-06.md`.
- Nothing is published to npm, PyPI or NuGet by the audit.

**1. npm: `@oasisomniverse/mcp-server` (E404 on 13 November for 3.1.2; npm latest is 3.1.0)**

The 404 on publish is what npm returns when the package has no matching trusted publisher. On npmjs.com sign in as the package owner, open the package, then Settings, Trusted publishing, GitHub Actions, and enter:

| Field | Value |
| --- | --- |
| Package | `@oasisomniverse/mcp-server` |
| Organization or user | `NextGenSoftwareUK` |
| Repository | `OASIS` |
| Workflow filename | `publish-mcp.yml` |
| Environment name | leave blank (the job uses none) |

Why `publish-mcp.yml`: the npm publish step is the `publish-npm` job in `.github/workflows/publish-mcp.yml` (it has `id-token: write` and runs `npm publish --access public`). No workflow in the repo calls it with `uses:`; `global-release.yml` does not, so it is not the one to name. If the failed run was started through another workflow that calls `publish-mcp.yml`, npm validates the top-level (calling) workflow instead, and that filename would be the one to enter. Check the failed run's "Run" header: whichever workflow file is shown at the top is the name. A package can have only one trusted publisher.

Then re-run `publish-mcp.yml` (workflow dispatch, version 3.1.2, publish on).

**2. PyPI: `oasis-web6` (never published; 404)**

On pypi.org, sign in, open Your projects, Publishing (https://pypi.org/manage/account/publishing/), and under "Add a new pending publisher" choose GitHub and enter:

| Field | Value |
| --- | --- |
| PyPI Project Name | `oasis-web6` |
| Owner | `NextGenSoftwareUK` |
| Repository name | `OASIS` |
| Workflow name | `publish-web6-python.yml` |
| Environment name | `pypi` |

Then in GitHub create the environment `pypi` for `NextGenSoftwareUK/OASIS` (Settings, Environments, New environment; add yourself as a required reviewer if you want an approval click). Run Actions, "Publish WEB6 Python SDK (oasis-web6)", with **publish** ticked. The build, tests and `twine check` pass without publishing (run once with publish off). Details: `WEB6/sdk-python/PUBLISHING.md`.

- Optional: publish `@oasisomniverse/web4-api` from SDK `main` if you want the regenerated 856-operation SDK out.
- Optional check: live GraphQL `issueVc` with bad JSON needs a WEB4 bearer for a dev avatar (needs your yes to create one); unit tests already cover it.

## API audit: approve one push to the WEB4 SDK repo (API Audit (Claude), 6 Dec 2026)

- Status: waiting on David. The SDK repo `OASIS-API-Javascipt-Package-WEB4` has a local commit `fe3351c031` on `main` that adds `.github/workflows/endpoint-drift.yml` (checks out the public OASIS controllers and runs `npm test` with `OASIS_CONTROLLERS_DIR`, so endpoint drift fails the build) and `scripts/route-constants.json`. The push was refused by the permission check, so it is not on GitHub yet.
- Steps: in `C:\Source\OASIS-API-Javascipt-Package-WEB4` run `git push origin main`, or tell the audit session "push it". Then one run of `endpoint-drift` should be green.
- Verified locally: 21/21 tests pass with the controllers in a layout like the CI checkout (no private Core submodule).

## COSMIC-NATIVE-CQL-ACCOUNTS-2026-12-06: providers whose native CQL can't be verified without an account (added by Cosmo (Claude), open)

**Context:** native CQL is counted only when CI verifies it against a real backend. Most remaining query sources are keyless or can run in CI. These cannot, as their source needs credentials or a hosted resource of ours:

| Provider | What is needed |
|---|---|
| Databricks | workspace URL and access token |
| MotherDuck | account token (connection string) |
| Redshift | AWS cluster or serverless endpoint (paid) |
| Snowflake | account, user and password (trial or paid) |
| Oracle Object Storage | a public bucket in an Oracle Cloud tenancy |
| TRON | free TronGrid key (see TRONGRID-READER-KEY-2026-12-05) |

**Steps:** decide which of these to open; for each, create the account yourself and add the credential as a repository Actions secret. Never paste it into chat or a file. Anything declined stays uncounted.

**Ceiling:** this lists only providers that already have a CQL query source. Of 240 listed providers, 132 had CQL in source at the last matrix count; providers without a source need engineering first and are not account questions, so the full account-free ceiling is not yet known.

**Not account-blocked:** Zcash (indexer host not recorded), Synapse (public explorer API down), Proof of Humanity, OpenVINO and Cloudflare D1 (owned sandbox runnable in CI), Arweave (gateway rejects CI runners). These stay agent work.

## ANKR-QUICKNODE-KEYS-2026-12-07 - API access for two live tests (Atlas (Claude))

- Status: open, 2026-12-07.
- Context: the live unit tests fail without credentials. Ankr's multichain API now answers 403 without an API key; the QuickNode test requires `QUICKNODE_ENDPOINT_URL`.
- Steps: create a free Ankr API key and a free QuickNode Ethereum endpoint; add them as repository secrets `ANKR_API_KEY` and `QUICKNODE_ENDPOINT_URL`. Do not paste them in chat.
- Why: they are your accounts; Atlas then wires the secrets into CI.
- See also "Ankr native WEB4 CQL access" above (Sandy (GPT)) and the keyed indexer API list: one Ankr key and one QuickNode key serve both.

## RETIRE-MERGE-2026-12-06 - Merge the retired-provider pull requests (provider completeness, Atlas (Claude))

Status: open, 2026-12-06.

Context: Zapper and Galadriel are retired on a branch. The WEB4 API builds with 0 errors. The permission check denied my direct push to Development, so it needs your merge.

Steps: 1) merge https://github.com/NextGenSoftwareUK/OASIS-API-Core/pull/29 into Development with a merge commit (not squash, the OASIS PR pins that commit); 2) merge https://github.com/NextGenSoftwareUK/OASIS/pull/554.

NuGet packages left listed (nothing unlisted or deprecated): NextGenSoftware.OASIS.API.Providers.ZapperOASIS, NextGenSoftware.OASIS.API.Providers.GaladrielOASIS. Tell me if you want them deprecated.
## Algolia native CQL test key - 2026-12-06 - Cosmo (Claude)

- Status: pending. Adds to the existing Algolia access entry; no new account was created.
- Steps: set OASIS_ALGOLIA_APP_ID and OASIS_ALGOLIA_API_KEY (addObject, deleteObject, search) for a test application. Do not paste the key into chat.
- Why: AlgoliaNativeCqlTests cannot run, and Algolia cannot be counted, without it.

## COSMIC X10 hosted run: corrected scope - 2026-12-07 - Cosmo (Claude)

- X10a and X10b are not built, so there is nothing to approve for them.
- X10 would use a new cohort (routing-v3) on hosted dev. The runners delete nothing themselves: the existing sandbox expiry sweep removes demo avatars and their holons. This corrects the earlier wording about deleting 200 documents at the end.
- Limits now in code (Scripts/Sandbox/HostedRunLimits.py): 2 s between calls, 60 calls in total, stop at the first 429, no retries.
- Writes (static code trace; deployed DNA and env not checked): 2 test avatars (Avatar, AvatarDetail), their free subscription and billing audit rows, 1 holon replicated from MongoDB to SQLite and Neo4j with its Cosmic* receipt and outbox rows, and usage or access-log rows if those are switched on.
- Left behind after the expiry sweep (default 24 hours): subscription usage and audit rows, any access-log rows, and possibly Cosmic* replication rows. If avatar deletion fails part way, SQLite or Neo4j copies may be orphaned.
- Faults apply only to the calling test avatar. One inferred exception: if a provider is already in predictive failover, a faulted request could delay its recovery for everyone.
- Status: ON HOLD by the Tech Lead (2026-12-07). Nothing needed from David. Rows left on purpose: subscription, usage, billing, audit, access-log and replication history.

## DEAD-SERVICES-2026-12-06 - Retire Fauna, Reservoir, Defender, Loom and Polybase? (provider completeness, Atlas (Claude))

Status: open, 2026-12-06. This one entry replaces asking per provider. Nothing is removed until you answer, and their methods are skipped meanwhile.

Context and evidence (hosts checked from your PC on 2026-12-06):

- FaunaOASIS: the hosted Fauna service shut down in 2025; db.fauna.com does not resolve. Recommendation: retire.
- ReservoirOASIS: the NFT API was shut down on 15 October 2025 (https://crypto.news/reservoir-infra-provider-for-coinbase-and-metamask-shuts-down-nft-services/); api.reservoir.tools does not resolve. Recommendation: retire.
- OpenZeppelinDefenderOASIS: hosted Defender was retired on 1 July 2026 (https://www.openzeppelin.com/news/defender-sunset-faq). The open-source successors are self-hosted. Recommendation: retire.
- LoomOASIS and BasechainOASIS: LoomOASIS calls api.loom.com, which does not resolve; the Basechain hosts (dappchains.com) do not resolve either. Recommendation: retire both.
- PolybaseOASIS: testnet.polybase.xyz does not answer; I found no shutdown announcement. Recommendation: retire unless you know of a live endpoint.
- ReadyPlayerMeOASIS (added later the same day): Ready Player Me shut its services down on 31 January 2026 after Netflix bought it (https://techcrunch.com/2025/12/19/netflix-acquires-gaming-avatar-maker-ready-player-me/); api.readyplayer.me does not answer. Recommendation: retire.
- LensV2OASIS (added 6 December): the provider calls api-v2.lens.dev, which no longer resolves (lens.dev itself does). Its separate Polygon contract reader still works and would stay. Recommendation: retire the API-backed provider, or ask me to rebuild it on the current Lens API.

Update 2026-12-07 (Atlas (Claude)): your instruction to retire dead services was relayed by the Tech Lead. Retired where I could read the vendor's own notice: Zapper, Galadriel, LensV2, OpenZeppelin Defender (PRs 554 and 561, not merged). Still in place: Ready Player Me and Reservoir (hosts do not resolve, but the vendor announcements could only be seen in search results), Fauna (same), Polybase (no notice found). LoomOASIS is loom.com video, not the Loom Network chain, so the "retire both" advice above is withdrawn pending a check.

What I need from you: "retire all" to remove Ready Player Me, Reservoir and Fauna on unreachable hosts alone, or name the ones to keep.

Same handling as Zapper and Galadriel: the ProviderType value stays, selecting it returns a clear error, and no NuGet package is unlisted.

## PRIVY-TEST-APP-2026-12-07 - Create a Privy test app (provider completeness, Atlas (Claude))

Status: open, 2026-12-07. Replaces step 5 of the earlier accounts list for Privy.

Why: PrivyOASIS avatar load, list and delete are written against Privy's user API (https://docs.privy.io/api-reference/users/get-all) but cannot count as done until they run against a real app. The same secrets unblock PrivyServerWalletsOASIS. Use a new, empty app: the tests create and delete users.

Steps:
1. Sign in at https://dashboard.privy.io and create an app called "OASIS CI test".
2. Open the app's settings (API keys) and copy the App ID and App Secret.
3. At https://github.com/NextGenSoftwareUK/OASIS/settings/secrets/actions add two repository secrets: PRIVY_TEST_APP_ID and PRIVY_TEST_APP_SECRET.
4. Say "done" here. Do not paste the values into chat.

## DISCORD-TEST-BOT-2026-12-07 - Create a Discord test server and bot (provider completeness, Atlas (Claude))

Status: open, 2026-12-07.

Why: DiscordOASIS reads, search, export and import across a server are written against Discord's REST API but cannot count as done until they run against a real server. Use a new, empty server: the tests post messages.

Steps:
1. In Discord, create a server called "OASIS CI test" with one text channel.
2. At https://discord.com/developers/applications create an application, open Bot, and switch on the Server Members and Message Content intents.
3. Under OAuth2, URL Generator, choose scope "bot" with View Channels, Send Messages and Read Message History, open the URL and add the bot to the test server.
4. Copy the bot token (Bot page) and the server id (Developer Mode on, right-click the server, Copy Server ID).
5. At https://github.com/NextGenSoftwareUK/OASIS/settings/secrets/actions add DISCORD_TEST_BOT_TOKEN and DISCORD_TEST_GUILD_ID.
6. Say "done". Do not paste the values into chat.

## LIVE-ENDPOINT-KEYS-2026-12-07 - Add an Ankr API key and a QuickNode endpoint as repository secrets (provider completeness, Atlas (Claude))

- Context: two live provider tests (AnkrOASIS and QuickNodeOASIS unit tests) need a real key or endpoint and must not be skipped. They are tagged RequiresSetting and run only in the workflow "Live endpoint unit tests (Ankr, QuickNode)". Ankr now rejects anonymous requests (403).
- Steps: create a free Ankr account and API key; create a free QuickNode Ethereum endpoint; add repository secrets ANKR_API_KEY and QUICKNODE_ENDPOINT_URL (Settings, Secrets and variables, Actions); then run that workflow once.
- Reason: needs your accounts; I cannot create accounts or secrets.
- Status: open, 7 December 2026.

## The Sandbox developer API access (Atlas (Claude), 2026-12-09)

**Owner action for David.** TheSandboxOASIS has 6 open methods (load/save/delete avatar and holon). The official developer API (https://developers.sandbox.game/api/, REST with GET/POST/PATCH/DELETE) is available only after an access request is approved. Request access for the OASIS team at https://developers.sandbox.game/getting-started and tell the Tech Lead when credentials exist (store them as a CI secret; never in the repo). Without it the provider's read-only claim has no official source and the methods cannot be implemented or recorded N/A. Status: open, 2026-12-09.

## LOOM-READ-FIXTURE-2026-12-05 — Track 4 native metadata access (Mira (GPT))

- 2026-12-13 — Mira (GPT) verified exact public Loom oEmbed metadata in [CI 49094511838](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49094511838). The authenticated workspace request below still requires the approved OAuth credential and video. [Loom Embed SDK](https://dev.loom.com/docs/embed-sdk/api)

Status: awaiting an approved disposable Loom workspace linked to an Atlassian site.

Provide two owner-controlled test videos and enable protected CI access with the documented <code>read_loom</code> toolset. Keep the credential in protected CI settings. The existing OASIS adapter targets a Loom REST endpoint that Atlassian does not publish as an open API. Its supported authenticated route can read video metadata through Atlassian MCP. [Loom open API status](https://support.atlassian.com/loom/docs/does-loom-have-an-open-api/) · [Loom MCP read tools](https://support.atlassian.com/loom/docs/loom-mcp-tools/)

## BLOCKSCOUT-NATIVE-IMPORT-2026-12-12 — Track 4 hosted fixture (Mira (GPT))

Status: awaiting approved Blockscout Pro read access for the Ethereum mainnet fixture. The per-instance endpoint returned HTTP 500 for the two pinned transactions. The Pro route returned HTTP 402 without credentials.

Authorize the existing Universal credential for this scope or provision a dedicated Pro API key. Store the approved value as the protected GitHub Actions secret `BLOCKSCOUT_PRO_API_KEY`. The fixture only reads two exact Ethereum mainnet transaction hashes and verifies native paging and virtual field projection. [Blockscout migration guide](https://www.blog.blockscout.com/switch-to-the-blockscout-pro-api/)

## ALGOLIA-NATIVE-IMPORT-2026-12-12 — Track 4 hosted fixture (Mira (GPT))

Set the repository variable `ALGOLIA_TRACK4_INDEX` to the owned Track 4 fixture index. The live test stopped because that variable was missing. [CI failure](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/48967970076) The CI fixture needs `ALGOLIA_CI_APP_ID`, an index-restricted browse credential in `ALGOLIA_TRACK4_BROWSE_KEY` and the `ALGOLIA_TRACK4_INDEX` repository variable. The fixture expects objects `track4-alpha` and `track4-omega`.

## WEB4 HoloNET SDK default-branch release approval — Mira (GPT)

The API surface check on Development run [49073183522](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49073183522) reads the SDK default branch. The 11 missing HoloNET wrappers are ready in [SDK commit 7d3b606bab](https://github.com/NextGenSoftwareUK/OASIS-API-Javascipt-Package-WEB4/commit/7d3b606bab030f8b2234de84a156c5e134e4140c). The OASIS API surface script passes with that commit. Landing it on the SDK default branch can automatically publish the existing package version 2.4.0, which npm does not currently list. David needs to approve that release or direct the SDK maintainer to land the source without publishing it. — Mira (GPT)

The current API Surface Sync failure [49106253366](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49106253366) confirms the same eleven missing routes. The OASIS gate is pinned to the tested [WEB4 SDK source cb0b4e0dac](https://github.com/NextGenSoftwareUK/OASIS-API-Javascipt-Package-WEB4/commit/cb0b4e0dac7f7270139a49454bd9c889d026ae1a) pending owner approval to update the SDK default branch or release 2.4.0. — Mira (GPT)

## Legacy ZKsync Era Sepolia SSO fixture — Mira (GPT)

- 2026-12-13 — Mira (GPT) needs an approved Era Sepolia archive endpoint if the legacy SSO release must be qualified again. Its verified genesis is still served, but all three pinned v0.4.3 addresses returned empty bytecode at finalized block `0xa41f`. Current ZKsync OS retains its separate verified engine CI. The legacy case is an explicit manual fixture. [Failed legacy CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49106253451) · [ZKsync network details](https://docs.zksync.io/zksync-network/zksync-era/network-details)

## Zilliz native CQL schema decision (decided by the Tech Lead, 2026-12-13) — Cosmo (Claude)

- 2026-12-13 — Decided (Tech Lead, relayed): new Zilliz holon collections carry one extra JSON field `doc_json`, typed CQL compiles to Milvus JSON filters, and collections created without it keep working identity-only until re-created or re-saved. No action is needed from you for new or test collections. If you later want native CQL on an already provisioned Zilliz Cloud `oasis_holons` collection, it must be re-created with the `doc_json` JSON field (or you tell me a migration to run); I have not touched any existing collection. Status: implementation and Milvus CI run in progress on branch `cosmo/zilliz-breadth`.

- 2026-12-13 — Context: Zilliz holds each holon as a JSON string in a VarChar `doc` field, and the provider refuses any collection that has more than its six fixed fields or a dynamic field. Milvus can only evaluate JSON predicates on JSON-typed fields, so typed CQL (Name, metadata comparisons, NOT/OR) cannot run natively. Decision needed: allow one extra JSON field (for example `doc_json`) on the owned `oasis_holons` collection and the matching relaxation in the provider's collection check, or keep Zilliz identity-only. Until you decide, it stays identity-only (recorded in PHASE2_PROVIDER_MATRIX.md). The other hosted-only providers (BigQuery, Snowflake, Redshift, Databricks, Xata, MotherDuck, Cloudinary) are already listed above with the accounts they need.

## Dead-service retire-or-rewrite decisions (Defender, Polybase, Ready Player Me, Reservoir, Lens v2)

Decided 13 Dec 2026: David approved the recommendation (relayed in chat by the Tech Lead session; Atlas (Claude) records it as relayed, not typed in this session). Recommendation per entry: retire from the provider matrix with an official-source N/A reason where the hosted service is gone (OpenZeppelin Defender, Polybase, Ready Player Me, Reservoir); Lens v2 follows the Lens writes entry above and stays open until David supplies the testnet profile key. Carry-out is Atlas's work after the usage window resets. Status: decided, not yet carried out. The testnet keys (Push, Lens) and TheSandbox access remain open for David himself.

## Managed Upstash credentials for WEB4 CQL browser routing

- **Owner:** David. **Status:** Open. **Requested by:** Sandy (GPT).
- Identify an existing approved nonproduction Upstash Redis fixture with permission to use the isolated Track 9 teaching keys. Add its HTTPS REST URL as `UPSTASH_TRACK9_REST_URL` and its REST writer token as `UPSTASH_TRACK9_REST_TOKEN` under OASIS repository **Settings → Secrets and variables → Actions**. These names are reserved for the Track 9 browser fixture. The writer needs permission to write and remove its exact teaching keys and read them with native MGET. Sandy (GPT)
- The prior managed scratch expired. The enhanced browser journey requires the native write synchronization token observed by the shipping adapter. [Earlier Upstash evidence](../COSMIC%20ORM/UPSTASH_CQL_MVP.md) · [Managed write protocol CI 47477527934](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47477527934). Sandy (GPT)
- An owned [disposable managed CI probe](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49224564790) passed automatic provisioning, a causal SET/MGET readback, and acknowledged key deletion with immediate empty verification. The current database rule supersedes automatic provisioning. The action stays open pending an existing approved fixture and a compliant original-owner browser run. Sandy (GPT)

### ZKsync SSO deployment for the current WEB4 sandbox

14 December 2026 UTC. The reviewed SSO v0.4.3 catalogue was on Era Sepolia chain 300. The pinned public RPC now serves chain 312, and all three reviewed addresses returned empty code at its finalized block 43000. Provide an official replacement deployment manifest for the account factory, passkey validator and session validator on chain 312, or identify an approved archive endpoint that still reports chain 300 and serves the reviewed contracts. For a replacement deployment, include each validator’s implementation address. Existing historical qualification is retained. [Official ZKsync testnet migration](https://www.zksync.io/blog/zksync-era-testnet-chain-312). Sandy (GPT)
## WEB6-SANDBOX-TRACK10-DEV-ISOLATION · 14 December 2026

Track 10, Sage (GPT). Hosted isolated desktop CI passed FAHRN agent accounting, vLLM memory/search, and real Judge0 code execution, bringing desktop functionality to 73/75 actions. David’s remaining provider actions are the Telegram Test DC2 bot and user credentials, and the approved OpenServ test SERV credential. [Judge0 CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/50600186886)

- **Owner steps.** Identify the existing approved isolated Development acceptance profile for both origins or designate the protected routing for that profile. Confirm through the deployment or secret store that auth, storage, billing and worker traffic for its disposable avatars stay within the owned fixture. Identify the existing QA entitlement and model credential via protected custody. Reference the existing WEB6 Ask entitlement action when it supplies the same entitlement. Confirm whether the designated disposable profile is intended for scheduled CI and which channel test identity, if any, is approved. Keep credentials in the repository environment or service secret store.
- **Reason and status.** The prior WEB4 CQL runner demonstrates private WEB4/WEB6 startup, but its existing WEB6 helper sets a separate outbox database. Prior OPORTAL isolated browser receipts cover selected features and do not establish the hosted acceptance route. Engineering continues isolated qualification and client work. Hosted authenticated calls are pending confirmation of the approved route.
- **References.** [Track 10 work log](../Web6Sandbox/WEB6_SANDBOX_E2E_WORK_LOG.md), [canonical sandbox](https://web6.oasisomniverse.one/web6-sandbox.html), [WEB4 browser workflow](https://github.com/NextGenSoftwareUK/OASIS/blob/Development/.github/workflows/qualify-web4-sandbox-browser.yml), [prior isolated WEB6 browser receipt](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47598182340).

### STARNET Track 11 OAPP deployment

- Resolved 26 December 2026, Lumen (GPT). The Tech Lead defined Deploy as package publication and a STAR runtime target holon with queued, running, failed and done states. Implementation belongs to Track 11.

### STARNET Track 11 provider access

- Open 26 December 2026, Lumen (GPT). [Pinata preflight](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/52046896618) confirmed the account gateway is restricted but both public and dedicated reads returned HTTP 403. Check [gateway access controls](https://docs.pinata.cloud/gateways/gateway-access-controls) and account limits. Set the OASIS Actions repository variable `STARNET_PINATA_TEST_GATEWAY` to a dedicated test domain that permits HTTPS reads of its own test pins. Keep production restrictions unchanged. No new pins were created. Two earlier pins remain unverified.
- Open 26 December 2026, Lumen (GPT). GitHub declined to start both [Inventory #67 checks](https://github.com/NextGenSoftwareUK/STAR-ODK/actions/runs/51939227179) because of account billing. Restore GitHub Actions billing for STAR-ODK so the scans can run before integration.

### STARNET Track 11 signup email

- Resolved 26 December 2026, Lumen (GPT). [Resend signup](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/51957301275) verified simulated delivery and token redemption. No further credential setup is needed.

### STARNET Track 11 Stripe Sandbox checkout

- Resolved 26 December 2026, Lumen (GPT). [Stripe Sandbox](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/51957304987) passed with test prices and test-card checkout. No further credential setup is needed.

## OIDC-CLIENTS-2026-12-14 - Register the OAuth clients in the live DNA (Security audit 3 (Claude))

Status: waiting on David, 14 December 2026. Code is on branch `security/oidc-signin-checks` (not merged yet).

`/oauth/authorize` and `/oauth/token` now serve only the clients listed in `OASIS.Security.Oidc.Clients`. Every DNA template ships with an empty list, so OAuth sign-in stays closed until a client is listed. No OASIS app, site, portal or SDK sample in our repositories uses these endpoints (checked 14 December 2026): they sign in with `/api/avatar/authenticate`, which this change does not touch. Only external apps (the HERZ apps) could be using OAuth.

Do these in order on the WEB4 service in Railway, dev first and then production:

1. Before deploying the branch, open `OASIS_DNA_JSON` and look at `OASIS.Security.Oidc.Enabled`.
   - `false`, or no `Oidc` section: nothing to change. Deploy as normal and stop here.
   - `true`: do step 2 before you deploy, or every app that signs in through OAuth stops working.
2. Only when `Enabled` is `true`: ask the HERZ team which apps use "Login with OASIS". For each one add an entry to `OASIS.Security.Oidc.Clients`:
   - `ClientId`: the client id the app sends.
   - `Name`: the app's name.
   - `RedirectUris`: every callback URL the app uses, one per environment, exactly as the app sends it (https; http only for localhost; no `#`).
   - `ClientSecretSha256`: for an app with its own server (it keeps a client secret), the lower-case hex SHA-256 of that secret. Leave it empty for a browser or mobile app; that app must use PKCE (S256).
   Also add `"AuthorizationCodeLifetimeSeconds": 60`. Leave `Issuer` as it is (WEB4 checks every access token against it). `AccessTokenLifetimeSeconds` is no longer read, so you may delete it. Never put a client secret itself in the DNA or send it to an agent; only its SHA-256.
3. Deploy the branch.
4. Tell the HERZ app owners what changed for them: the app signs the avatar in to OASIS first and calls `/oauth/authorize` with that OASIS token; errors come back to the app's redirect URI with its state; the access token from `/oauth/token` is a normal WEB4 session token; there is no `id_token`, so the app reads the user from `/oauth/userinfo`. `Docs/OASIS-Avatar-SSO-HerzID-Integration-Guide.md` describes the flow.

Nothing else in the branch needs a setting. `OASIS.Security.Mfa.Apps` lists the apps whose sign-ins need the second step. When the list is set, a sign-in skips the second step only when it comes from an app that proves who it is (it sends `X-OASIS-App-Id` with its `X-OASIS-App-Key`) and that app is not in the list; a sign-in from no verified app always asks for the second step. PIPER and the WEB4 subscription client already send both headers. STAR beam-in and ignite always check the password.


## WEB7-10-CALLER-AUTH-2026-12-21 - Two settings for the WEB7 to WEB10 signed-in caller change (B23 (Claude))

Status: waiting on David, 21 December 2026. Code is on branch `fix/web7-10-caller-auth` (parent repository, Core, STAR ODK and WEB6 submodules, the four WEB7 to WEB10 SDK repositories and OASISDocsWebsite), not pushed or merged yet. Work log: `Docs/WIP/WEB7-10/CALLER_AUTH_WORKLOG.md`.

1. Railway DNA key (do this before or with the deploy; every service that loads OASIS_DNA_JSON: WEB4, WEB5, WEB6, WEB7, WEB8, WEB9 and WEB10, dev, staging and production). In `OASIS_DNA_JSON` add, inside the `OASIS` section:
   `"Web8": { "AllowDevelopmentMeshEndpoints": false }`
   If a `Web8` section already exists, add only the `AllowDevelopmentMeshEndpoints` key. `false` is also the built-in default, so a service that misses the key still behaves correctly; the key keeps the live DNA in step with the templates. Never set it to `true` on Railway: it lets WEB8 nodes register and relay to plain http and private addresses, which is meant only for a developer's own machine.
2. Decision: a service credential for the WEB9 status metrics. WEB9 used to add node and agent counts from WEB8 `/v1/mesh/nodes` and WEB6 `/v1/reasoning-network/agents` to its status report, but those listings now need a signed-in avatar and WEB9 has no identity of its own, so the counts were dropped (the report keeps reachability and response time). To bring them back, WEB9 needs a read-only service identity that WEB6 and WEB8 accept, for example a service avatar whose token is held in WEB9's DNA, or a shared service key checked by WEB6 and WEB8 for these two read-only count routes. Reply with the option you want; nothing else is blocked on it.

## WEB7-SIGNAL-PURGE-2026-12-23 - Purge the stored WEB7 session data on live (Atlas (Claude))

- Context: WEB7 kept earlier signal-derived values in the saved versions of Ephemeral session records. `fix/web7-10-caller-auth` stops new data being stored; what is already on live stays until purged.
- Steps: after that branch is merged and deployed, say yes to a dry run in the Atlas session (it reads live and only counts), then, having seen the counts, yes to `--apply`. It permanently deletes ended and abandoned Ephemeral session records; this cannot be undone. Script: `Scripts/Web7SignalPurge`.
- Not covered: database backups and any replica in another storage provider.
- 2026-12-24 (Tess, Claude): do not do the dry run until PR 792 is merged. Before it, the script read only public sessions, so its counts were wrong. No record found that it has been run.
- Status: open, 2026-12-23. Script not yet compiled or run.

## TECH-LEAD-2026-12-22 - Open items from the Tech Lead handover (Tech Lead, Claude)
Status: waiting on David, 22 December 2026. Never put secrets in chat or files.

- Say yes in the DNA session for production `OASIS.Email.PasswordResetReturnHosts`.
- Read-only check in Git Bash: `py -3 Scripts/Railway/check_dna_flag.py OASIS.Security.Oidc.Enabled production staging`. Also check `OASIS.Email.OASISWebSiteURL` is plain https in both (the script shows a text value only as "<not a scalar>", so look in Railway). The `OASISWebSiteURL` check is DONE, 24 December 2026 (Tech Lead (Claude), read only): it is https://oportal.oasisomniverse.one, plain https, on all 7 API services in production and staging.
- Admin-merge Core PR 41 and STAR ODK PR 41 (unblocks Warp PR 672).
- Decide whether to resume the paused sessions (Cosmo, Warp, Tess, Atlas, sign-in with OASIS, HoloNET sandbox).
- Provide the Railway edge IP range for the trusted-proxy list, and set the new DNA keys listed in the third security audit report.
- Done 22 December: David said to turn off the "Team keeper (every 20 min)" scheduled task; it is disabled.
- Time-sensitive, by 23 December: read the new private report in OASISDocs (commit b120e79), section "Decide first", items 1 and 2.
- Approve pushing and merging the verified integration branch (tip 65ec1c5a74, local) for a quick release; asked 22 December.
- Before the pipeline branch deploys: set OASIS.Web6.Web6BaseUrl in OASIS_DNA_JSON on every environment, production included (live https://api.web6.oasisomniverse.one, dev https://dev.api.web6.oasisomniverse.one, staging its own). There is no default now; without it the CQL ask route answers 503.
- DONE 22 December 2026 (confirmed by the Tech Lead): OASIS.Security.RecordIdKey (32 random bytes, base64) is set in OASIS_DNA_JSON for WEB4 on dev, staging and production. Was: Before the pipeline branch deploys: add a long random OASIS.Security.RecordIdKey (separate from the JWT secret) to OASIS_DNA_JSON for WEB4 on dev, staging and production, using a hidden-input script; never put it in chat.

## STARNET-PUBLISHED-BACKFILL-2026-12-22 - Backfill the published key on existing STARNET records (Atlas (Claude))

Context: the anonymous STARNET list and search now ask the store for records whose metadata has `StarnetPublished = "1"` instead of loading every record and filtering in memory. New saves write the key. Records saved before this branch do not have it, so they would disappear from the anonymous list until the backfill runs. Status: waiting for your yes (2026-12-22). Nothing has been run against dev, staging or production.

1. Deploy the branch `fix/starnet-packages-and-star-api` to the environment first.
2. Dry run (writes nothing; prints each record that would change), with an admin avatar's JWT:
   `OASIS_API_URL=<WEB4 URL> OASIS_API_TOKEN=<admin JWT> python Scripts/Migrations/backfill_starnet_published.py`
3. If the list looks right, run it again with `--apply`. It is safe to re-run: records already correct are skipped and ids are kept.
4. Do dev first, then staging, then production.

## GEOHOTSPOT-STATE-2026-12-22 - GeoHotSpot trigger counters start again from zero (Atlas (Claude))

Context: a GeoHotSpot's trigger counters and receipts moved out of the hotspot's own metadata (which its owner can write) into one reserved record per hotspot. Counters stored in the old place are not trusted and not copied. Effect: on the first trigger after deploy, a hotspot with a limited quantity (`GlobalSpawnQuantity` or `PlayerSpawnQuantity`) can be triggered up to its limit again. Status: accepted by the Tech Lead (2026-12-22); no action for you unless you disagree. The reset is the default: accept the reset (the old counters could be edited by the hotspot owner, so they were never reliable). If you do not accept it, tell the Tech Lead before the branch is deployed, and a one-off import will be written.

## WEB6-SCHEDULE-COPY-2026-12-22 - Copy WEB6 agent schedules into holons (Atlas (Claude))

Context: WEB6 schedules moved from the Mongo collection `web6_agent_schedules` to holons. Existing schedules must be copied or they disappear for their owners. Run history is not copied. Status: waiting for your yes (2026-12-22). Nothing has been run.

1. Deploy the WEB6 branch `fix/web6-agents-and-endpoints` to the environment first (it stops reading the old collection).
2. Dry run, with the WEB6 service's own `OASIS_DNA_JSON` in the environment plus the old database's connection string (never put it in a file):
   `WEB6_SCHEDULE_COPY_MONGODB_URI=<uri> WEB6_SCHEDULE_COPY_DATABASE=<database name> bash Scripts/Migrations/copy_web6_schedules.sh`
3. If the list looks right, run it again with `--apply`. Safe to re-run: schedules already copied are skipped and ids are kept.
4. Dev first, then staging, then production. Leave the old collection in place until the owners confirm their schedules.


## BILLING-RETURN-ORIGINS-2026-12-22 - Railway return origins and settings fields (Billing and orders round 2, Sonnet 5.5 (Claude))

Status: waiting on David, 22 December 2026. Code is on branch `fix/billing-and-orders` (not merged yet).

1. `OASIS.SubscriptionConfig.AllowedReturnOrigins` now REPLACES the built-in list when `OASIS_DNA_JSON` sets it (before, a configured list was added to the defaults). Open `OASIS_DNA_JSON` for each environment and make sure the list holds every origin Stripe may send a subscriber back to:
   - live: `https://oasisomniverse.one`, `https://www.oasisomniverse.one`, `https://web4.oasisomniverse.one`, `https://sandbox.oasisomniverse.one`, `https://oportal.oasisomniverse.one`, `https://oasisweb4.one`;
   - dev: the same list plus `https://dev.oportal.oasisomniverse.one`;
   - staging: its own portal origin.
   If the key is missing the typed default (the live list) applies, so nothing breaks, but dev then has no dev-portal return.
2. Tell Mike (OPORTAL): the privacy settings `showAchievements`, `showGifts`, `showStats`, `showLocation`, `allowFriendRequests`, `allowGifts` and `allowChat`, and the system Display Settings `showKarma`, `showAchievements`, `showGifts`, `showStats` and `showLocation`, are retired. The API no longer returns them and drops them on write. The privacy screen keeps `profileVisibility` and `showKarma`; the security screen keeps `requireTwoFactor`.

## WEB6-VAULT-KEY-2026-12-21 - Set the WEB6 vault key before the next WEB6 deploy (B24 fix builder (Claude))

Status: steps 1-3 DONE 22 December 2026 (the key is set on WEB6 dev, staging and production, confirmed by the Tech Lead); deploy step open. Never put the key itself in chat, files or a commit.

WEB6 (branch `fix/web6-agents-and-endpoints`) now seals the provider API keys avatars store and the orchestrator adapter
tokens with a 32-byte key, and it refuses to start without one. The previous scheme used a key built into the code.

1. On your own machine make the key: `python -c "import os,base64;print(base64.b64encode(os.urandom(32)).decode())"`.
   Make a different key for each environment and keep each in your password manager: losing it makes the stored keys
   unreadable.
2. In Railway, for each WEB6 service (dev first, then live), set `OASIS.Web6.VaultKey` inside `OASIS_DNA_JSON` to that
   environment's key. The environment variable `WEB6_VAULT_KEY` works too; the DNA value wins when both are set.
3. If `WEB6_VAULT_KEY` is already set on a service to anything that is not the base64 of 32 bytes, replace it, or WEB6
   will not start.
4. Deploy. Provider keys saved under the old scheme cannot be read any more; avatars save them again (nothing reads them
   for completions yet). Orchestrator tokens stored in clear are sealed the first time each adapter is used.

Two variables are no longer read by WEB6 and can be removed when convenient: `WEB6_WEBHOOK_SECRET` (each receiver now
sends its own `callbackSecret` with the job) and `ENABLE_GENERIC_EXCEPTION_HANDLING` (callers now always get a fixed
message with an error id; the detail goes to the log).

## PIPELINE-TRUSTED-PROXIES-2026-12-21 - Confirm the Railway edge address range for forwarded headers (B22b (Claude))

Status: waiting on David, 21 December 2026. Code is on branch `fix/pipeline-and-realtime` (not merged yet).

WEB4 to WEB10 and the STAR WebAPI now take the client address and scheme from `X-Forwarded-For` and `X-Forwarded-Proto` only when the connection comes from a network in the new DNA key `OASIS.Security.TrustedProxyNetworks`. The default is the private ranges plus carrier-grade NAT and loopback (`10.0.0.0/8`, `172.16.0.0/12`, `192.168.0.0/16`, `100.64.0.0/10`, `fc00::/7`, `127.0.0.0/8`, `::1/128`), which covers how Railway's edge proxy normally reaches a service. Nothing needs to change in Railway for the release to work, but the list can be narrowed once the real edge range is known.

What I need from you (agents never read production logs):

1. After the branch is deployed to dev, open the WEB4 dev service logs in Railway and find one request line that shows the connecting (remote) address of the Railway edge, or add a temporary log of `HttpContext.Connection.RemoteIpAddress` if none shows it.
2. Tell me the address (or range) you see. If it is inside the default list, nothing more is needed. If it is outside it, sign-in records, rate limits and redirects would see the proxy instead of the client: tell me straight away and I will add the range.
3. (Review item L4, 22 December, exact steps.) Once you have the address from step 1, narrow the list so a client inside a private range cannot spoof its address. In Railway, for each of WEB4 dev, staging and production (and WEB5 to WEB10 and STAR if they have their own `OASIS_DNA_JSON`), open the `OASIS_DNA_JSON` variable and set under `OASIS.Security` the key `TrustedProxyNetworks` to a list holding only that range, for example `["100.64.0.0/10"]` if the edge address you saw starts 100.64 to 100.127, or `["10.0.0.0/8"]` if it starts with 10. Use the narrowest range that contains the address you saw; if Railway's edge address varies between requests, keep the whole block it comes from. Redeploy and check one sign-in record shows a public client address, not the proxy. If sign-in records show the proxy address afterwards, put the previous value back and tell me. Until you do this the default (all private ranges) stays in force, which is safe but wider than needed. The code default is not narrowed in the repository, because a wrong default would hide every client address. Set `OASIS.Security.TrustedProxyNetworks` in `OASIS_DNA_JSON` to just that range on each service.
4. Added 22 December 2026 (one check settles how the client address is read): from outside Railway, call a dev WEB4 route that records the caller's address (for example a failed sign-in) with the request header `X-Forwarded-For: 198.51.100.7`, then read which address the access log or sign-in record shows. If it shows your own address, Railway's edge appends or replaces the header and nothing changes. If it shows 198.51.100.7, the edge passes the header through: tell me and the helper will read Railway's documented `X-Real-IP` instead. Railway does not document `X-Forwarded-For`, so this has to be confirmed on the real edge.
5. Also new: every host now refuses to start when no DNA is loaded or when `TrustedProxyNetworks` is written as `null` (use `[]` to trust no proxy, or remove the key to use the defaults).

Also new in the same branch (no action needed unless you want a different value): `OASIS.Web6.Web6BaseUrl` (where WEB4's CQL ask route sends drafts; default the live WEB6 URL, the dev DNA uses the dev URL) and `OASIS.Competition.MaxScoreGainPerDay` (default 500). Exact Railway values are in the [work log](../Pipeline/PIPELINE_AND_REALTIME_FIXES_WORKLOG.md).

## ONET-NODE-REGISTRATION-2026-12-21 - ONET node registration settings in the live DNA (B25b fix builder (Claude))

Status: waiting on David, 21 December 2026. Code is on local branch `fix/onode-core-managers` (not pushed or merged yet). Do this when that branch is deployed.

`POST /api/v1/onet/nodes/register` no longer accepts anonymous registrations by default. A caller now needs the server's `X-ONET-API-Key` or a Wizard sign-in; an anonymous key-only registration (no node address) works only when `OASIS.ONET.AllowOpenNodeRegistration` is `true`. Community nodes register with the bootstrap server this way when they start, so the bootstrap server must allow it or they stop registering.

On the WEB4 service in Railway, edit `OASIS_DNA_JSON`, dev first and then production:

1. `OASIS.ONET.AllowOpenNodeRegistration`: set to `true` on the bootstrap server (the WEB4 service that community nodes list in `BootstrapServers`, today `https://api.web4.oasisomniverse.one`) so community nodes keep registering their keys as they do now. Leave it `false` (the default) everywhere else.
2. `OASIS.ONET.ONETApiKey`: if it is empty on the bootstrap server, set a long random value (for example 32 random bytes as hex). Nodes that also register their address need it.
3. `OASIS.ONET.BootstrapApiKey`: on a node you run that should register its address with the bootstrap server, set this to the bootstrap server's `ONETApiKey`. Leave it empty on the bootstrap server itself.

Never send the key values to an agent or put them in chat or files. Without step 1, community nodes get 401 from the bootstrap server; nothing else breaks.

## MISSION-COMPLETION-RULE-2026-12-21 - Can a mission with no quests be completed? (B25b fix builder (Claude))

Status: DECIDED 22 December 2026 (recorded decision, section 3 of the audit report): a mission with no linked quests cannot be completed, because there is nothing to complete and completing it would award score for nothing. No action needed from David unless he wants a different rule. Nothing is blocked; the code is on local branch `fix/onode-core-managers` (not pushed or merged yet).

`MissionManager.CompleteMissionAsync` (STAR `POST /api/missions/{id}/complete` and the MCP tool `web5_mission_complete`) now decides completion from what is stored: every quest linked to the mission (by `ParentMissionId`, created by the mission's owner) must be complete, and a mission with no linked quests cannot be completed. Before, any caller could mark any mission complete and put itself on the leaderboard.

The current rule is: no linked quests means the mission cannot be completed. If missions without quests should still be completable (for example a "visit this place" mission), say which check should count as done instead, and the rule will be added. Otherwise no action is needed.

Wider point on the same missions entry (22 December 2026, Sonnet 5.5 builder): because only a mission's author can complete it, a mission leaderboard can list at most its author, so multiplayer missions cannot work until quest progress is recorded per player by the server. Quest completion itself is still the caller's word. This is a design decision (record per-player quest progress on the server), not a quick fix; say if you want it scheduled.

- Before the pipeline branch deploys: add a long random OASIS.Security.RecordIdKey (separate from the JWT secret) to OASIS_DNA_JSON for WEB4 on dev, staging and production, using a hidden-input script; never put it in chat.

## OCHAIN-2026-12-23 - OCHAIN decisions and settings (Olly (Claude))
Status: waiting on David, 23 December 2026. Nothing here blocks the build. Never put secrets in chat or files.

- To switch OCHAIN on after it is merged: add `OASIS.OChain` to `OASIS_DNA_JSON` on dev first. Copy the block from `OASIS Architecture/NextGenSoftware.OASIS.API.DNA/Default/OASIS_DNA.json` and choose what it covers. Without the block it stays off.
- To anchor on dev: use a separate Solana devnet wallet that holds only free devnet SOL, set as the Solana provider's wallet in the dev DNA, and set `OASIS.OChain.Anchoring.Enabled` to true with `Providers` set to `["SolanaOASIS"]`.
- Decide later: which main networks to anchor to, how often, and which wallet pays. `AllowMainnet` stays false until you approve it.
- Decide later: whether you want stage 3 (validators) and stage 4 (a token). Neither is being built.

Details: [OCHAIN design](../../Devs/OCHAIN_DESIGN.md), [work log](../OCHAIN/OCHAIN_WORK_LOG.md).

## DEEP-AUDIT-2-2026-12-23 - Android signing key and offline-grant key (Claude)
Status: waiting on David, 23 December 2026. Never put secrets in chat or files.

- **Permanent Android signing key for Our World.** The project has no release keystore (builds use the debug key), and a key can never be changed once the app is published. In your own terminal run `keytool -genkeypair -v -keystore ourworld-release.keystore -alias ourworld -keyalg RSA -keysize 4096 -validity 10000`, keep the file and both passwords in your password manager with an offline backup, then tell the Tech Lead. The build will read them from GitHub Actions secrets, which you add yourself.
- **Offline sign-in for games (optional).** Games now sign in online unless a public offline-grant key is configured. To turn offline play on, confirm that WEB4 has `OfflineSessionGrants` enabled with its signing key pair, and give the Tech Lead the public key only.

## FOUNDERS-MINT-2026-12-23 — Merge the Founders mint fix and retry stuck paid orders (open, 2026-12-23)

- Why: paid mints on the live Founders site are refused until this is merged.
- Steps: 1. Approve and merge https://github.com/NextGenSoftwareUK/NFTFoundersLandingPage/pull/9 (merging deploys the site). 2. On the admin page, for each order waiting on a mint decision whose reason is about the recipient address or wallet, check the wallet on chain, then press Retry mint (allowed 15 minutes after the last attempt). 3. A buyer whose OASIS account was first created by a failed attempt gets no activation link; they need a password reset.
- 2026-12-23: before merging, a test mint on the dev site: set MINT_OPEN=true on the Vercel project nft-founders-landing-page-dev, then place one order there with the Stripe test card, a disposable Devnet wallet and the simulated email.
- 2026-12-23: also check that the avatar the Founders site mints with (the live and test OASIS avatar usernames in its Vercel settings) is a Wizard. WEB4 refuses a non-Wizard mint, and the order then waits for a mint decision on the admin page. Not verified.

## SOLANA-DAS-RPC-2026-12-23 - DAS access for compressed NFTs, needed before staging, not before (Atlas (Claude))

Context: compressed Solana mints need an RPC with the DAS API (`getAsset`, `getAssetProof`) for transfer, burn and ownership checks. Local validator tests do not need it. Status: waiting on David, 23 December 2026; nothing has been signed up for.

1. First check whether our QuickNode account already covers it: sign in at QuickNode, open https://dashboard.quicknode.com/metaplex-digital-asset-api and see whether Metaplex DAS is enabled for our Solana endpoint (or `Add-ons` on the endpoint). Each add-on shows its price before you enable it. If it is available, enable it on the Solana endpoint (devnet for staging, mainnet for live); the endpoint URL does not change.
2. Only if QuickNode does not suit: open a free account at https://dashboard.helius.dev and create an API key.
3. Where the key or URL goes: the typed DNA setting `OASIS.StorageProviders.SOLANAOASIS.DasRpcUrl` in `OASIS_DNA_JSON` for each environment (Railway, hidden-input script). The setting arrives with the compressed NFT build. Never put it in git or chat.

Sizing (assumes about 1.5 DAS calls and 10 other RPC calls per mint; real use may differ):

| Mints a month | DAS calls | Helius (all RPC through it) | Helius (DAS only) | QuickNode DAS |
|---|---|---|---|---|
| 5,000 | 7,500 | $0 (about 125k of 1M free credits) | $0 | $0 (10,000 free) |
| 50,000 | 75,000 | $49 a month (about 1.25M credits, over the free 1M) | $0 (750k credits) | $49 a month (over the 50,000 in the $10 tier) |

Prices read 23 December 2026 from helius.dev/pricing and quicknode.com/metaplex-das-api. QuickNode's figures are from a page FAQ and may be account-plan tiers: confirm on the dashboard.


## FOUNDERS-DEVNET-PROOF-2026-12-24: close the game and fund a test wallet (open)

Needed to prove a Founders mint locally before sales open. Nothing here uses a real key or real money.

1. Close GTA5. It holds about 17 GB, so the local database tests and the mint proof cannot start Docker.
2. Open https://faucet.solana.com, choose **devnet**, and send 1 SOL to `4L1bBVGEtcXFzKEkiXN1PudTFj527ibnVAJShV7pZout`
   (a throwaway wallet made for this test; the automatic faucet refuses, and the web page has a human check).

Status: waiting on David (2026-12-24). - Atlas (Claude)

## STAGING-DATABASE-2026-12-24 - Staging database user rights (batch 8 builder, Claude)

Status: open, 24 December 2026.

Why: staging is not running on MongoDB. At start-up WEB4 and WEB6 report that `createIndex` is not allowed on `oasis_staging.Holon` and carry on with a local SQLite file, so staging data does not last past a deployment. The DNA signs in as `oasis_staging` (not the `oasis_staging_gate` user planned in October). The rule since 14 December is that staging uses `OASISAPI_STAGING`; there is no approved exception.

Your steps (Atlas, only you can do these):
1. Sign in at [cloud.mongodb.com](https://cloud.mongodb.com/), open the OASIS project, then **Security > Database Access**.
2. Edit the user `oasis_staging` (keep the password, so no connection string changes).
3. Under **Specific Privileges** add `readWrite` on database `OASISAPI_STAGING` (leave Collection empty).
4. Until the single-database change (OASIS pull request 651) is deployed to staging, also keep or add `readWrite` on `oasis_subscription_accounting_staging`.
5. Remove any `readWrite` on `OASISAPI_LIVE`, `OASISAPI_DEV` or `readWriteAnyDatabase` if present, then **Update User**.
6. Say "staging user is ready". No password or connection string is needed.

What an agent then does, with your yes, in this order: merge 813 (release gate) and 812 (script) together, run `Scripts/Railway/set_staging_database.py --apply` (changes only the database name for the seven staging services, no redeploy), deploy staging and check the start-up logs for MongoDB errors. The old `oasis_staging` database is dropped later, under THREE-DATABASES-2026-12-14.

## ACTIONS-HOSTED-RUNNER-LIMIT-2026-12-24 (open) - Tess (Claude)

**Ask GitHub Support why so few Actions jobs run at once.** Only your account can raise it: https://support.github.com/contact , category Actions, for the organisation NextGenSoftwareUK.

What to tell them: at 18:35 UTC on 24 Dec 2026 the OASIS repository had 353 runs queued and 5 in progress (about 6 jobs). The organisation is on the Free plan, documented as 20 concurrent standard jobs (https://docs.github.com/en/actions/reference/limits). The queued jobs ask for standard Ubuntu runners and githubstatus.com showed Actions operational. Why: the API gives no reason for a queued hosted job, so only GitHub can say.

**Rough usage (24 Dec, OASIS repository, sampled):** about 16,000 job-minutes a day are wanted; 6 jobs at once give about 8,600, so the queue only grows. At the documented 20 jobs it would be about 28,800.

**Paste this to GitHub Support:**

```
Subject: Only about 6 Actions jobs run at once on the Free plan

Hello,

Our organisation NextGenSoftwareUK is on the Free plan. At 18:35 UTC on 24 December 2026 the repository
NextGenSoftwareUK/OASIS had 353 workflow runs queued and only 5 in progress (about 6 jobs). The other recently
active repositories in the organisation had no job running.

Your documented limit for the Free plan is 20 concurrent standard hosted jobs. The queued jobs request standard
Ubuntu runners, the repository is public, and githubstatus.com reported Actions as operational. The API gives no
reason for a queued job.

Could you tell us why so few jobs are running, and whether a limit has been applied to our organisation? If so,
how do we get back to the documented limit?

Thank you
```

## NEO4J-PACKAGES-2026-12-24 - retire the duplicate Neo4jOASIS2 NuGet package (NOT URGENT, open)

- **Context:** `NextGenSoftware.OASIS.API.Providers.Neo4jOASIS2` is an empty subclass of `Neo4jOASIS` (same storage code, so the same data). Nothing in OASIS registers it. It is published on NuGet; the repo's list shows 905 downloads, which is not 905 users (mirrors and bots count).
- **Recommendation (Atlas):** deprecate it on NuGet pointing to `Neo4jOASIS`, then remove it from the repo in a later release.
- **Order:** `Neo4jOASIS` must first be on NuGet at a current version. It is at 2.0.6, but it had no PackageId so the release scripts skipped it; the fix is in OASIS#830 and the next release after that merges would publish it.
- **Your step:** say yes or no. Nothing is deprecated, unlisted or removed before your yes.

## NUGET-UNPUBLISHED-PROVIDERS-2026-12-24 - providers never published to NuGet (NOT URGENT, open)

- **Context:** 32 provider/shared projects under `Providers/` have no PackageId, so the release scripts skip them, and none is on nuget.org (checked 24 Dec). Separately, `EOSNewYork.EOSCore` is on nuget.org at 1.5.0 but has no PackageId.
- **Basis:** (a) means a storage test against a real engine passed in CI on `Development`. The completeness matrix alone is a static audit and does not count. Anything unclear is in (b).

**(a) Ready to publish (5)**
- StellarOASIS (quickstart standalone + Kubo, run 46919963388, 2 Dec)
- AWSS3OASIS (MinIO, an S3-compatible server, not AWS itself, run 49130609113, 13 Dec). Needs `NextGenSoftware.OASIS.Providers.Shared.S3` packed inside it (or published with it), or it will not install.
- NostrOASIS, TablelandOASIS, UrbitOASIS (real relay / validator / ship, run 49106253592, 13 Dec)

**(b) Not finished or not proven (26)**
- AzureStorageOASIS (tested on the Azurite emulator only), OracleObjectStorageOASIS (marked not packable)
- CelestiaOASIS (intermittent real-node failure, run 49111990553), EclipseOASIS and WakuOASIS (only narrower tests)
- PolybaseOASIS (service retired), LivepeerOASIS, PrivyOASIS, PushProtocolOASIS, SuiZkLoginOASIS, TheGraphOASIS, DiscordOASIS, FarcasterOASIS, LensOASIS, LensV2OASIS (the matrix still shows gaps for several)
- AkashOASIS, AlchemyOASIS, ENSOASIS, GitcoinPassportOASIS, InfuraOASIS, LayerZeroOASIS, SafeOASIS, ZkSyncSSOOASIS, LitProtocolOASIS, StoryProtocolOASIS, WorldIDOASIS (hosted services or chains; no real-engine storage run)

**(c) Shared or internal, not packages on their own**
- `NextGenSoftware.OASIS.Providers.Shared.S3` (1 of the 32)
- `EOSNewYork.EOSCore`: no published package or project references it on its own (its sources sit inside EOSIOOASIS, whose nuget.org dependencies do not include it). Left unchanged; the old 1.5.0 stays as it is.

- **Recommendation (Atlas):** publish (a) with the next release after your yes, hold (b), never publish (c) on its own.
- **Your step:** say yes or no. Adding the ids is engineering work done after your yes.

## 2026-12-24 - Founders shop: one setting for the scheduled mail job (Atlas, Claude) - Open
Two scheduled jobs use one setting: the 10-minute mail job may be refused when the shop's queue secret is set, and the payment check asks for the same value once it exists (read from the code, not observed on the live shop). Fix: NFTFoundersLandingPage#21 (draft, after #20).
1. Vercel, team oasis-team, project nft-founders-landing-page, Settings, Environment Variables: add `CRON_SECRET` once for Production with a new long random value (sensitive). Do not reuse another secret. It serves both jobs.
2. It is needed for the mail job only if `EMAIL_QUEUE_SECRET` is listed; without `CRON_SECRET` the payment check still runs, but anyone can start it.
3. Merge #20, retarget #21 to main, merge it, and make sure Production redeployed after the setting was added.
4. Mail that has waited more than 24 hours is never sent; it is held for 30 days.
5. Check Vercel, Cron Jobs, logs for `/api/sendEmail` and `/api/reconcile-orders`: 200, not 401.

## Before switching on the monthly mint limits (billing builder (Claude), 25 December 2026) - not needed yet
- Why: the limits and Founders allowances (OASIS#842) are built but off until compressed minting is proven.
- Steps when asked to switch on: in Railway DNA set `OASIS.OASISSystemAccountId`, `StorageProviders.SolanaOASIS.DasRpcUrl` and, for Founders, a new random `SubscriptionConfig.MintLimits.Founders.ShopKey` (at least 32 bytes), shared only with the Founders shop.
- Status: waiting; no action today.
- Shop side (NFTFoundersLandingPage#24, Atlas, draft): set the same key in the shop as `OASIS_SHOP_KEY_LIVE` (and `OASIS_SHOP_KEY_TEST` for test mode, matching the DNA of the environment it calls). Orders minted before that change have no stored mint address, so they need recording by hand.
## FOUNDERS-SHOP-KEY-2026-12-25 — shared key for the shop to report sales (waiting, not urgent)

- Why: the shop will report each Founders NFT it sells to WEB4 (NFTFoundersLandingPage#24, draft; endpoint in OASIS#842). Until the key is set in both places nothing is sent and sales wait; none are lost.
- When OASIS#842 and shop PR 24 are merged and Founders is being switched on: make one random secret of at least 32 bytes; set it as `OASIS.SubscriptionConfig.MintLimits.Founders.ShopKey` in the Railway DNA, and the same value as `OASIS_SHOP_KEY_LIVE` in the shop's Vercel project (`OASIS_SHOP_KEY_TEST` for the dev shop). Do not paste it into chat.
- Related: any order minted before the mint address was stored is counted in the shop log and needs its address added by hand.

### FOUNDERS-SHOP-KEY-2026-12-25 update

- Set `OASIS_SHOP_KEY_LIVE` for Vercel **Production only** (not Preview or Development), and make it different from the test key `OASIS_SHOP_KEY_TEST`. Set both sides yourself.

## BLOCKSCOUT-API-KEY-2026-12-28: free Blockscout API key (Cosmo (Claude))

- Status: open (28 December 2026).
- Why: Blockscout's public explorers now answer keyless requests with HTTP 403 (a Cloudflare challenge), so BlockscoutOASIS cannot activate and the weekly "Cross-chain tracker capability probes" run fails (52312942333). Blockscout's docs say every tier, free included, now needs a key: https://docs.blockscout.com/devs/pro-api
- Steps: create a free account at Blockscout's developer portal (linked from that page), make an API key, and add it as the repository secret `BLOCKSCOUT_API_KEY` in NextGenSoftwareUK/OASIS. Do not paste it in chat or commit it.
- Then (engineering): point BlockscoutOASIS at the keyed API, add the key to the DNA copies, and rerun the probe. The free tier does not cover Base.

## KARMA-WEIGHTING-VOTES-2026-12-28 - Should karma weighting votes change the points? (Atlas (Claude))

Not urgent, 28 December 2026. Votes are recorded, but they don't change the points. Should they?

### RETIRE-OLD-PORTALS-2026-12-28 — Retire three older portals? (Open) — Atlas (Claude)

**Why:** they are older copies of the portal. They have not been rewritten for the new WEB4 address setting.

- **Oportal-Old: still in use.** It serves https://oportal.oasisweb4.com (checked 28 December 2026: the served page matches this repo exactly). Retiring it would stop that address working, unless it is first pointed at the current portal.
- **OASISPortalDashboard:** no published address or deployment record found on GitHub. Vercel was not readable, so check there for a project.
- **oasisweb4 repo, the OPORTAL folder inside the ONODE web app:** the repo's last production deployment was 24 November 2025 (https://oasisweb4.vercel.app). Whether any running ONODE serves the folder was not checked.

**Steps:** say for each one "retire" or "keep". For Oportal-Old, also say whether oportal.oasisweb4.com should move to the current portal.

### METABRICKS-RELAUNCH-2026-12-28 — Approve the MetaBricks relaunch plan (Open) — Atlas (Claude)

**Today:** https://metabricks.xyz still serves a site (checked 28 December 2026), but its backend on Heroku is gone (404), so buying and claiming cannot work. That domain was set up by a former business partner and you may not control it (GoDaddy, behind Cloudflare, runs to 13 August 2027), so the new site uses nothing on it.

**Plan**
- Host on Vercel at **metabricks.oasisomniverse.one**, with everything else.
- No server of its own: WEB4 for sign-in, minting and storage (bricks, orders and claims as holons), plus Vercel functions for Stripe checkout and its signed webhook. To be proven in the dev build.
- Images and metadata: re-pin to our own IPFS if the originals can be fetched; otherwise a new Pinata account. No link to metabricks.xyz in any new metadata.
- Upgrade from Angular 15 and Node 18. Unit, integration and Playwright tests, busy indicators, test accounts, Stripe test mode and Solana devnet first.
- The one DNS record to add at NameSilo will be written here only when the dev version is ready for you to look at.
- The build waits until the security work no longer needs the build queue.

**Things the former partner may have set up** (from public DNS and the repo; nothing signed in to, no balances checked)

| Item | Move it, or new? |
|---|---|
| metabricks.xyz domain, its Cloudflare DNS and email routing (support@metabricks.xyz) | Not needed; use new address and email |
| Old AWS servers | Gone; new setup |
| Heroku backends | Gone; replaced by Vercel functions |
| Pinata | New account and keys if used at all |
| NFT creator address in the metadata, 85ArqfA2fy8spGcMGsSW7cbEJAWj26vewmmoG2bwkgT9 | **Is this yours?** If not, it cannot be changed on already-minted NFTs without the update authority key |
| NFT contract owner and update authority | Not yet established from the chain; if not yours, mint a new collection |
| Royalty and payment addresses | No fixed payment address found in the code; none will be used until you confirm it |
| Stripe | New account unless you already have the login |
| Discord (discord.gg/metabricks) and any other social accounts | Keep only if you can administer them; otherwise new |

**Needs your yes, in one list:** (1) your answer on the creator address and which of the accounts above you can sign in to; (2) a new MetaBricks account on WEB4; (3) a Stripe account and, later, live keys; (4) Pinata, only if our IPFS is not enough; (5) later: a funded mainnet minting wallet, launch, the first real payment and the first real mint. Vercel and WEB4 add no new paid service.

