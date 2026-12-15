const { captureAndAudit } = require('./sandbox-visual-review.cjs');
'use strict';

const assert = require('node:assert/strict');
const fs = require('node:fs/promises');
const http = require('node:http');
const { once } = require('node:events');
const { randomUUID } = require('node:crypto');
const path = require('node:path');

async function run() {
  assert.equal(process.env.GITHUB_ACTIONS, 'true');
  const backend = new URL(process.env.HOLONET_UI_TEST_BACKEND);
  assert.equal(backend.protocol, 'https:');
  assert.equal(backend.href, backend.origin + '/');
  assert.notEqual(backend.hostname, 'api.sandbox.holonet.oasisomniverse.one');
  const playwright = require(path.join(process.env.PLAYWRIGHT_RUNTIME, 'node_modules/playwright-core'));
  const engine = process.env.UI_ENGINE;
  assert.ok(['chromium', 'firefox', 'webkit'].includes(engine));
  const size = process.env.UI_SIZE;
  const profiles = { desktop: { width: 1440, height: 900 }, ipad: playwright.devices['iPad (gen 7)'].viewport,
    pixel7: playwright.devices['Pixel 7'].viewport };
  assert.ok(Object.hasOwn(profiles, size));
  const screenshots = process.env.UI_SCREENSHOTS;
  await fs.mkdir(screenshots, { recursive: true });
  const html = await fs.readFile(path.join(process.env.HOLONET_UI_SITE, 'index.html'));
  const server = http.createServer((request, response) => {
    if (request.url !== '/') return response.writeHead(404).end();
    response.writeHead(200, { 'Content-Type': 'text/html; charset=utf-8' }).end(html);
  });
  server.listen(0, '127.0.0.1');
  await once(server, 'listening');
  const origin = 'http://127.0.0.1:' + server.address().port;
  let browser;
  try {
    browser = await playwright[engine].launch();
    const context = await browser.newContext({ viewport: profiles[size], hasTouch: size !== 'desktop',
      isMobile: engine !== 'firefox' && size !== 'desktop', serviceWorkers: 'block' });
    await context.addInitScript(value => localStorage.setItem('holonet-sandbox-api', value), backend.origin);
    await context.route('**/*', route => {
      const request = new URL(route.request().url());
      if (request.origin === origin || (request.origin === backend.origin && request.pathname.startsWith('/api/')))
        return route.continue();
      return route.abort();
    });
    const page = await context.newPage();
    page.setDefaultTimeout(120000);
    const visualFailures = [];
    const shot = name => captureAndAudit(page, name, screenshots, visualFailures);
    const action = async (button, method, predicate, stage) => {
      let release;
      const gate = new Promise(resolve => { release = resolve; });
      const matches = url => url.origin === backend.origin && predicate(url.pathname);
      const handler = async route => {
        if (route.request().method() === method) await gate;
        await route.continue();
      };
      await page.route(matches, handler);
      const response = page.waitForResponse(reply => matches(new URL(reply.url())) && reply.request().method() === method);
      // If the DOM check fails, the response waiter must not cause an unhandled rejection.
      response.catch(() => {});
      try {
        await button.click();
        await button.locator('.spin').waitFor({ state: 'visible' });
        assert.ok(await button.isDisabled(), 'Action must be disabled while waiting');
        assert.equal(await button.getAttribute('aria-busy'), 'true');
        assert.match(await button.innerText(), stage);
        release();
        assert.ok((await response).ok(), 'The isolated HoloNET backend must acknowledge the action');
        await button.locator('.spin').waitFor({ state: 'hidden' });
      } finally {
        release();
        await page.unroute(matches, handler);
      }
    };
    await page.goto(origin);
    await page.getByText('Connected to a Holochain conductor', { exact: true }).waitFor();
    const nonce = 'ui-' + randomUUID();
    const storePath = pathname => pathname.startsWith('/api/store/') && pathname.endsWith('/' + nonce);
    await page.locator('#key').fill(nonce);
    await page.locator('#value').fill(nonce);
    await action(page.locator('#store-form button[type=submit]'), 'PUT', storePath, /Saving/);
    const row = page.locator('#store-rows tr').filter({ hasText: nonce });
    await row.waitFor();
    assert.deepEqual(await row.locator('td').allTextContents(), [nonce, nonce, 'Delete']);
    await shot('your-data');
    await action(row.getByRole('button', { name: 'Delete' }), 'DELETE', storePath, /Deleting/);
    await row.waitFor({ state: 'detached' });
    await page.locator('#tab-board').click();
    await page.locator('#board-name').fill('CI test account');
    await page.locator('#board-text').fill(nonce);
    await action(page.locator('#board-form button[type=submit]'), 'POST', p => p === '/api/board', /Posting/);
    await page.locator('#board-list').getByText(nonce, { exact: true }).waitFor();
    await action(page.locator('#board-refresh'), 'GET', p => p === '/api/board', /Refreshing/);
    await page.locator('#board-list').getByText(nonce, { exact: true }).waitFor();
    await shot('shared-board');
    await page.locator('#tab-demos').click();
    for (const name of ['api', 'client', 'orm', 'hypernet']) {
      const chip = page.locator('#demo-chips [data-name="' + name + '"]');
      await chip.click();
      assert.equal(await chip.getAttribute('aria-pressed'), 'true');
      assert.ok((await page.locator('#demo-code').innerText()).trim());
      await action(page.locator('#demo-run'), 'POST', p => p === '/api/demos/' + name + '/run', /Running/);
      assert.equal((await page.locator('#demo-err').innerText()).trim(), '');
      assert.doesNotMatch(await page.locator('#demo-out').innerText(), /^(?:\s*|\(no output\)|Running.*|The result appears here\.)$/);
      await shot('demo-' + name);
    }
    assert.equal(visualFailures.length, 0, visualFailures.join('\n'));
  } finally {
    try { await browser?.close(); }
    finally {
      server.closeAllConnections();
      await new Promise(resolve => server.close(resolve));
    }
  }
}

run().catch(error => { console.error(error); process.exitCode = 1; });
