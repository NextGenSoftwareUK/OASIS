# Hosted Developer Portal GraphQL links — 4 December 2026

Fresh Edge opened each visible GraphQL link on dev.oportal.oasisomniverse.one. The new tabs had no opener. Only the initial GraphQL documents and the WEB4 Nitro static assets were permitted. No GraphQL operations, including introspection, were sent.

| Link | Destination | Signed-out result |
| --- | --- | --- |
| WEB 4 OASIS GraphQL LIVE | [GraphQL entry](https://api.web4.oasisomniverse.one/graphql) | HTTP 200, Nitro IDE controls rendered |
| WEB 5 STAR GraphQL LIVE | [GraphQL entry](https://api.starnet.oasisomniverse.one/graphql) | HTTP 401, authentication required |
| WEB 6 AI GraphQL LIVE | [GraphQL entry](https://api.web6.oasisomniverse.one/graphql) | HTTP 401, authentication required |
| WEB 7 GraphQL LIVE | [GraphQL entry](https://api.web7.oasisomniverse.one/graphql) | HTTP 401, authentication required |
| WEB 8 GraphQL LIVE | [GraphQL entry](https://api.web8.oasisomniverse.one/graphql) | HTTP 401, authentication required |
| WEB 9 GraphQL LIVE | [GraphQL entry](https://api.web9.oasisomniverse.one/graphql) | HTTP 401, authentication required |
| WEB 10 GraphQL LIVE | [GraphQL entry](https://api.web10.oasisomniverse.one/graphql) | HTTP 401, authentication required |

The WEB4 Nitro client rendered its document, schema and operation controls. The editor showed Offline while operations were blocked. The other six user journeys remain open under the existing GraphQL decision in [ACTIONS-FOR-DAVID](../../Release%20and%20Status/ACTIONS-FOR-DAVID.md).

## Authenticated dev follow-up on 6 December

The owner-authorized dev session was sent only to the configured dev endpoints. The read-only document GET and a minimal read-only GraphQL POST returned HTTP 400 and IDEMPOTENCY_KEY_REQUIRED on WEB5, WEB6, WEB7, WEB8 and WEB9. Dev WEB10 returned HTTP 401 and ACCESS_SESSION_AUTHORITY_NOT_ADMITTED on both. No request supplied an idempotency key or executed a billable operation. Browser navigation to a raw service endpoint cannot supply the required authenticated client headers. The six public controls remain open pending an approved authenticated client entry point or equivalent live browser flow.

The native WEB4 subscription adapter tests classify even a GET of WEB5 `/graphql` as provider-capable traffic that requires billing admission. For the hosted retest, use the supported authenticated browser entry point with its required operation identity and an approved billing context. The raw document URL remains insufficient to open that browser flow.

## Authenticated operation identity follow-up on 6 December

A single read-only schema root query per host used a spare Bronze dev session and a distinct normal operation UUID. STARNET and WEB6 through WEB9 each returned HTTP 200 with the GraphQL Query root. WEB10 returned HTTP 401 and ACCESS_SESSION_AUTHORITY_NOT_ADMITTED. The browser origin was accepted on the responses. No production endpoint received the dev session. These are hosted API results. The six shipping Developer Portal controls still need a browser client that sends the session and operation identity.

## Shipping Developer Portal browser follow-up

Portal dev `a9ed40fab2` opens an authenticated query form for each of the six cards and targets the matching configured dev endpoint. The hosted browser edited the query and JSON variables, then ran a read-only query using a Boolean directive and read back `Query` on WEB5–WEB9. WEB10 displayed HTTP 401 and ACCESS_SESSION_AUTHORITY_NOT_ADMITTED. This credits five repaired cards and three new verified controls. The signed-out Beam In handoff is covered in the following check. No live-production bearer was used.

On portal dev `0852b95` an unsigned-in page opened the WEB5 card, disabled Run and opened the actual Beam In form through the visible link. The spare authorized avatar signed in normally and all five dev queries returned the real Query root again. WEB10 validates the JWT and passes its session authority to the native avatar session loader. The deployed loader rejects the available authority.

WEB10 admission diagnosis. The fresh authorized WEB4 dev session contains the provider label `MongoDBOASIS`. The pinned Core validates its admission using the native provider manager’s avatar-login failover list, documented as `AutoFailOverProvidersForAvatarLogin`. Compare the effective WEB10 Development setting and provider binding against the approved dev WEB4 authority. A saved DNA value alone cannot prove effective runtime policy. No credentials, session identifiers or database connection values were retained.

Startup root cause. WEB10 skipped OASIS boot on ordinary hosts, leaving the avatar-login provider list uninitialized. The candidate follows WEB9’s startup pattern and preserves prepared-storage behavior. [Draft fix and CI](https://github.com/NextGenSoftwareUK/OASIS/pull/548) Hosted success remains pending.

6 December, 17:29 UTC. OASIS Development contains the startup fix at `39c4be4c1e10`. The regular signed-in hosted portal opened the exact WEB10 form and submitted the default PortalReadback query. The deployed endpoint still returned HTTP 401 with `ACCESS_SESSION_AUTHORITY_NOT_ADMITTED`. The Railway build revision was unavailable for this attempt, so it does not establish whether the fix has reached the hosted service. The WEB10 control remains open.

GitHub reports Railway deployment `8329735760` for the exact Development revision under OASIS / dev. Its status was in progress at 17:29 UTC, when the portal still observed the rejection. The revision must finish deploying before that result can be attributed to the new WEB10 startup code.

The current WEB9 and WEB10 runtime entrypoints use the same `OASIS_DNA_JSON` override and write it to `/app/OASIS_DNA.json` before starting the API. Their ordinary-host startup now uses the same boot method. If WEB10 still rejects an accepted WEB9 session after rollout, compare the effective WEB10 dev DNA and boot result with WEB9 without exposing credentials.

6 December, 17:45 UTC. A fresh dev WEB4 session sent the same known read-only `PortalReadback` query with the shipping Authorization and Idempotency-Key headers to WEB9 and WEB10. WEB9 returned HTTP 200 with `data.__typename = Query` and no errors. WEB10 returned HTTP 401 with `ACCESS_SESSION_AUTHORITY_NOT_ADMITTED`. This isolates the live symptom to WEB10. The exact new Railway deployment was in progress at the last status read.

The landed Development commit’s broader CI still fails Solution Integrity for the same 27 project paths as the earlier WEB10 branch run. Neither portal fix adds a project. Railway’s [Wait for CI](https://docs.railway.com/deployments/github-autodeploys#wait-for-ci) can skip an autodeploy after a workflow fails if enabled on the service. The GitHub environment record does not expose that setting. Confirm the individual WEB10 service deployment state and any CI gate in Railway. [Landed CI run](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47679208746)

At 18:20 UTC, all eight recent GitHub records for OASIS / dev still reported in progress, including the 16:26 and 17:57 docs-only revisions. These environment records do not establish which WEB10 revision is active or whether a particular service build started. The exact read-only WEB10 API request still returned HTTP 401. Railway’s individual WEB10 service deployment and boot logs are the remaining revision evidence.

The current repository CI compatibility tool builds the WEB10 GraphQL schema and runs in-process introspection. The subscription protocol job publishes the source graph. Neither check starts hosted WEB10 or exercises the signed-in portal query against its session middleware. The portal browser workflow also reports when CI credential bindings are missing. Hosted acceptance still requires a successful visible query on the shipping Developer Portal.

## Hosted WEB10 pass

On 6 December at 19:23 UTC, the exact authorized dev WEB10 request returned HTTP 200 with `data.__typename = Query`. A fresh sign-in in the shipping portal opened Developer Portal, selected WEB10 GraphQL, and submitted the default `PortalReadback` query with its normal Run query button. The visible response said “Response received” and showed `"__typename": "Query"` from the dev WEB10 endpoint. The Developer Portal is 1154/1163. Hosted breadth is 1330 and overall breadth is 2343/2372.
