// Brings every DNA copy up to the current schema (Default/OASIS_DNA.json) without changing existing values: missing sections and
// keys are inserted as text (comments survive); a null section is filled with its defaults. Secrets are never printed.
//
//   node Scripts/DnaSync/sync-dna-copies.js            dry run: what would be added to each copy
//   node Scripts/DnaSync/sync-dna-copies.js --apply    write the changes
//
// Run from the repo root. The dev connection key is read from WEB4 dev in the OASIS Railway project.
// This script writes local files only. Railway DNA is changed by railway-dna-sync.js, the one writer that handles the
// split OASIS_DNA_JSON, OASIS_DNA_JSON_2, ... parts. Dated .bak copies are kept beside the backup files. Set OASIS_DNA_BACKUP_DIR to the
// folder that holds DEV/OASIS_DNA.json and LIVE/OASIS_DNA.json (default C:/Source/BACKUP).
const fs = require('fs'), cp = require('child_process'), crypto = require('crypto'), j = require('./jsonc'), { merge } = require('./merge');
const BACKUP_DIR = process.env.OASIS_DNA_BACKUP_DIR || 'C:/Source/BACKUP';
const APPLY = process.argv.includes('--apply');
const tplText = fs.readFileSync(require('path').join(__dirname, '../../OASIS Architecture/NextGenSoftware.OASIS.API.DNA/Default/OASIS_DNA.json'), 'utf8');
const tpl = j.parse(tplText);
const flat = (o, p = '', a = {}) => { if (o && typeof o === 'object' && !Array.isArray(o)) { for (const k in o) flat(o[k], p + '/' + k, a); } else a[p] = o; return a; };
const railVars = s => JSON.parse(cp.execSync(`railway variables --project 712f50f6-3b7b-46d4-b229-44b49922f16b --environment dev --service "${s}" --json`, { encoding: 'utf8', maxBuffer: 1 << 26 }));

// The DNA may be split into OASIS_DNA_JSON, OASIS_DNA_JSON_2, ... (Railway's 32,768-character limit); join them in order.
const joinedDna = v => { let t = v.OASIS_DNA_JSON || ''; for (let n = 2; v['OASIS_DNA_JSON_' + n]; n++) t += v['OASIS_DNA_JSON_' + n]; return t; };
const devKey = j.parse(joinedDna(railVars('WEB4 OASIS API'))).OASIS.NativeImport.ConnectionEncryptionKey;
if (!devKey || devKey.length < 32) throw new Error('dev connection key missing on WEB4');
const liveKey = crypto.randomBytes(48).toString('base64');
const GRANT_PUB = 'OASIS_OFFLINE_GRANT_SIGNING_PUBLIC_KEY';

const overridesFor = key => ({
  '/OASIS/NativeImport/ConnectionEncryptionKey': key,
  '/OASIS/OfflineSessionGrants/SigningPublicKeyEnvironmentVariable': GRANT_PUB,
});

function check(name, before, after) {
  const a = flat(j.parse(before)), b = flat(j.parse(after)), t = flat(tpl);
  const changed = Object.keys(a).filter(p => a[p] !== null && JSON.stringify(a[p]) !== JSON.stringify(b[p]));
  const nullFilled = Object.keys(a).filter(p => a[p] === null && !(p in b));
  const missing = Object.keys(t).filter(p => !(p in b));
  if (changed.length) throw new Error(`${name}: existing values changed: ${changed.slice(0, 5)}`);
  if (missing.length) throw new Error(`${name}: still missing ${missing.length}, e.g. ${missing.slice(0, 3)}`);
  const comments = s => (s.match(/^\s*\/\//gm) || []).length;
  if (comments(before) !== comments(after)) throw new Error(`${name}: comment lines changed`);
  return nullFilled.length;
}

const jobs = [];
// Files (comments kept). Dev copies take the dev key; live gets its own.
const file = (name, path, key) => jobs.push({ name, path, key });
file('backup DEV', BACKUP_DIR + '/DEV/OASIS_DNA.json', devKey);
file('backup LIVE', BACKUP_DIR + '/LIVE/OASIS_DNA.json', liveKey);
file('local ONODE', 'C:/Source/OASIS/ONODE/NextGenSoftware.OASIS.API.ONODE.WebAPI/OASIS_DNA.json', devKey);
file('local STAR WebAPI', 'C:/Source/OASIS/STAR ODK/NextGenSoftware.OASIS.STAR.WebAPI/OASIS_DNA.json', devKey);
// Copies tracked in git (STAR DNA template, harness copies) change by commit; check_dna_key_sync.py checks them.

for (const job of jobs) {
  // Local working copies (ONODE, STAR WebAPI) exist only where a developer created them; say so instead of failing.
  if (job.name.startsWith('local') && !fs.existsSync(job.path)) { console.log(`${job.name.padEnd(36)} absent on this machine`); continue; }
  const before = fs.readFileSync(job.path, 'utf8');
  const overrides = job.key ? overridesFor(job.key) : { '/OASIS/OfflineSessionGrants/SigningPublicKeyEnvironmentVariable': GRANT_PUB };
  const { text, added } = merge(before, tpl, overrides);
  const nulls = check(job.name, before, text);
  console.log(`${job.name.padEnd(36)} +${String(added.length).padStart(3)} keys/sections (${nulls} null sections filled)${text === before ? ' (already current)' : ''}`);
  if (!APPLY || text === before) continue;
  const stamp = job.name.startsWith('backup') ? job.path + '.pre-' + new Date().toISOString().slice(0, 10) + '.bak' : null;
  if (stamp && !fs.existsSync(stamp)) fs.copyFileSync(job.path, stamp);
  fs.writeFileSync(job.path, text);
}
console.log(APPLY ? 'APPLIED' : 'dry run only (no --apply)');
