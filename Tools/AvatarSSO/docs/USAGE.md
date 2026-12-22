# Sign In With OASIS Avatar

One button, one flow: the site sends the browser to the OASIS sign-in hub, the avatar approves, the site gets a code and exchanges it (authorization code + PKCE S256, public client: no secret in the browser). The id_token is RS256 and verified against the server's key set. One OASIS login serves every OASIS site (single sign-on).

## 1. Register your site (once)
Ask OASIS to register a client: a `client_id` and your exact redirect URI(s). Nothing secret is needed for a browser app.

## 2. Add the button
```html
<oasis-signin-button client-id="YOUR_CLIENT_ID" redirect-uri="https://your.site/callback"
  variant="light|dark|outline" size="small|medium|large|icon" text="signin|signup|continue" text-only></oasis-signin-button>
```
In React, Vue, Svelte, Angular or Next.js use the wrapper in this folder (`OasisSignInButton`, same props). The button shows a spinner and disables itself while the hub opens.

## 3. Finish on your redirect page
```js
import { OasisAvatarSSO } from './oasis-avatar-sso.js';
const sso = new OasisAvatarSSO({ clientId: 'YOUR_CLIENT_ID', redirectUri: 'https://your.site/callback' });
if (sso.isCallback()) { const session = await sso.handleCallback(); /* session.avatar, session.accessToken */ }
```
`handleCallback` checks `state`, exchanges the code with the PKCE verifier, verifies the RS256 id_token (key id from `/oauth/jwks`, audience, expiry, nonce) and reads `/oauth/userinfo`. Your backend should never trust a browser-supplied avatar: call `/oauth/userinfo` with the access token.

## Brand
Use the files in `brand/` unchanged: `signin-light.svg`, `signin-dark.svg`, `signin-outline.svg` and the `oasis-mark.svg` mark. Keep a 44 px touch target and the label "Sign in with OASIS Avatar", "Sign up with OASIS Avatar" or "Continue with OASIS Avatar".
