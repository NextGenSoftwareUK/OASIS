# External sign-in API (WEB4)

Sign up, sign in and link with Google, Apple, Microsoft, Facebook, X and GitHub. Base path `/api/avatar/external`. Every provider is off until it is enabled in the DNA (`OASIS.Security.ExternalProviders.<Provider>`: `Enabled`, `ClientId`, `ClientSecret`).

## Flow

1. The page calls `POST /api/avatar/external/{provider}/start` over fetch with `credentials: "include"` and `{ "returnUrl": "https://your.site/after" }`. It receives `{ "authorizeUrl": "..." }` and an HttpOnly, Secure, SameSite=None cookie (`oasis_ext_bind`, ten minutes) that binds the flow to this browser. The page navigates to the URL.
2. The person signs in at the provider. The provider calls `GET` (Apple: `POST`) `/api/avatar/external/{provider}/callback`. The server checks the state and that the binding cookie belongs to the flow (another browser gets 400 `wrong_browser` and no redirect), exchanges the code, and for OIDC providers validates the ID token (RS256, issuer, audience, expiry, nonce) against the provider's published keys.
3. The server redirects the browser to `returnUrl#external_ticket=<id>&provider=<name>`. The ticket is in the URL fragment, so it is never sent to a server, logged or leaked through Referer (the redirect also carries `Referrer-Policy: no-referrer`). No token is ever placed in a URL. Nothing has been signed in or linked yet: the callback only proves who the provider says the person is.
4. The page reads the fragment, clears it, and calls `POST /api/avatar/external/redeem` with `{ "ticket": "<id>" }` over fetch (`credentials: "include"`). Only the browser holding the binding cookie can redeem; the sign-in, sign-up or link happens here. The ticket is single use and lives two minutes. For a link flow the request must also carry the bearer token of the avatar that started it, and that token must come from a sign-in in the last ten minutes (403 `recent_sign_in_required` otherwise); the owner is emailed that a sign-in method was added.

`returnUrl` must start with an origin listed in `OASIS.Security.ExternalProviders.AllowedReturnOrigins` (https, or http on loopback). Anything else is refused with 400.

## Endpoints

| Verb and route | Auth | Purpose |
|---|---|---|
| `GET /api/avatar/external/providers` | none | Names of the enabled providers, for the button row. |
| `POST /api/avatar/external/{provider}/start` | none; bearer token when `link` is true | Body `{ returnUrl, link }`. With `link: true` the signed-in avatar will be linked to the provider account. Returns `{ authorizeUrl }`. 404 for an unknown or disabled provider. |
| `GET` / `POST /api/avatar/external/{provider}/callback` | none (provider redirect) | Browser redirect from the provider. Not for SDK use. |
| `POST /api/avatar/external/redeem` | binding cookie; bearer token when linking | Body `{ ticket }`. Returns `{ status, message, errorCode, provider, email, avatar }`. |
| `DELETE /api/avatar/external/{provider}` | bearer | Removes the link. Refused when it is the avatar's only way to sign in. |

## Result `status`

| status | Meaning |
|---|---|
| `signed_in` | The account was already linked; `avatar` carries the JWT and refresh token. |
| `signed_up` | A new avatar was created, verified and linked, and `avatar` carries the session. Only an email the provider vouched for can create an avatar. |
| `linked` | A signed-in avatar linked the provider account. |
| `link_required` | An avatar with the same email already exists. Nothing was changed. Its owner signs in and starts the flow again with `link: true`. |
| `error` | See `errorCode` and `message`. |

Error codes: `EXTERNAL_DENIED`, `EXTERNAL_FAILED`, `EXTERNAL_NO_EMAIL`, `EXTERNAL_ACCOUNT_TAKEN`, `EXTERNAL_ACCOUNT_CLAIM_BUSY`, `EXTERNAL_AVATAR_UNVERIFIED`, `EXTERNAL_ACCOUNT_LAST_SIGN_IN`, `EXTERNAL_EMAIL_UNVERIFIED`, `EXTERNAL_LOOKUP_FAILED`, `EXTERNAL_PROVIDER_ALREADY_LINKED`.

## Rules the server enforces

- The email is never used to merge accounts. An existing avatar is linked only by its own signed-in owner.
- A provider account (`<provider>:<subject>`) belongs to at most one avatar. The link is written to the avatar's metadata (`external.<provider>`); a temporary, expiring claim holon (120 seconds) is taken before the save with a create-only conditional write, so of two concurrent requests exactly one wins; an expired claim is replaced at the revision just read, and release deletes only the holder's own claim. Linking a different account of a provider that is already linked is refused (`EXTERNAL_PROVIDER_ALREADY_LINKED`): unlink first.
- An avatar is never created from an email the provider did not vouch for. Facebook does not assert that its email is verified and X shares no email, so for both a person signs up with email first and then links the provider from their profile (`EXTERNAL_EMAIL_UNVERIFIED`). If the email lookup fails, nothing is created (`EXTERNAL_LOOKUP_FAILED`).
- An avatar created through a provider has no password of its own (`external.passwordUnset`); the last-sign-in guard stops it unlinking its only provider until it sets one.
- Microsoft: the Entra app registration must request the optional claim `xms_edov` (email domain owner verified); identities are keyed on the provider subject, never the email.
- `OASIS.Security.ExternalProviders.PublicBaseUrl` is required (no fallback to the Host header); `start` returns 503 without it. At most 10,000 flows are open at once (429 beyond that), on top of the per-IP rate limiter.
- CORS: the configured `AllowedReturnOrigins` (and only for `/api/avatar/external`) may send credentials, so the binding cookie works from those sites. Browsers that block third-party cookies need the site and the API on the same site.
- Sign-in is for verified avatars only, and honours the second sign-in step.

## DNA

See `Docs/Devs/OASIS_DNA_Reference.md`, section `OASIS.Security.ExternalProviders`.

## Surfaces

REST controller `ExternalAuthController`; gRPC `ExternalAuth` service and GraphQL fields (generated); npm `@oasisomniverse/web4-api` `externalAuth` module; MCP via `web4_api_call` (route catalogue); Postman folder `ExternalAuth` in the WEB4 collection.

## Rotating the secrets

`ClientSecret` and `Apple.PrivateKey` live inside `OASIS_DNA_JSON` like every other secret. David rotates them with the hidden-input script, for example `python Scripts/Security/rotate_dna_secret.py --path OASIS.Security.ExternalProviders.Google.ClientSecret --env prod` (any provider path works; the same for `Apple.PrivateKey`). No endpoint returns the DNA, so neither value is ever served.
