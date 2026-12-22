// Copies Tools/AvatarSSO (core, d.ts, brand, framework wrapper) into every Avatar SSO SDK pack and WebUI devkit of the
// STAR ODK downloads folder, so each pack carries the same button. One source: Tools/AvatarSSO.
//   node Scripts/AvatarSso/sync-sdk-packs.js <path to ".../ClientApp/public/downloads">
const fs = require('fs'), path = require('path');
const root = path.join(__dirname, '../../Tools/AvatarSSO'), dl = process.argv[2];
if (!dl || !fs.existsSync(dl)) throw new Error('give the downloads folder');
const packs = { 'oasis-avatar-sso-sdk-react': 'react', 'oasis-avatar-sso-sdk-vue': 'vue', 'oasis-avatar-sso-sdk-svelte': 'svelte', 'oasis-avatar-sso-sdk-angular': 'angular',
  'oasis-avatar-sso-sdk-nextjs': 'nextjs', 'oasis-avatar-sso-sdk-vanilla': 'vanilla', 'oasis-avatar-sso-sdk-pack': null,
  'oasis-webui-devkit-react': 'react', 'oasis-webui-devkit-vue': 'vue', 'oasis-webui-devkit-svelte': 'svelte', 'oasis-webui-devkit-angular': 'angular',
  'oasis-webui-devkit-nextjs': 'nextjs', 'oasis-webui-devkit-vanilla': 'vanilla' };
const cp = (a, b) => { fs.mkdirSync(path.dirname(b), { recursive: true }); fs.copyFileSync(a, b); };
let n = 0;
for (const [pack, fw] of Object.entries(packs)) {
  const out = path.join(dl, pack, 'sign-in-with-oasis'); if (!fs.existsSync(path.join(dl, pack))) { console.log('missing pack', pack); continue; }
  for (const f of ['oasis-avatar-sso.js', 'oasis-avatar-sso.d.ts', 'oasis-external-signin.js', 'oasis-external-signin.d.ts']) cp(path.join(root, 'src', f), path.join(out, f));
  for (const f of fs.readdirSync(path.join(root, 'brand'))) cp(path.join(root, 'brand', f), path.join(out, 'brand', f));
  if (fw) for (const f of fs.readdirSync(path.join(root, 'frameworks', fw))) cp(path.join(root, 'frameworks', fw, f), path.join(out, f));
  cp(path.join(root, 'docs', 'USAGE.md'), path.join(out, 'README.md')); n++;
}
console.log('packs updated:', n, '/', Object.keys(packs).length);
