const assert = require('node:assert/strict');
const fs = require('node:fs/promises');
const http = require('node:http');
const path = require('node:path');

async function main() {
  const root = path.resolve(process.env.OASIS_STARTUP_PORTAL_ROOT);
  const { chromium } = require(path.resolve(process.env.OASIS_PROFILE_BROWSER_RUNTIME, 'node_modules/playwright-core'));
  const [worker, portal, manifest, favicon, icon] = await Promise.all(
    ['sw.js', 'portal.html', 'manifest.webmanifest', 'favicon.svg', 'assets/icons/icon-192.png']
      .map(file => fs.readFile(path.join(root, file))));
  const files = new Map([
    ['/verify', ['text/html', '<!doctype html><title>Owned service-worker check</title>']],
    ['/sw.js', ['text/javascript', worker]],
    ['/portal.html', ['text/html', portal]],
    ['/manifest.webmanifest', ['application/manifest+json', manifest]],
    ['/favicon.svg', ['image/svg+xml', favicon]],
    ['/assets/icons/icon-192.png', ['image/png', icon]],
    ['/assets/cache-check.txt', ['text/plain', 'public asset']],
    ['/assets/private-check.txt', ['text/plain', 'private asset', 'private, no-store']],
    ['/api/cache-check', ['text/plain', 'network API fixture']]
  ]);
  let available = true;
  const server = http.createServer((request, response) => {
    if (!available) { request.socket.destroy(); return; }
    const resource = files.get(new URL(request.url, 'http://127.0.0.1').pathname);
    if (!resource) { response.writeHead(404); response.end(); return; }
    const [type, bytes, cacheControl] = resource;
    response.writeHead(200, { 'Content-Type': type, ...(cacheControl ? { 'Cache-Control': cacheControl } : {}) });
    response.end(bytes);
  });
  await new Promise(resolve => server.listen(0, '127.0.0.1', resolve));
  const origin = 'http://127.0.0.1:' + server.address().port;
  let browser;
  try {
    browser = await chromium.launch({
      executablePath: '/usr/bin/google-chrome',
      args: ['--host-resolver-rules=MAP * ~NOTFOUND, EXCLUDE 127.0.0.1']
    });
    const context = await browser.newContext({ serviceWorkers: 'allow' });
    const page = await context.newPage();
    page.setDefaultTimeout(15000);
    await page.goto(origin + '/verify');
    await page.evaluate(async () => {
      await caches.open('oportal-shell-v1');
      await caches.open('other-owned-test-feature');
      await navigator.serviceWorker.register('/sw.js');
    });
    await page.waitForFunction(() => Boolean(navigator.serviceWorker.controller));
    const evidence = await page.evaluate(async () => {
      const names = await caches.keys();
      const api = await fetch('/api/cache-check');
      const asset = await fetch('/assets/cache-check.txt');
      const privateAsset = await fetch('/assets/private-check.txt');
      return {
        oldPortalCacheRemoved: !names.includes('oportal-shell-v1'),
        unrelatedCachePreserved: names.includes('other-owned-test-feature'),
        apiBody: await api.text(),
        assetBody: await asset.text(),
        privateBody: await privateAsset.text()
      };
    });
    assert.deepEqual(evidence, {
      oldPortalCacheRemoved: true, unrelatedCachePreserved: true,
      apiBody: 'network API fixture', assetBody: 'public asset', privateBody: 'private asset'
    });
    await page.waitForFunction(async () => Boolean(await (await caches.open('oportal-shell-v2')).match('/assets/cache-check.txt')));
    available = false;
    await context.setOffline(true);
    const offline = await page.evaluate(async () => {
      const cache = await caches.open('oportal-shell-v2');
      let apiUnavailable = false;
      try { await fetch('/api/cache-check'); } catch { apiUnavailable = true; }
      return {
        apiUnavailable,
        noCachedApi: !(await cache.match('/api/cache-check')),
        noPrivateResponseCached: !(await cache.match('/assets/private-check.txt')),
        cachedAsset: await fetch('/assets/cache-check.txt').then(response => response.text())
      };
    });
    assert.deepEqual(offline, { apiUnavailable: true, noCachedApi: true, noPrivateResponseCached: true, cachedAsset: 'public asset' });
    const shell = await page.goto(origin + '/subscription?tab=usage', { waitUntil: 'commit' });
    assert.equal(shell.fromServiceWorker(), true);
    assert.deepEqual(await shell.body(), portal);
    await context.close();
  } finally {
    if (browser) await browser.close();
    await new Promise(resolve => server.close(resolve));
  }
  console.log('OPORTAL worker: scoped activation, network-only API, private-response exclusion, offline asset, and exact offline shell passed.');
}

main().catch(error => { console.error(error.message); process.exitCode = 1; });
