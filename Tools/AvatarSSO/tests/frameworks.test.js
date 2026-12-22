import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync, readdirSync } from 'node:fs';
const f = p => readFileSync(new URL('../frameworks/' + p, import.meta.url), 'utf8');
const files = { react: 'react/OasisSignInButton.tsx', vue: 'vue/OasisSignInButton.vue', svelte: 'svelte/OasisSignInButton.svelte', angular: 'angular/oasis-signin-button.component.ts', nextjs: 'nextjs/OasisSignInButton.tsx', vanilla: 'vanilla/index.html' };
for (const [fw, p] of Object.entries(files)) test(fw + ' wrapper exists and drives the shared element or core', () => {
  const t = f(p); assert.match(t, /oasis-signin-button|OasisSignInButton|OasisAvatarSSO/);
  if (fw !== 'nextjs') assert.match(t, /client-id|clientId/);
});
test('wrappers never hold a secret or call a removed endpoint', () => { for (const p of Object.values(files)) assert.doesNotMatch(f(p), /client_secret|\/avatar\/session|REACT_APP_OASIS/i); });
test('every variant and size is a documented attribute value', () => { for (const v of ['light', 'dark', 'outline', 'small', 'large', 'icon']) assert.match(readFileSync(new URL('../src/oasis-avatar-sso.js', import.meta.url), 'utf8'), new RegExp(v)); });
test('brand assets exist for every variant', () => assert.deepEqual(readdirSync(new URL('../brand/', import.meta.url)).sort(), ['oasis-mark.svg', 'signin-dark.svg', 'signin-light.svg', 'signin-outline.svg']));
