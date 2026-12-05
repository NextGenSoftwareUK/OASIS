'use strict';

const assert = require('node:assert/strict');
const fs = require('node:fs/promises');
const https = require('node:https');
const { execFileSync } = require('node:child_process');
const path = require('node:path');
const { once } = require('node:events');
const { Readable } = require('node:stream');
const { pipeline } = require('node:stream/promises');
const { randomUUID } = require('node:crypto');
const { setTimeout: delay } = require('node:timers/promises');

const developmentOrigin = 'https://dev.api.web4.oasisomniverse.one';
const forwardedHeaders = ['accept', 'authorization', 'content-type', 'cookie', 'idempotency-key', 'origin'];

async function run(tls) {
  assert.equal(process.env.GITHUB_ACTIONS, 'true');
  const api = new URL(process.env.OASIS_STARTUP_API_URL);
  assert.equal(api.protocol, 'http:');
  assert.equal(api.hostname, '127.0.0.1');
  assert.ok(api.port);
  assert.equal(api.href, api.origin + '/');
  const siteRoot = await fs.realpath(process.env.OASIS_SANDBOX_SITE_ROOT);
  const runtime = await fs.realpath(process.env.OASIS_PROFILE_BROWSER_RUNTIME);
  const { chromium } = require(path.join(runtime, 'node_modules/playwright-core'));
  const html = await fs.readFile(path.join(siteRoot, 'web4-sandbox.html'), 'utf8');
  assert.ok(html.includes("const SANDBOX = '" + developmentOrigin + "';"));

  let origin;
  const expectedPosts = {
    '/api/sandbox/session': 2,
    '/api/data/save-holon': 1,
    '/api/avatar/revoke-token': 2
  };
  const observedPosts = Object.fromEntries(Object.keys(expectedPosts).map(route => [route, 0]));
  const server = https.createServer(tls, async (request, response) => {
    try {
      const url = new URL(request.url, origin);
      assert.equal(url.origin, origin);
      if (url.pathname.startsWith('/api/')) {
        const headers = new Headers();
        for (const name of forwardedHeaders) {
          if (typeof request.headers[name] === 'string') headers.set(name, request.headers[name]);
        }
        headers.set('x-forwarded-proto', 'https');
        const method = request.method;
        if (method === 'POST' && Object.hasOwn(expectedPosts, url.pathname)) {
          observedPosts[url.pathname]++;
          assert.ok(observedPosts[url.pathname] <= expectedPosts[url.pathname], 'Unexpected repeat of an owned sandbox write');
        }
        const options = { method, headers, redirect: 'manual', signal: AbortSignal.timeout(45000) };
        if (method !== 'GET' && method !== 'HEAD') {
          options.body = Readable.toWeb(request);
          options.duplex = 'half';
        }
        const upstream = await fetch(new URL(url.pathname + url.search, api), options);
        assert.ok(upstream.status < 300 || upstream.status >= 400, 'Owned API must not redirect');
        response.statusCode = upstream.status;
        for (const name of ['content-type', 'x-oasis-operation-id']) {
          if (upstream.headers.has(name)) response.setHeader(name, upstream.headers.get(name));
        }
        const cookies = upstream.headers.getSetCookie();
        if (cookies.length) response.setHeader('set-cookie', cookies);
        if (upstream.body) await pipeline(Readable.fromWeb(upstream.body), response);
        else response.end();
        return;
      }
      if (url.pathname === '/web4-sandbox.html') {
        response.setHeader('content-type', 'text/html; charset=utf-8');
        response.end(html.replaceAll(developmentOrigin, origin));
        return;
      }
      if (/^\/[a-zA-Z0-9_-]+\.js$/.test(url.pathname)) {
        const file = await fs.realpath(path.join(siteRoot, url.pathname.slice(1)));
        assert.equal(path.dirname(file), siteRoot);
        response.setHeader('content-type', 'application/javascript; charset=utf-8');
        response.end(await fs.readFile(file));
        return;
      }
      response.writeHead(404).end();
    } catch {
      if (!response.headersSent) response.writeHead(502);
      response.end();
    }
  });

  server.listen(0, '127.0.0.1');
  await once(server, 'listening');
  origin = 'https://127.0.0.1:' + server.address().port;
  const title = 'Owned CQL ' + randomUUID();
  let browser;
  try {
    browser = await chromium.launch({ channel: 'chrome', headless: true });
    async function session() {
      const context = await browser.newContext({ serviceWorkers: 'block', ignoreHTTPSErrors: true });
      await context.route('**/*', route => {
        if (new URL(route.request().url()).origin === origin) return route.continue();
        return route.abort();
      });
      const page = await context.newPage();
      await page.goto(origin + '/web4-sandbox.html');
      const issued = page.waitForResponse(response => response.url() === origin + '/api/sandbox/session'
        && response.request().method() === 'POST');
      await page.locator('#demo-btn').click();
      const reply = await issued;
      assert.equal(reply.status(), 200, 'Owned demo session was not issued');
      const { isError, result } = await reply.json();
      assert.equal(isError, false, 'Owned demo session reported an error');
      assert.match(result.id, /^[0-9a-f-]{36}$/i);
      assert.ok((await context.cookies()).some(cookie => cookie.name === 'refreshToken' && cookie.secure && cookie.httpOnly));
      await page.locator('#signout-btn').waitFor({ state: 'visible' });
      return { context, page, avatarId: result.id };
    }
    const replicaProviders = ['Neo4jOASIS', 'SQLLiteDBOASIS'];
    const allProviders = ['MongoDBOASIS', ...replicaProviders];
    async function read({ page }, id, provider = 'MongoDBOASIS', paired = false) {
      await page.locator('[data-tab="cql"]').click();
      await page.waitForFunction(() => !document.querySelector('#cql-run').disabled);
      await page.locator('#cql-provider').selectOption(provider);
      const source = { orderBy: 'Id', take: 2,
        filters: [{ field: 'Id', scalar: 'Guid', operator: 'In', value: [id] }] };
      const endpoint = paired ? '/api/data/query-cql/federation' : '/api/data/query-cql';
      if (paired) await page.locator('#cql-preset').selectOption('federation');
      const body = paired
        ? { scope: 'Named', providers: allProviders, source, identityMode: 'PreserveCopies',
          take: 3, maximumProviderAttempts: 3 }
        : { provider, ...source };
      await page.locator('#cql-request').fill(JSON.stringify(body));
      const query = page.waitForResponse(response => response.url() === origin + endpoint
        && response.request().method() === 'POST');
      await page.locator('#cql-run').click();
      assert.equal((await query).status(), 200, 'Owned CQL request failed');
      await page.waitForFunction(() => {
        const run = document.querySelector('#cql-run');
        return !run.disabled && document.querySelector('#cql-response').textContent.length > 0;
      });
      const response = JSON.parse(await page.locator('#cql-response').textContent());
      const result = response.result && typeof response.result.isError === 'boolean' ? response.result : response;
      assert.equal(result.isError, false, 'Owned CQL response reported an error');
      assert.ok(Array.isArray(result.result?.rows), 'Owned CQL response did not contain rows');
      return result.result.rows;
    }
    async function finish({ context, page }) {
      try {
        const revoked = page.waitForResponse(response => response.url() === origin + '/api/avatar/revoke-token'
          && response.request().method() === 'POST');
        await page.locator('#signout-btn').click();
        const reply = await revoked;
        assert.equal(reply.status(), 200, 'Owned session revocation failed');
        const payload = await reply.json();
        assert.equal(payload.result?.isError, false, 'Owned revocation reported an error');
        assert.ok(!(await context.cookies()).some(cookie => cookie.name === 'refreshToken'));
      } finally {
        await context.close();
      }
    }

    const owner = await session();
    const id = randomUUID();
    let visitorId;
    let version;
    try {
      const saved = await owner.page.evaluate(async ({ id, name }) => {
        const response = await call('POST', 'data/save-holon', {
          operationId: crypto.randomUUID(),
          holon: { id, name, description: 'Owned browser qualification', isPublic: false },
          providerType: 'MongoDBOASIS', expectedRevisions: { [id]: null },
          saveChildren: false, autoReplicationMode: 'ON', waitForAutoReplicationResult: true
        });
        const holon = response.result;
        return { saved: response.isSaved, id: holon?.id, ownerId: holon?.createdByAvatarId,
          isPublic: holon?.isPublic, version: holon?.version };
      }, { id, name: title });
      assert.deepEqual(saved, { saved: true, id, ownerId: owner.avatarId, isPublic: false, version: 1 });
      version = saved.version;
      function exactCopy(row) {
        assert.equal(row?.id, id);
        assert.equal(row.name, title);
        assert.equal(row.description, 'Owned browser qualification');
        assert.equal(row.version, saved.version);
      }
      const sourceRows = await read(owner, id);
      assert.equal(sourceRows.length, 1);
      exactCopy(sourceRows[0]);
      await owner.page.locator('#cql-results').getByText(title, { exact: true }).waitFor();
      for (const provider of replicaProviders) {
        const deadline = performance.now() + 15000;
        let rows = await read(owner, id, provider);
        while (rows.length === 0 && performance.now() < deadline) {
          // The V2 replication outbox can deliver after the write acknowledgement.
          await delay(1000);
          rows = await read(owner, id, provider);
        }
        assert.equal(rows.length, 1);
        exactCopy(rows[0]);
      }
      const paired = await read(owner, id, 'MongoDBOASIS', true);
      assert.deepEqual(paired.map(item => item.selected.provider).sort(), [...allProviders].sort());
      for (const item of paired) exactCopy(item.selected.row);
      assert.equal(await owner.page.locator('#cql-results').getByText(title, { exact: true }).count(), 3);
      const visitor = await session();
      visitorId = visitor.avatarId;
      try {
        assert.notEqual(visitor.avatarId, owner.avatarId);
        assert.deepEqual(await read(visitor, id, 'MongoDBOASIS', true), []);
        assert.equal(await visitor.page.locator('#cql-results').getByText(title, { exact: true }).count(), 0);
      } finally {
        await finish(visitor);
      }
    } finally {
      await finish(owner);
    }
    assert.deepEqual(observedPosts, expectedPosts);
    process.stdout.write(JSON.stringify({ originalOwnerRenderedPrivateRow: true, pairedPhysicalCopies: 3,
      replicaProviders, foreignPrivateRows: 0, sandboxSessionsRevoked: 2,
      cohort: { ownerAvatarId: owner.avatarId, visitorAvatarId: visitorId, recordId: id, version } }) + '\n');
  } finally {
    try {
      if (browser) await browser.close();
    } finally {
      server.closeAllConnections();
      server.close();
      await once(server, 'close');
    }
  }
}

async function qualify() {
  assert.equal(process.env.GITHUB_ACTIONS, 'true');
  const temp = await fs.realpath(process.env.RUNNER_TEMP);
  const directory = await fs.mkdtemp(path.join(temp, 'oasis-sandbox-tls-'));
  try {
    const key = path.join(directory, 'loopback.key');
    const cert = path.join(directory, 'loopback.crt');
    execFileSync('openssl', ['req', '-x509', '-newkey', 'rsa:2048', '-nodes', '-days', '1',
      '-subj', '/CN=127.0.0.1', '-addext', 'subjectAltName=IP:127.0.0.1',
      '-keyout', key, '-out', cert], { stdio: 'ignore' });
    await run({ key: await fs.readFile(key), cert: await fs.readFile(cert) });
  } finally {
    await fs.rm(directory, { recursive: true });
  }
}

qualify().catch(error => {
  process.stderr.write((error.stack || String(error)) + '\n');
  process.exitCode = 1;
});
