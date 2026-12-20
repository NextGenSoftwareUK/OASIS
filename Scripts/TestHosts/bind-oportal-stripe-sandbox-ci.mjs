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

const result = spawnSync('gh', ['secret', 'set', 'OASIS_OVERAGE_STRIPE_TEST_KEY', '--repo', 'NextGenSoftwareUK/OPORTAL-JS'], {
  input: key, encoding: 'utf8', stdio: ['pipe', 'pipe', 'pipe'],
});
if (result.status !== 0) throw new Error('Could not bind the verified test credential to the protected OPORTAL CI secret.');
console.log('Verified test-mode Stripe invoice access and bound the protected OPORTAL CI secret.');
