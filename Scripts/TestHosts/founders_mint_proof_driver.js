// Runs one of the Founders site's real handlers once, against a local WEB4 and a private Solana validator. Started by
// prove_founders_mint_local.py, which sets the environment. Usage: node <this> <site-dir> <mode> <request-body-json>
// Modes: mint, config (is the shop open), create-sol, verify-sol, reconcile, and pay (the buyer's wallet sends the SOL).
// Stubbed here: api.resend.com (no email is sent; recipients are recorded) and the SOL price. The Solana connection is
// injected through the handlers' own dependencies. Any host but 127.0.0.1 is refused.
const path = require('node:path');

const [site, mode, body] = process.argv.slice(2);
const realFetch = global.fetch;
const emailedTo = [];
global.fetch = async (url, init) => {
  const host = new URL(typeof url === 'string' ? url : url.url || String(url)).hostname;
  if (host === 'api.resend.com') { emailedTo.push(...[].concat(JSON.parse(init.body).to)); return { ok: true, status: 200, text: async () => '', json: async () => ({}) }; }
  if (host !== '127.0.0.1') throw new Error('The mint proof allows the site to call only the local API, not ' + host);
  return realFetch(url, init);
};

const load = (file) => require(path.join(path.resolve(site), file));
const web3 = () => require(require.resolve('@solana/web3.js', { paths: [path.resolve(site)] }));
const connection = () => new (web3().Connection)(process.env.PROOF_SOLANA_URL, 'confirmed');

// What the buyer's page sends: one transfer to the treasury and one memo holding the order id, signed by the buyer.
async function pay({ secret, treasury, lamports, orderId, commitment = 'finalized' }) {
  const { Keypair, PublicKey, SystemProgram, Transaction, TransactionInstruction, sendAndConfirmTransaction } = web3();
  const buyer = Keypair.fromSecretKey(Uint8Array.from(secret));
  const { MEMO_PROGRAM_ID } = load('lib/verifySolTx.js');
  const transaction = new Transaction().add(
    SystemProgram.transfer({ fromPubkey: buyer.publicKey, toPubkey: new PublicKey(treasury), lamports }),
    new TransactionInstruction({ programId: new PublicKey(MEMO_PROGRAM_ID), keys: [], data: Buffer.from(orderId) }));
  // The site accepts a payment only once it is finalized; 'confirmed' returns early, to report one that is not yet.
  return { signature: await sendAndConfirmTransaction(connection(), transaction, [buyer], { commitment }) };
}

const handlers = {
  mint: () => load('api/oasis.js'),
  config: () => load('api/config.js'),
  'create-sol': () => load('api/create-sol-order.js').createHandler({
    salesPaused: false, mintReady: load('lib/mintAccount.js').mintAccountReady, getSolPriceUSD: async () => 150
  }),
  'verify-sol': () => load('api/verify-sol-payment.js').createHandler({ connection: connection() }),
  reconcile: () => load('api/reconcile-orders.js').createHandler({ connectionFor: () => connection(), historyFor: () => connection() })
};

(async () => {
  const value = JSON.parse(body);
  const res = {
    statusCode: 200, body: null,
    status(code) { this.statusCode = code; return this; },
    json(answer) { this.body = answer; return this; },
    setHeader() { return this; },
    end() { return this; }
  };
  if (mode === 'pay') res.body = await pay(value);
  else {
    const method = mode === 'config' || mode === 'reconcile' ? 'GET' : 'POST';
    await handlers[mode]()({ method, body: method === 'GET' ? {} : value, query: {}, headers: {} }, res);
  }
  process.stdout.write('\nPROOF-ANSWERS ' + JSON.stringify({ status: res.statusCode, body: res.body, emailedTo }) + '\n');
  process.exit(0);
})().catch((e) => { console.error(e); process.exit(1); });
