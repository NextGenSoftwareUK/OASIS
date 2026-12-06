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
