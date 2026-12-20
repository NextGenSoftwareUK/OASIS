// Creates only test-mode Stripe objects for the owner-labelled CI ledger fixture.
import { randomUUID } from 'node:crypto';
import { appendFile } from 'node:fs/promises';
import assert from 'node:assert/strict';

assert.equal(process.env.GITHUB_ACTIONS, 'true');
const key = process.env.OASIS_OVERAGE_STRIPE_TEST_KEY;
assert(/^(sk|rk)_test_/.test(key || ''), 'A Stripe Sandbox secret is required.');

async function stripe(method, path, fields) {
  const response = await fetch('https://api.stripe.com/v1/' + path, {
    method, headers: { Authorization: `Bearer ${key}`, ...(fields ? { 'Content-Type': 'application/x-www-form-urlencoded' } : {}) },
    ...(fields ? { body: new URLSearchParams(fields) } : {}), redirect: 'error', signal: AbortSignal.timeout(30_000),
  });
  const result = await response.json();
  assert(response.ok && !result.error, `Stripe Sandbox ${method} returned HTTP ${response.status}.`);
  assert(result.livemode === false || (method === 'DELETE' && result.deleted === true),
    'Stripe did not attest test mode for the fixture object.');
  return result;
}

if (process.argv.includes('--cleanup')) {
  const subscription = process.env.OASIS_OVERAGE_FIXTURE_SUBSCRIPTION;
  const scope = process.env.OASIS_OVERAGE_FIXTURE_SCOPE;
  if (subscription) {
    const owned = await stripe('GET', 'subscriptions/' + encodeURIComponent(subscription));
    assert.equal(owned.metadata.oasis_ledger_scope, scope);
    assert.equal(owned.metadata.oasis_fixture_owner, 'mike-gpt');
    if (owned.status !== 'canceled') await stripe('DELETE', 'subscriptions/' + encodeURIComponent(subscription));
    console.log('Owned Stripe Sandbox subscription cancelled; immutable invoice evidence retained.');
  } else if (process.env.OASIS_OVERAGE_FIXTURE_CUSTOMER) {
    const customer = await stripe('GET', 'customers/' + encodeURIComponent(process.env.OASIS_OVERAGE_FIXTURE_CUSTOMER));
    assert.equal(customer.metadata.oasis_ledger_scope, scope);
    assert.equal(customer.metadata.oasis_fixture_owner, 'mike-gpt');
    await stripe('DELETE', 'customers/' + encodeURIComponent(customer.id));
    console.log('Removed the incomplete owned test customer.');
  }
} else {
  const priceId = process.env.OASIS_OVERAGE_STRIPE_PRICE_BRONZE;
  assert(/^price_/.test(priceId || ''), 'The existing Bronze Sandbox price is required.');
  const price = await stripe('GET', 'prices/' + encodeURIComponent(priceId));
  assert(price.active && price.recurring && price.currency === 'usd');
  const user = randomUUID();
  const scope = 'oportal-overage-fixture-' + user.replaceAll('-', '');
  const metadata = { 'metadata[avatar_id]': user, 'metadata[plan_id]': 'bronze',
    'metadata[oasis_ledger_scope]': scope, 'metadata[oasis_fixture_owner]': 'mike-gpt' };
  const customer = await stripe('POST', 'customers', { name: 'OPORTAL isolated billing fixture',
    email: `${scope}@example.invalid`, ...metadata });
  await appendFile(process.env.GITHUB_ENV, `OASIS_OVERAGE_FIXTURE_USER=${user}\nOASIS_OVERAGE_FIXTURE_SCOPE=${scope}\nOASIS_OVERAGE_FIXTURE_CUSTOMER=${customer.id}\n`);
  const method = await stripe('POST', 'payment_methods/pm_card_visa/attach', { customer: customer.id });
  await stripe('POST', 'customers/' + encodeURIComponent(customer.id), { 'invoice_settings[default_payment_method]': method.id });
  const subscription = await stripe('POST', 'subscriptions', {
    customer: customer.id, 'items[0][price]': priceId, default_payment_method: method.id,
    payment_behavior: 'error_if_incomplete', ...metadata,
  });
  await appendFile(process.env.GITHUB_ENV, `OASIS_OVERAGE_FIXTURE_SUBSCRIPTION=${subscription.id}\n`);
  assert.equal(subscription.status, 'active');
  console.log('Isolated Stripe Sandbox subscription created with a separate logical ledger identity.');
}
