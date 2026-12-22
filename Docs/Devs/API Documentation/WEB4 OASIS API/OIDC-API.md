# OIDC API

"Login with OASIS": the WEB4 OAuth 2.0 authorization-code flow with PKCE (RFC 6749, RFC 7636) and the OpenID Connect
discovery, key set, ID token and userinfo endpoints. Every endpoint answers `404` until `OASIS.Security.Oidc.Enabled` is
true and the client is registered in `OASIS.Security.Oidc.Clients`. When enabled without `Issuer` or without an RSA key in
`SigningKeys` that can sign, every endpoint answers `500` with `{ "error": "server_error", "error_description": ... }`
naming the missing setting; the issuer is never taken from the request. The full guide, with the operator settings, is
[OASIS Avatar SSO & HerzID](../../../OASIS-Avatar-SSO-HerzID-Integration-Guide.md); the settings are in the
[DNA reference](../../OASIS_DNA_Reference.md) under `OASIS.Security.Oidc`.

| Endpoint | Purpose |
|---|---|
| `GET /.well-known/openid-configuration` | Discovery document: issuer, endpoints, `jwks_uri`, scopes, `RS256`, `S256`. |
| `GET /oauth/jwks` | The public RSA keys (`kty`, `use`, `alg`, `kid`, `n`, `e`) that sign ID tokens. `Cache-Control: public, max-age=3600`. |
| `GET /oauth/authorize` | Issues a single-use code for a registered client and redirect URI. Needs the avatar's own WEB4 session token. |
| `GET /oauth/authorize/client` | What the sign-in hub shows before the avatar approves. Same checks as authorize; issues no code. |
| `POST /oauth/token` | Exchanges a code (with its PKCE verifier) or a refresh token for tokens. Form-encoded. |
| `GET /oauth/userinfo` | The avatar's claims for the granted scopes. Needs `openid`. |

## GET /oauth/authorize

Query: `response_type=code`, `client_id`, `redirect_uri` (exactly one of the client's registered URIs), `scope`
(space-separated), `state`, `nonce` (optional, 1 to 256 characters), `code_challenge` and `code_challenge_method=S256`
(every client). Header: `Authorization: Bearer <the avatar's own WEB4 session token>`; a token issued to a client (one
naming the client in `azp`) is refused.

- Unknown client or unregistered redirect URI: `400`, never redirected.
- Otherwise a `302` to the redirect URI with `code` and `state`, or with `error`, `error_description` and `state`:
  `unsupported_response_type`, `invalid_request`, `invalid_scope`, `login_required`.
- JSON mode: only for an `Origin` in `HubOrigins` whose `Accept` prefers `application/json`, the answer is
  `{ "redirect_url": "..." }`. Only those origins get CORS headers.

## GET /oauth/authorize/client

Query: `client_id`, `redirect_uri`, `scope`. Header: the avatar's own WEB4 session token, as for authorize. The same
checks as authorize, and no code is issued. Answer (`Cache-Control: no-store`, `Vary: Origin`):

```json
{ "client_id": "your-app", "client_name": "Your app", "redirect_origin": "https://yourapp.com", "scopes": ["openid", "email"] }
```

`redirect_origin` is the scheme, host and port of the redirect URI (a native app's scheme, such as `com.example.app:`);
`scopes` is what the client would be granted. Errors are JSON with the authorize codes: `400` `unauthorized_client`,
`invalid_request` or `invalid_scope`; `401` `login_required`. CORS for the hub origins only.

## POST /oauth/token

Form fields: `grant_type` (`authorization_code` or `refresh_token`), `code`, `redirect_uri`, `code_verifier`,
`refresh_token`, `scope` (refresh only: fewer of the granted scopes), `client_id`, and `client_secret` for a confidential
client (or HTTP Basic). Answer (`Cache-Control: no-store`): `access_token`, `token_type`, `expires_in`, `scope`,
`refresh_token`, and for a code granted `openid` an `id_token`: RS256 with the `kid` of a key in `/oauth/jwks`, carrying
`iss`, `sub`, `aud` and `azp` (the client), `iat`, `exp`, `auth_time` and the `nonce` sent to authorize. Verify it with the
key set (RS256 only; check `iss`, `aud`, `exp`, `nonce`). Errors: `401` `invalid_client`; `400` `invalid_grant`, `invalid_request`, `invalid_scope`,
`unsupported_grant_type`.

The access token is the avatar's WEB4 session token only when the client was granted `oasis_api`; otherwise only
`/oauth/userinfo` accepts it (an RS256 token of type `at+jwt`). Either way it names the client (`azp`) and scope and ends with the WEB4 session. The refresh
token works only for the client it was issued to and is not a WEB4 refresh token.

## GET /oauth/userinfo

Header: `Authorization: Bearer <access_token from /oauth/token>`. Claims by scope: `openid` gives `sub` and `id`,
`profile` gives `name` and `did`, `email` gives `email`, `herzid` gives `herzid`, `herzid_clearance`,
`herzid_country` and `herzid_seq`. `401` `invalid_token`; `403` `insufficient_scope` without `openid`.

## Clients

SDK: `oasis.oidc` in `@oasisomniverse/web4-api` (`authorize`, `authorizeClient`, `token`, `getUserInfo`,
`getDiscoveryDocument`, `getJwks`). Postman: the "Oidc" folder of `WEB4-Full-API.postman_collection.json`. The OAuth
endpoints are not MCP tools: token issuance stays with the REST API.
