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

## Sign in to OASIS with Google, Apple, Microsoft, Facebook, X or GitHub

The other direction: your OASIS sign-in page offers "Continue with Google" and the rest. Providers must be enabled on the server (DNA `OASIS.Security.ExternalProviders`) and your page's origin listed in `AllowedReturnOrigins`.

```js
import { listExternalProviders, startExternalSignIn, isExternalReturn, completeExternalSignIn } from './oasis-external-signin.js';

const providers = await listExternalProviders();                       // e.g. ['google','github']
button.onclick = () => startExternalSignIn('google', { returnUrl: location.origin + '/login' });  // button: busy + "Opening Google..."

if (isExternalReturn()) {
  const r = await completeExternalSignIn();                            // redeems the one-time ticket (it arrives in the #fragment) over fetch; pass { token } when linking. The client keeps a one-time verifier in sessionStorage, so the ticket can only be redeemed in the tab that started the flow, and no cookies are needed (works with third-party cookies blocked)
  if (r.status === 'signed_in' || r.status === 'signed_up') useSession(r.avatar);       // JWT + refresh token
  else if (r.status === 'link_required') showMessage(r.message);                         // same email exists: sign in, then link from your profile
  else showError(r.message);
}
```

To link a provider to the signed-in avatar: `startExternalSignIn('github', { returnUrl, link: true, token: avatarJwt })`. Unlink: `DELETE /api/avatar/external/{provider}` (SDK: `externalAuth.unlink`). No token is ever put in a URL.

### Linking when the avatar has a second factor

If the avatar has MFA on, `completeExternalSignIn({ token })` throws an error whose `code` is `second_factor_required` (or `second_factor_invalid` after a wrong code). The ticket and the page's verifier are kept, so ask for the authenticator code and call again with `{ token, secondFactorCode }` (or `recoveryCode`).
