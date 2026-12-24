// Runs the Founders site's real mint handler once or more for one order, against a local WEB4.
// Started by prove_founders_mint_devnet.py, which sets the environment. Usage: node <this> <site-dir> <orderId> <times>
// The only stub: requests to api.resend.com are answered here, so no email is sent. Any other host but 127.0.0.1
// is refused.
const path = require('node:path');

const [site, orderId, times] = process.argv.slice(2);
const realFetch = global.fetch;
let emailsStubbed = 0;
global.fetch = async (url, init) => {
  const host = new URL(typeof url === 'string' ? url : url.url || String(url)).hostname;
  if (host === 'api.resend.com') { emailsStubbed++; return { ok: true, status: 200, text: async () => '', json: async () => ({}) }; }
  if (host !== '127.0.0.1') throw new Error('The mint proof allows the site to call only the local API, not ' + host);
  return realFetch(url, init);
};

const handler = require(path.join(path.resolve(site), 'api', 'oasis.js'));

(async () => {
  const answers = [];
  for (let i = 0; i < Number(times); i++) {
    const res = {
      statusCode: 200, body: null,
      status(code) { this.statusCode = code; return this; },
      json(body) { this.body = body; return this; },
      setHeader() { return this; },
      end() { return this; }
    };
    await handler({ method: 'POST', body: { orderId }, query: {}, headers: {} }, res);
    answers.push({ status: res.statusCode, body: res.body });
  }
  process.stdout.write('\nPROOF-ANSWERS ' + JSON.stringify({ answers, emailsStubbed }) + '\n');
  process.exit(0);
})().catch((e) => { console.error(e); process.exit(1); });
