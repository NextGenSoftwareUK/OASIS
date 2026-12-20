// Run with the existing dev WEB4 Railway environment. No credential is printed or written to disk.
import { spawnSync } from 'node:child_process';

const key = process.env.STRIPE_SECRET_KEY;
if (!key || !/^(?:sk|rk)_test_/.test(key)) throw new Error('A Stripe Sandbox secret is required.');
const response = await fetch('https://api.stripe.com/v1/invoices?limit=1', {
  headers: { Authorization: `Bearer ${key}` }, redirect: 'error', signal: AbortSignal.timeout(30_000),
});
const body = await response.json();
if (!response.ok || !Array.isArray(body.data) || body.data.some(invoice => invoice.livemode !== false))
  throw new Error('The Stripe Sandbox invoice read was not confirmed.');

const isolated = process.argv.includes('--isolated-oasis');
const repository = isolated ? 'NextGenSoftwareUK/OASIS' : 'NextGenSoftwareUK/OPORTAL-JS';
const secrets = { OASIS_OVERAGE_STRIPE_TEST_KEY: key };
if (isolated) {
  const dna = process.env.OASIS_DNA_JSON || '';
  const configuredPrices = [...dna.matchAll(/"PriceBronze"\s*:\s*"(price_[A-Za-z0-9]+)"/g)];
  const priceId = process.env.STRIPE_PRICE_BRONZE || (configuredPrices.length === 1 ? configuredPrices[0][1] : null);
  if (!/^price_/.test(priceId || '')) throw new Error('The dev Bronze Stripe price is required.');
  const priceResponse = await fetch('https://api.stripe.com/v1/prices/' + encodeURIComponent(priceId), {
    headers: { Authorization: `Bearer ${key}` }, redirect: 'error', signal: AbortSignal.timeout(30_000),
  });
  const price = await priceResponse.json();
  if (!priceResponse.ok || price.livemode !== false || !price.active || !price.recurring)
    throw new Error(`The configured Bronze price must be an active recurring Sandbox price (HTTP ${priceResponse.status}).`);
  secrets.OASIS_OVERAGE_STRIPE_PRICE_BRONZE = priceId;
}
for (const [name, value] of Object.entries(secrets)) {
  const result = spawnSync('gh', ['secret', 'set', name, '--repo', repository], {
    input: value, encoding: 'utf8', stdio: ['pipe', 'pipe', 'pipe'],
  });
  if (result.status !== 0) throw new Error(`Could not bind the verified Sandbox setting ${name}.`);
}
console.log(`Verified Stripe Sandbox access and bound the protected CI settings for ${repository}.`);
