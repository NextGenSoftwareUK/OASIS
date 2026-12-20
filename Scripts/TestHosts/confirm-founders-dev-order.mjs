import assert from 'node:assert/strict';
import { createRequire } from 'node:module';

const origin = 'https://dev.founders.oasisomniverse.one';
const orderId = process.env.FOUNDERS_TEST_ORDER_ID;
const intentId = process.env.FOUNDERS_TEST_PAYMENT_INTENT_ID;
const clientSecret = process.env.FOUNDERS_TEST_CLIENT_SECRET;
assert(orderId && intentId?.startsWith('pi_') && clientSecret?.startsWith(`${intentId}_secret_`), 'Provide the owned disposable order and PaymentIntent.');
const configResponse = await fetch(`${origin}/api/config`, { signal: AbortSignal.timeout(20_000) });
const config = await configResponse.json();
assert(configResponse.ok && config.testMode === true && config.stripePk?.startsWith('pk_test_'), 'Founders must expose Stripe test mode.');
const require = createRequire(process.env.OPORTAL_E2E_PACKAGE_JSON);
const { chromium } = require('@playwright/test');
const browser = await chromium.launch({ channel: process.env.OPORTAL_TEST_BROWSER_CHANNEL || undefined });

try {
  const page = await browser.newPage();
  await page.goto(`${origin}/api/config`);
  await page.addScriptTag({ url: 'https://js.stripe.com/v3/' });
  const intent = await page.evaluate(async ({ key, secret }) => {
    const stripe = Stripe(key);
    const { paymentIntent, error } = await stripe.retrievePaymentIntent(secret);
    if (error || !paymentIntent) return null;
    if (paymentIntent.livemode !== false || paymentIntent.status !== 'requires_payment_method')
      return { id: paymentIntent.id, livemode: paymentIntent.livemode, status: paymentIntent.status };
    const container = document.createElement('div');
    container.id = 'founders-fixture-card';
    document.body.append(container);
    const elements = stripe.elements();
    const card = elements.create('card', { hidePostalCode: true });
    card.mount(container);
    window.__foundersFixture = { stripe, card };
    return { id: paymentIntent.id, livemode: paymentIntent.livemode, status: paymentIntent.status };
  }, { key: config.stripePk, secret: clientSecret });
  assert(intent?.id === intentId && intent.livemode === false, 'PaymentIntent was not independently confirmed in Sandbox.');
  if (intent.status === 'requires_payment_method') {
    const card = page.locator('#founders-fixture-card').frameLocator('iframe');
    await card.locator('[name="cardnumber"]').fill('4242424242424242');
    await card.locator('[name="exp-date"]').fill('1230');
    await card.locator('[name="cvc"]').fill('123');
    const confirmed = await page.evaluate(async secret => {
      const { stripe, card } = window.__foundersFixture;
      const { paymentIntent, error } = await stripe.confirmCardPayment(secret, {
        payment_method: { card, billing_details: { name: 'Founders dev fixture', email: 'delivered@resend.dev' } },
      });
      return error ? null : { id: paymentIntent.id, livemode: paymentIntent.livemode, status: paymentIntent.status };
    }, clientSecret);
    assert(confirmed?.id === intentId && confirmed.livemode === false && confirmed.status === 'succeeded', 'Sandbox payment was not acknowledged.');
  } else {
    assert.equal(intent.status, 'succeeded', 'The existing Test PaymentIntent is neither payable nor confirmed.');
  }

  const verification = await fetch(`${origin}/api/verify-card-payment`, {
    method: 'POST', headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ paymentIntentId: intentId, orderId }), signal: AbortSignal.timeout(30_000),
  });
  const body = await verification.json();
  assert(verification.ok && body.success === true, 'Founders did not accept the exact Sandbox payment.');
  console.log('Founders accepted the disposable test-mode payment.');
} finally {
  await browser.close();
}
