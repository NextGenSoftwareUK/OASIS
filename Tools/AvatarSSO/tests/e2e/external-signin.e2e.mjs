// Cross-browser proof (Chromium, Firefox, WebKit) that external sign-in works with NO cookies: the return page and the API are on
// different sites (localhost vs 127.0.0.1), the way third-party-cookie blocking breaks cookie-bound flows. The mock API refuses to
// see any cookie and checks that only the page holding the verifier can redeem.
// Run: PLAYWRIGHT_ENTRY=<path to a playwright package index.mjs whose browsers are installed> node tests/e2e/external-signin.e2e.mjs
import http from 'node:http';
import crypto from 'node:crypto';
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath, pathToFileURL } from 'node:url';

const here = path.dirname(fileURLToPath(import.meta.url));
const pw = await import(pathToFileURL(process.env.PLAYWRIGHT_ENTRY || 'playwright').href);
const sha = (v) => crypto.createHash('sha256').update(v).digest('hex');

const flows = new Map(), tickets = new Map(); let sawCookie = false, setCookie = false;
function cors(req, res) { res.setHeader('Access-Control-Allow-Origin', req.headers.origin || '*'); res.setHeader('Access-Control-Allow-Headers', 'content-type, authorization'); res.setHeader('Access-Control-Allow-Methods', 'GET,POST,OPTIONS'); }
const body = (req) => new Promise((ok) => { let s = ''; req.on('data', (c) => (s += c)); req.on('end', () => ok(s ? JSON.parse(s) : {})); });

const api = http.createServer(async (req, res) => {
  cors(req, res); if (req.headers.cookie) sawCookie = true;
  const u = new URL(req.url, 'http://x');
  if (req.method === 'OPTIONS') { res.writeHead(204); return res.end(); }
  if (u.pathname === '/api/avatar/external/google/start') {
    const b = await body(req); const state = crypto.randomBytes(8).toString('hex');
    flows.set(state, { challenge: b.challenge, returnUrl: b.returnUrl });
    res.writeHead(200, { 'content-type': 'application/json' });
    return res.end(JSON.stringify({ authorizeUrl: `http://127.0.0.1:${apiPort}/provider?state=${state}`, state }));
  }
  if (u.pathname === '/provider') {            // the "provider": signs the person in and calls back
    res.writeHead(302, { location: `/api/avatar/external/google/callback?code=c&state=${u.searchParams.get('state')}` }); return res.end();
  }
  if (u.pathname === '/api/avatar/external/google/callback') {   // no cookie is needed or checked here
    const f = flows.get(u.searchParams.get('state')); flows.delete(u.searchParams.get('state'));
    const t = crypto.randomBytes(8).toString('hex'); tickets.set(t, f.challenge);
    res.writeHead(302, { location: `${f.returnUrl}#external_ticket=${t}&flow=${u.searchParams.get('state')}&provider=google`, 'referrer-policy': 'no-referrer' }); return res.end();
  }
  if (u.pathname === '/api/avatar/external/redeem') {
    const b = await body(req); const challenge = tickets.get(b.ticket); tickets.delete(b.ticket);
    if (!challenge || sha(b.verifier || '') !== challenge) { res.writeHead(400, { 'content-type': 'application/json' }); return res.end('{"error":"verifier_mismatch"}'); }
    res.writeHead(200, { 'content-type': 'application/json' }); return res.end(JSON.stringify({ status: 'signed_in', provider: 'google' }));
  }
  res.writeHead(404); res.end();
});
const src = path.resolve(here, '../../src/oasis-external-signin.js');
const site = http.createServer((req, res) => {
  if (req.url.startsWith('/lib.js')) { res.writeHead(200, { 'content-type': 'text/javascript' }); return res.end(fs.readFileSync(src)); }
  res.writeHead(200, { 'content-type': 'text/html' });
  res.end(`<!doctype html><title>t</title><div id=out>idle</div><script type=module>
    import { startExternalSignIn, isExternalReturn, completeExternalSignIn } from '/lib.js';
    const API = 'http://127.0.0.1:${apiPort}', out = document.getElementById('out');
    window.begin = () => startExternalSignIn('google', { returnUrl: location.origin + '/after', apiUrl: API });
    if (isExternalReturn()) completeExternalSignIn({ apiUrl: API }).then((r) => (out.textContent = 'ok:' + r.status), (e) => (out.textContent = 'err:' + e.message));
  </script>`);
});
let apiPort, sitePort;
await new Promise((ok) => api.listen(0, '127.0.0.1', ok)); apiPort = api.address().port;
await new Promise((ok) => site.listen(0, '127.0.0.1', ok)); sitePort = site.address().port;

let failed = 0;
for (const [name, type] of [['chromium', pw.chromium], ['firefox', pw.firefox], ['webkit', pw.webkit]]) {
  const browser = await type.launch();
  try {
    const ctx = await browser.newContext(); const page = await ctx.newPage();
    await page.goto(`http://localhost:${sitePort}/`);
    await page.evaluate(() => window.begin());
    await page.waitForFunction(() => document.getElementById('out')?.textContent.startsWith('ok:') || document.getElementById('out')?.textContent.startsWith('err:'), null, { timeout: 15000 });
    const text = await page.textContent('#out'); const hash = await page.evaluate(() => location.hash);
    const good = text === 'ok:signed_in' && hash === '';   // redeemed, and the fragment was cleared
    // a ticket landing in a different browser context (no sessionStorage verifier) must not redeem
    const flowsBefore = flows.size; const page2 = await (await browser.newContext()).newPage();
    await page2.goto(`http://localhost:${sitePort}/after#external_ticket=stolen&flow=${[...flows.keys()][0] ?? 'none'}&provider=google`);
    await page2.waitForFunction(() => document.getElementById('out')?.textContent.startsWith('err:'), null, { timeout: 15000 });
    const other = await page2.textContent('#out');
    const ok = good && /not started in this browser tab/.test(other) && !sawCookie;
    console.log(`${ok ? 'PASS' : 'FAIL'} ${name}: own=${text} other=${other} cookies=${sawCookie}`);
    if (!ok) failed++;
  } catch (e) { console.log(`FAIL ${name}: ${e.message}`); failed++; }
  finally { await browser.close(); }
}
api.close(); site.close();
process.exit(failed ? 1 : 0);
