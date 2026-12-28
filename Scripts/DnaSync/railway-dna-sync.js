// Adds the DNA keys a Railway environment lacks (compared with Default/OASIS_DNA.json) to OASIS_DNA_JSON of WEB4-WEB10.
// Existing text is never rewritten: missing keys are inserted as minified JSON beside it, so every existing value stays
// byte-for-byte the same. Secret-named defaults are inserted empty. Values are never printed.
//
//   node Scripts/DnaSync/railway-dna-sync.js --env dev                     dry run: keys to add and resulting size
//   node Scripts/DnaSync/railway-dna-sync.js --env dev --apply             write the variables (no deploy), then
//   node Scripts/DnaSync/railway-dna-sync.js --env dev --apply --redeploy  ... and redeploy each service
//
// Railway caps one variable at 32,768 characters. A DNA longer than PART_LIMIT is split into OASIS_DNA_JSON,
// OASIS_DNA_JSON_2, ... which the Docker entrypoints join in order. Only split when the deployed image has that
// entrypoint (its log says "OASIS_DNA.json written (N bytes from M part(s))"); pass --image-joins-parts to confirm.
// A dated pre-change copy of each service's DNA is written to --backup-dir (default: none; pass a private folder).
const fs = require('fs'), path = require('path'), cp = require('child_process');
const j = require('./jsonc'), { merge } = require('./merge');

const PROJECT = '712f50f6-3b7b-46d4-b229-44b49922f16b';
const SERVICES = ['WEB4 OASIS API', 'WEB5 STAR API', 'WEB6 AI API', 'WEB7 SYMBIOTIC API', 'WEB8 IGN API',
  'WEB9 SINGULARITIY API', 'WEB10 THE SOURCE API'];
const PART_LIMIT = 32000;
const arg = n => { const i = process.argv.indexOf(n); return i > 0 ? process.argv[i + 1] : undefined; };
const has = n => process.argv.includes(n);
const ENV = arg('--env');
if (!['dev', 'staging', 'production'].includes(ENV)) throw new Error('--env dev|staging|production is required');
const APPLY = has('--apply'), REDEPLOY = has('--redeploy'), JOINS = has('--image-joins-parts'), BACKUP = arg('--backup-dir');
const only = arg('--service');

// On Windows the npm shim (railway.cmd) needs a shell, which would re-parse arguments; call the real binary instead.
const RAILWAY = process.env.RAILWAY_BIN || (process.platform === 'win32'
  ? path.join(cp.execSync('npm root -g', { encoding: 'utf8' }).trim(), '@railway', 'cli', 'bin', 'railway.exe') : 'railway');
const railway = (args, input) => cp.execFileSync(RAILWAY, [...args, '-p', PROJECT, '-e', ENV], { input, encoding: 'utf8', maxBuffer: 1 << 26 });
const q = s => s;
const vars = s => JSON.parse(railway(['variable', 'list', '-s', q(s), '--json']));
const partNames = v => {
  const names = ['OASIS_DNA_JSON'];
  for (let n = 2; v['OASIS_DNA_JSON_' + n] !== undefined; n++) names.push('OASIS_DNA_JSON_' + n);
  return names;
};
const dnaOf = v => partNames(v).map(n => v[n]).join('');

const flat = (o, p = '', a = {}) => {
  if (o && typeof o === 'object' && !Array.isArray(o)) { for (const k in o) flat(o[k], p + '/' + k, a); } else a[p] = JSON.stringify(o);
  return a;
};
const tpl = j.parse(fs.readFileSync(path.join(__dirname, '../../OASIS Architecture/NextGenSoftware.OASIS.API.DNA/Default/OASIS_DNA.json'), 'utf8'));
const tplPaths = j.paths(tpl);

function verify(name, before, after) {
  const a = flat(JSON.parse(before)), b = flat(JSON.parse(after));
  const changed = Object.keys(a).filter(p => !(p in b) ? a[p] !== 'null' : a[p] !== b[p]);
  if (changed.length) throw new Error(`${name}: ${changed.length} existing values would change`);
  const keys = new Set(j.paths(JSON.parse(after)));
  const missing = tplPaths.filter(p => !keys.has(p));
  if (missing.length) throw new Error(`${name}: still missing ${missing.length} keys`);
}

// Splits after a comma where possible, never inside a UTF-16 surrogate pair.
function split(text) {
  const parts = [];
  let rest = text;
  while (rest.length > PART_LIMIT) {
    let cut = rest.lastIndexOf(',', PART_LIMIT);
    if (cut < PART_LIMIT / 2) cut = PART_LIMIT;
    else cut += 1;
    if (/[\uDC00-\uDFFF]/.test(rest[cut])) cut -= 1;
    parts.push(rest.slice(0, cut));
    rest = rest.slice(cut);
  }
  parts.push(rest);
  return parts;
}

// --service takes the full name or its first word (WEB5); a name that matches nothing is an error, not a no-op.
const selected = SERVICES.filter(s => !only || s === only || s.split(' ')[0] === only);
if (!selected.length) throw new Error(`--service ${only} matches none of: ${SERVICES.join(', ')}`);
for (const service of selected) {
  const v = vars(service);
  if (v.OASIS_DNA_JSON === undefined) throw new Error(`${service}: OASIS_DNA_JSON is not set`);
  const oldNames = partNames(v);
  const before = dnaOf(v);
  // A hosted DNA that lacks PlanType must not receive the template's plan: a plan limits which providers are used.
  const { text, added } = merge(before, tpl, { '/OASIS/SubscriptionConfig/PlanType': null }, { compact: true });
  verify(service, before, text);
  const parts = split(text);
  console.log(`${ENV} ${service.padEnd(22)} +${String(added.length).padStart(3)} keys, ${before.length} -> ${text.length} chars, ${parts.length} part(s)` +
    (text === before ? ' (already complete)' : ''));
  if (!APPLY || text === before) continue;
  if (parts.length > 1 && !JOINS) throw new Error(`${service}: needs ${parts.length} parts; confirm the deployed image joins parts with --image-joins-parts`);
  if (BACKUP) fs.writeFileSync(path.join(BACKUP, `${ENV}__${service.split(' ')[0]}__${new Date().toISOString().slice(0, 10)}.json`), before, { mode: 0o600 });
  // Continuation parts first, the head last, then drop stale higher parts: the join is valid again once the head is set.
  for (let n = parts.length; n >= 1; n--) {
    const key = n === 1 ? 'OASIS_DNA_JSON' : 'OASIS_DNA_JSON_' + n;
    railway(['variable', 'set', key, '--stdin', '-s', q(service), '--skip-deploys', '--json'], parts[n - 1]);
  }
  for (const stale of oldNames.slice(parts.length)) railway(['variable', 'delete', stale, '-s', q(service), '--json']);
  const back = vars(service);
  if (dnaOf(back) !== text) throw new Error(`${service}: read-back differs from what was written`);
  if (partNames(back).length !== parts.length) throw new Error(`${service}: unexpected part count after write`);
  console.log(`  written and read back (${parts.length} part(s))`);
  if (REDEPLOY) { railway(['redeploy', '-s', q(service), '-y']); console.log('  redeploy requested'); }
}
console.log(APPLY ? 'APPLIED' : 'dry run only (no --apply)');
