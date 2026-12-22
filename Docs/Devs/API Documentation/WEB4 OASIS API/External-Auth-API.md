# External sign-in API (WEB4)

Sign up, sign in and link with Google, Apple, Microsoft, Facebook, X and GitHub. Base path `/api/avatar/external`. Every provider is off until it is enabled in the DNA (`OASIS.Security.ExternalProviders.<Provider>`: `Enabled`, `ClientId`, `ClientSecret`).

## Flow

1. The page calls `POST /api/avatar/external/{provider}/start` with `{ "returnUrl": "https://your.site/after" }` and receives `{ "authorizeUrl": "..." }`. The page navigates to it.
2. The person signs in at the provider. The provider calls `GET` (Apple: `POST`) `/api/avatar/external/{provider}/callback`. The server validates the state, exchanges the code, and for OIDC providers validates the ID token (RS256, issuer, audience, expiry, nonce) against the provider's published keys.
3. The server redirects the browser to `returnUrl?external_ticket=<id>&provider=<name>`. No token is ever placed in a URL.
4. The page calls `POST /api/avatar/external/redeem` with `{ "ticket": "<id>" }` over fetch and receives the result. The ticket is single use and lives two minutes.

`returnUrl` must start with an origin listed in `OASIS.Security.ExternalProviders.AllowedReturnOrigins` (https, or http on loopback). Anything else is refused with 400.

## Endpoints

| Verb and route | Auth | Purpose |
|---|---|---|
| `GET /api/avatar/external/providers` | none | Names of the enabled providers, for the button row. |
| `POST /api/avatar/external/{provider}/start` | none; bearer token when `link` is true | Body `{ returnUrl, link }`. With `link: true` the signed-in avatar will be linked to the provider account. Returns `{ authorizeUrl }`. 404 for an unknown or disabled provider. |
| `GET` / `POST /api/avatar/external/{provider}/callback` | none (provider redirect) | Browser redirect from the provider. Not for SDK use. |
| `POST /api/avatar/external/redeem` | none | Body `{ ticket }`. Returns `{ status, message, errorCode, provider, email, avatar }`. |
| `DELETE /api/avatar/external/{provider}` | bearer | Removes the link. Refused when it is the avatar's only way to sign in. |

## Result `status`

| status | Meaning |
|---|---|
| `signed_in` | The account was already linked; `avatar` carries the JWT and refresh token. |
| `signed_up` | A new avatar was created and linked. `avatar` is present when the provider vouched for the email; otherwise a verification email was sent and sign-in waits for it. |
| `linked` | A signed-in avatar linked the provider account. |
| `link_required` | An avatar with the same email already exists. Nothing was changed. Its owner signs in and starts the flow again with `link: true`. |
| `error` | See `errorCode` and `message`. |

Error codes: `EXTERNAL_DENIED`, `EXTERNAL_FAILED`, `EXTERNAL_NO_EMAIL`, `EXTERNAL_ACCOUNT_TAKEN`, `EXTERNAL_ACCOUNT_CLAIM_BUSY`, `EXTERNAL_AVATAR_UNVERIFIED`, `EXTERNAL_ACCOUNT_LAST_SIGN_IN`.

## Rules the server enforces

- The email is never used to merge accounts. An existing avatar is linked only by its own signed-in owner.
- A provider account (`<provider>:<subject>`) belongs to at most one avatar. The link is written to the avatar's metadata (`external.<provider>`); a temporary, expiring claim holon (60 seconds) is taken before the save and removed after it, whether the save succeeded or not.
- Facebook does not assert that its email is verified and X shares no email: Facebook sign-up sends the normal verification email first; X can only sign in or link.
- Sign-in is for verified avatars only, and honours the second sign-in step.

## DNA

See `Docs/Devs/OASIS_DNA_Reference.md`, section `OASIS.Security.ExternalProviders`.

## Surfaces

REST controller `ExternalAuthController`; gRPC `ExternalAuth` service and GraphQL fields (generated); npm `@oasisomniverse/web4-api` `externalAuth` module; MCP via `web4_api_call` (route catalogue); Postman folder `ExternalAuth` in the WEB4 collection.
