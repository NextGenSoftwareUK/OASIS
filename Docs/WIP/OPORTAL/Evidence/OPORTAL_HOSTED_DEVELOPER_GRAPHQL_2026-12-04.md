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
