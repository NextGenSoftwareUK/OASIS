// Runs one of the Founders site's real handlers once, against a local WEB4: the mint handler, or the public
// config GET that says whether the shop is open. Started by prove_founders_mint_local.py, which sets the environment.
// Usage: node <this> <site-dir> mint|config <request-body-json>
// The only stub: requests to api.resend.com are answered here, so no email is sent. Any other host but 127.0.0.1
// is refused.
const path = require('node:path');

const [site, mode, body] = process.argv.slice(2);
const realFetch = global.fetch;
let emailsStubbed = 0;
global.fetch = async (url, init) => {
  const host = new URL(typeof url === 'string' ? url : url.url || String(url)).hostname;
  if (host === 'api.resend.com') { emailsStubbed++; return { ok: true, status: 200, text: async () => '', json: async () => ({}) }; }
  if (host !== '127.0.0.1') throw new Error('The mint proof allows the site to call only the local API, not ' + host);
  return realFetch(url, init);
};

const handler = require(path.join(path.resolve(site), 'api', mode === 'config' ? 'config.js' : 'oasis.js'));

(async () => {
  const res = {
    statusCode: 200, body: null,
    status(code) { this.statusCode = code; return this; },
    json(value) { this.body = value; return this; },
    setHeader() { return this; },
    end() { return this; }
  };
  const request = mode === 'config' ? { method: 'GET', body: {} } : { method: 'POST', body: JSON.parse(body) };
  await handler({ ...request, query: {}, headers: {} }, res);
  process.stdout.write('\nPROOF-ANSWERS ' + JSON.stringify({ status: res.statusCode, body: res.body, emailsStubbed }) + '\n');
  process.exit(0);
})().catch((e) => { console.error(e); process.exit(1); });
