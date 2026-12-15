'use strict';

const assert = require('node:assert/strict');
const fs = require('node:fs/promises');
const https = require('node:https');
const { execFileSync } = require('node:child_process');
const path = require('node:path');
const { once } = require('node:events');
const { Readable } = require('node:stream');
const { pipeline } = require('node:stream/promises');
const { createHash, randomUUID } = require('node:crypto');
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
  const publicProfiles = JSON.parse(process.env.OASIS_SANDBOX_BROWSER_PUBLIC_PROFILES || '[]');
  assert.ok(Array.isArray(publicProfiles));
  assert.ok(publicProfiles.every(({ provider, metadataKey, keys }) =>
    typeof provider === 'string' && /^[A-Za-z][A-Za-z0-9]{0,63}OASIS$/.test(provider)
    && Array.isArray(keys) && new Set(keys).size === 3 && keys.length === 3
    && (metadataKey === null
      ? keys.every(key => /^[a-f0-9]{8}(?:-[a-f0-9]{4}){3}-[a-f0-9]{12}$/.test(key))
      : typeof metadataKey === 'string' && /^[A-Za-z][A-Za-z0-9_.]{0,63}$/.test(metadataKey))));
  assert.equal(new Set(publicProfiles.map(row => row.provider)).size, publicProfiles.length);
  if (process.env.OASIS_SANDBOX_BROWSER_NATIVE_SQL === 'true')
    assert.ok(publicProfiles.length > 0, 'Native SQL requires at least one owned provider profile');

  const urbitState = process.env.OASIS_SANDBOX_URBIT_BROWSER_STATE;
  const coreStores = process.env.OASIS_SANDBOX_BROWSER_CORE_STORES === 'true';
  const storageQueryId = process.env.OASIS_SANDBOX_STORAGE_QUERY_ID;
  const additionalStore = process.env.OASIS_SANDBOX_BROWSER_ROUTING_STORE;
  const queryOnly = process.env.OASIS_SANDBOX_BROWSER_QUERY_ONLY === 'true';
  if (queryOnly) assert.equal(coreStores, true);
  const visibleRouting = coreStores && !queryOnly && process.env.OASIS_SANDBOX_BROWSER_BALANCING === 'true';
  const routesPreparedCopy = process.env.OASIS_SANDBOX_BROWSER_PREPARED_ROUTING === 'true';
  if (routesPreparedCopy) assert.ok(publicProfiles.length > 0 && !coreStores, 'Prepared routing requires an owned native example');
  assert.ok(!urbitState || !publicProfiles.length, 'Run the private Urbit browser separately');
  assert.ok(!coreStores || (!urbitState && !publicProfiles.length), 'Run the core stores separately');
  let origin;
  const expectedPosts = {
    '/api/sandbox/session': 2,
    '/api/data/save-holon': 1 + 2 * (publicProfiles.length + Number(Boolean(urbitState)) + Number(coreStores)) + Number(visibleRouting) + Number(Boolean(storageQueryId)),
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
        const timeout = url.pathname === '/api/data/query-cql/ask' ? 110000 : 45000;
        const options = { method, headers, redirect: 'manual', signal: AbortSignal.timeout(timeout) };
        if (method !== 'GET' && method !== 'HEAD') {
          options.body = Readable.toWeb(request);
          options.duplex = 'half';
        }
        const upstream = await fetch(new URL(url.pathname + url.search, api), options);
        assert.ok(upstream.status < 300 || upstream.status >= 400, 'Owned API must not redirect');
        response.statusCode = upstream.status;
        for (const name of ['content-type', 'x-oasis-operation-id', 'x-oasis-cql-path']) {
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
    function cqlFailure(endpoint, status, code) {
      const safeCode = typeof code === 'string' && /^[A-Z0-9_]{3,80}$/.test(code) ? code : null;
      const error = new Error('Owned CQL ' + endpoint + ' returned HTTP ' + status + (safeCode ? ' ' + safeCode : ''));
      error.cqlFailure = { status, code: safeCode };
      return error;
    }
    async function queryRows(page, endpoint, trigger = "#cql-run") {
      const query = page.waitForResponse(response => response.url() === origin + endpoint
        && response.request().method() === 'POST', { timeout: 45000 });
      await page.locator(trigger).click();
      const reply = await query;
      if (reply.status() !== 200) {
        const body = await reply.json().catch(() => null);
        throw cqlFailure(endpoint, reply.status(), body?.result?.errorCode ?? body?.errorCode);
      }
      const operation = await reply.headerValue('x-oasis-operation-id');
      assert.match(operation ?? '', /^[0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12}$/i,
        'The shipping usage ledger did not acknowledge the CQL operation');
      await page.waitForFunction(id => {
        const run = document.querySelector('#cql-run');
        const acknowledgement = document.querySelector('#cql-operation').textContent.split('\n');
        return !run.disabled && acknowledgement.includes('Operation ID: ' + id)
          && document.querySelector('#cql-response').textContent.length > 0;
      }, operation);
      const response = JSON.parse(await page.locator('#cql-response').textContent());
      const result = response.result && typeof response.result.isError === 'boolean' ? response.result : response;
      if (result.isError !== false) throw cqlFailure(endpoint, reply.status(), result.errorCode);
      assert.ok(Array.isArray(result.result?.rows), 'Owned CQL response did not contain rows');
      const rows = result.result.rows;
      const renderedIds = await page.locator('#cql-results tbody tr td:nth-child(5)').allTextContents();
      assert.deepEqual(renderedIds, rows.map(row => (row.selected?.row ?? row).id),
        'The browser did not render the exact CQL row identities');
      return rows;
    }
    async function read({ page }, id, provider = 'MongoDBOASIS', paired = false) {
      await page.locator('[data-tab="cql"]').click();
      await page.waitForFunction(() => !document.querySelector('#cql-run').disabled);
      await page.locator('#cql-provider').selectOption(provider);
      const ids = Array.isArray(id) ? id : [id];
      const source = { orderBy: 'Id', take: Math.max(2, ids.length), includeMetadata: true,
        filters: [{ field: 'Id', scalar: 'Guid', operator: 'In', value: ids }] };
      const endpoint = paired ? '/api/data/query-cql/federation' : '/api/data/query-cql';
      if (paired) await page.locator('#cql-preset').selectOption('federation');
      const body = paired
        ? { scope: 'Named', providers: allProviders, source, identityMode: 'PreserveCopies',
          take: Math.max(3, ids.length * allProviders.length), maximumProviderAttempts: 3 }
        : { provider, ...source };
      await page.locator('#cql-request').fill(JSON.stringify(body));
      return queryRows(page, endpoint);
    }
    let sqliteReadinessRetries = 0;
    async function readReplicas(owner, ids, expectedCount, provider) {
      const deadline = performance.now() + 30000;
      for (;;) {
        try {
          const rows = await read(owner, ids, provider);
          if (rows.length >= expectedCount || performance.now() >= deadline) {
            assert.equal(rows.length, expectedCount, provider + ' replica row count did not settle within the owned outbox window.');
            return rows;
          }
        } catch (error) {
          const failure = error.cqlFailure;
          // During outbox delivery, SQLite can refuse a read before the replica is available.
          if (provider !== 'SQLLiteDBOASIS' || failure?.status !== 503 ||
              failure.code !== 'CQL_QUERY_FAILED' || performance.now() >= deadline) throw error;
          sqliteReadinessRetries++;
        }
        await delay(1000);
      }
    }

    function assertPublicKeys(rows, profile, count) {
      const keys = rows.map(row => profile.metadataKey === null ? row.id : row.metadata?.[profile.metadataKey]).sort();
      assert.deepEqual(keys, profile.keys.slice(0, count).sort());
    }
    async function publicRows({ page }, profile, suffix, paired) {
      // Space complete catalogue reads on the anonymous Web3.bio profile tier.
      if (profile.provider === 'ENSOffchainOASIS') await delay(5000);
      await page.locator('#cql-provider').selectOption(profile.provider);
      await page.locator('#cql-preset').selectOption('host:' + (paired ? 'mongo-' : '') + 'public-' + suffix);
      return queryRows(page, '/api/data/query-cql' + (paired ? '/federation' : ''));
    }
    function picked(rows, provider) {
      return rows.map(item => item.selected).filter(item => item.provider === provider).map(item => item.row);
    }
    async function prepareSnapshots(page, expected) {
      await page.locator('#cql-prepare').click();
      await page.waitForFunction(message => {
        const note = document.querySelector('#cql-note');
        return note.textContent.startsWith(message) || note.classList.contains('err');
      }, expected, { timeout: 60000 });
      const note = await page.locator('#cql-note').textContent();
      if (!note.startsWith(expected)) {
        const detail = note.replace(/[A-Za-z0-9_-]{24,}(?:\.[A-Za-z0-9_-]{12,})*/g, '[redacted]');
        throw new Error('Browser snapshot preparation failed: ' + detail.slice(0, 220));
      }
    }
    async function preparePublicCopies(owner, profile, markStage) {
      const { page } = owner;
      await page.locator('[data-tab="cql"]').click();
      markStage('native');
      const native = await publicRows(owner, profile, 'records', false);
      assertPublicKeys(native, profile, 3);
      assertPublicKeys(await publicRows(owner, profile, 'subset', false), profile, 2);
      await page.locator('#cql-preset').selectOption('host:mongo-public-records');
      markStage('preparation');
      if (profile.provider === 'ENSOffchainOASIS') await delay(5000);
      await prepareSnapshots(page, '2 saved · 0 already prepared.');
      markStage('pairing');
      const byId = profile.metadataKey === null;
      const all = byId ? await queryRows(page, '/api/data/query-cql/federation')
        : await publicRows(owner, profile, 'records', true);
      let subset;
      if (byId) {
        await page.locator('#cql-preset').selectOption('host:mongo-public-subset');
        await prepareSnapshots(page, '0 saved · 2 already prepared.');
        subset = await queryRows(page, '/api/data/query-cql/federation');
        await page.locator('#cql-preset').selectOption('host:mongo-public-records');
      } else {
        subset = await publicRows(owner, profile, 'subset', true);
      }
      assert.equal(all.length, 5);
      assert.equal(subset.length, 4);
      assertPublicKeys(picked(all, profile.provider), profile, 3);
      assertPublicKeys(picked(subset, profile.provider), profile, 2);
      const mapFields = {
        GOMapOASIS: ['GOMapRouteKey', 'GOMapRouteJson', 'GOMapResponseSha256', 'GOMapDistanceMetres', 'GOMapDurationSeconds'],
        MapLibreOASIS: ['MapLibreStyleKey', 'MapLibreStyleJson', 'MapLibreStyleJsonSha256', 'MapLibreContentBytes'],
      }[profile.provider] ?? [];
      const mapPayload = row => Object.fromEntries(mapFields.map(key => [key, row.metadata?.[key]]));
      const observedMaps = new Map(mapFields.length ? native.map(row => [row.metadata[mapFields[0]], mapPayload(row)]) : []);
      const checkHolonym = profile.provider === 'HolonymOASIS';
      const holonymFields = ['HolonymNativeId', 'HolonymSchemaId', 'HolonymChainId', 'HolonymAttester',
        'HolonymCircuitIdRaw', 'HolonymPublicValuesJson', 'HolonymDataHex', 'HolonymTransactionHash',
        'HolonymAttestTimestamp', 'HolonymValidUntil', 'HolonymRevoked', 'HolonymRevokeTimestamp', 'HolonymRecipientsJson'];
      const holonymPayload = row => {
        const fields = holonymFields.map(key => {
          assert.ok(Object.hasOwn(row.metadata, key), 'Missing reviewed attestation field ' + key);
          return row.metadata[key];
        });
        return { id: fields[0], digest: createHash('sha256').update(JSON.stringify(fields)).digest('hex') };
      };
      const nativeHolonym = new Map(checkHolonym ? native.map(row => {
        const payload = holonymPayload(row);
        return [payload.id, payload.digest];
      }) : []);
      const checkOwnedNostr = profile.provider === 'NostrOASIS' && process.env.OASIS_SANDBOX_OWNED_NOSTR === 'true';
      const nostrFields = ['NostrEventId', 'NostrPublicKey', 'NostrCreatedAt', 'NostrKind', 'NostrContent',
        'NostrTagsJson', 'NostrSignature', 'NostrObservationPolicy'];
      const signedNote = row => Object.fromEntries(nostrFields.map(key => {
        const value = row.metadata?.[key];
        assert.equal(typeof value, 'string', 'Missing native signed note field ' + key);
        return [key, value];
      }));
      const nativeNotes = new Map(checkOwnedNostr ? native.map(row => [row.metadata.NostrEventId, signedNote(row)]) : []);
      const copyFacts = rows => rows.map(row => ({
        id: row.id, name: row.name, description: row.description, version: row.version,
        ...(profile.provider === 'ActivityPubOASIS' ? { repliesCount: row.metadata?.MastodonRepliesCount } : {}),
        ...(checkHolonym ? { holonym: holonymPayload(row) } : {}),
        ...(checkOwnedNostr ? { nostr: signedNote(row) } : {}),
        ...(mapFields.length ? { mapPayload: mapPayload(row) } : {}),
      })).sort((a, b) => a.id.localeCompare(b.id));
      const copies = copyFacts(picked(all, 'MongoDBOASIS'));
      assert.equal(copies.length, 2);
      if (checkOwnedNostr) for (const copy of copies) {
        assert.match(copy.nostr.NostrSignature, /^[0-9a-f]{128}$/);
        assert.deepEqual(copy.nostr, nativeNotes.get(copy.nostr.NostrEventId));
      }
      if (checkHolonym) for (const row of copies) assert.equal(row.holonym.digest, nativeHolonym.get(row.holonym.id));
      if (mapFields.length) {
        for (const copy of copies) {
          assert.equal(typeof copy.mapPayload[mapFields[1]], 'string');
          assert.ok(copy.mapPayload[mapFields[1]].length > 0);
          assert.match(copy.mapPayload[mapFields[2]], /^[0-9a-f]{64}$/i);
          assert.ok(mapFields.slice(3).every(key => Number.isFinite(copy.mapPayload[key])));
          assert.deepEqual(copy.mapPayload, observedMaps.get(copy.mapPayload[mapFields[0]]));
        }
      }
      assert.deepEqual(copyFacts(picked(subset, 'MongoDBOASIS')), copies);
      const ids = copies.map(row => row.id);
      assert.equal(new Set(ids).size, 2);
      assert.ok(copies.every(row => /^[a-f0-9-]{36}$/i.test(row.id) && row.version === 1));
      if (profile.provider === 'ActivityPubOASIS')
        assert.ok(copies.every(row => Number.isSafeInteger(row.repliesCount) && row.repliesCount >= 0));
      markStage('repeat-preparation');
      if (profile.provider === 'ENSOffchainOASIS') await delay(5000);
      await prepareSnapshots(page, '0 saved · 2 already prepared.');
      markStage('replicas');
      for (const provider of replicaProviders) {
        assert.deepEqual(copyFacts(await readReplicas(owner, ids, 2, provider)), copies);
      }
      return { native: [3, 2], paired: [5, 4], copies: ids, replicaProviders, copyFacts: copies };
    }
    async function waitForUrbitOwner(owner) {
      const state = await fs.realpath(urbitState);
      const temp = await fs.realpath(process.env.RUNNER_TEMP);
      assert.equal(path.dirname(state), temp);
      const ownerFile = path.join(state, 'owner.tmp');
      await fs.writeFile(ownerFile, JSON.stringify({ ownerId: owner.avatarId }), { flag: 'wx', mode: 0o600 });
      await fs.rename(ownerFile, path.join(state, 'owner.json'));
      const deadline = performance.now() + 120000;
      do {
        const text = await fs.readFile(path.join(state, 'ready.json'), 'utf8').catch(error => {
          if (error.code !== 'ENOENT') throw error;
          return null;
        });
        if (text) {
          const ready = JSON.parse(text);
          assert.equal(ready.ownerId, owner.avatarId, 'Reconfigured Urbit must preserve the signed-in owner');
          assert.ok(Array.isArray(ready.ids) && ready.ids.length === 3 && new Set(ready.ids).size === 3 &&
            ready.ids.every(id => /^[a-f0-9]{8}(?:-[a-f0-9]{4}){3}-[a-f0-9]{12}$/.test(id)));
          await owner.page.evaluate(() => window.cqlPlayground.syncAuth());
          return ready.ids;
        }
        await delay(500);
      } while (performance.now() < deadline);
      throw new Error('Owned Urbit API did not acknowledge its private source configuration.');
    }

    async function privateUrbitRows({ page }, ids, paired = false) {
      const provider = 'UrbitOASIS';
      await page.locator('[data-tab="cql"]').click();
      await page.waitForFunction(() => !document.querySelector('#cql-run').disabled);
      await page.locator('#cql-provider').selectOption('MongoDBOASIS');
      const source = { orderBy: 'None', take: 25, includeMetadata: true,
        filters: [{ field: 'Id', scalar: 'Guid', operator: 'In', value: ids }] };
      if (paired) await page.locator('#cql-preset').selectOption('federation');
      await page.locator('#cql-request').fill(JSON.stringify(paired
        ? { scope: 'Named', providers: ['MongoDBOASIS', provider], source, identityMode: 'PreserveCopies',
          take: 25, maximumProviderAttempts: 2 }
        : { provider, ...source }));
      return queryRows(page, paired ? '/api/data/query-cql/federation' : '/api/data/query-cql');
    }

    async function verifyPrivateUrbit(owner, visitor, nativeIds) {
      const provider = 'UrbitOASIS';
      const shape = rows => rows.map(row => ({
        id: row.id, name: row.name, isPublic: row.isPublic, owner: row.createdByAvatarId,
        metadata: Object.fromEntries(Object.entries(row.metadata ?? {}).filter(([key]) => /^(UrbitBookPageId|Contact(Nickname|Bio|Status)|Overlay(Nickname|Bio|Status))$/.test(key)))
      })).sort((a, b) => a.id.localeCompare(b.id));
      const full = shape(await privateUrbitRows(owner, nativeIds));
      const subset = shape(await privateUrbitRows(owner, nativeIds.slice(0, 2)));
      assert.deepEqual(full.map(row => row.id), [...nativeIds].sort());
      assert.deepEqual(subset, full.filter(row => nativeIds.slice(0, 2).includes(row.id)));
      assert.ok(full.every(row => row.owner === owner.avatarId && row.isPublic === false));
      for (const row of full) {
        assert.ok(/^0v[1-3]$/.test(row.metadata.UrbitBookPageId));
        assert.match(row.metadata.OverlayNickname, /^COSMIC synthetic page [1-3]$/);
      }
      const copies = subset.map(row => ({ ...row, id: randomUUID() }));
      for (const copy of copies) {
        const saved = await owner.page.evaluate(async row => {
          const result = await call('POST', 'data/save-holon', {
            operationId: crypto.randomUUID(),
            holon: { id: row.id, name: row.name, isPublic: false, metaData: row.metadata },
            providerType: 'MongoDBOASIS', expectedRevisions: { [row.id]: null }, saveChildren: false,
            autoReplicationMode: 'ON', waitForAutoReplicationResult: true
          });
          return { isSaved: result.isSaved, id: result.result?.id, owner: result.result?.createdByAvatarId };
        }, copy);
        assert.deepEqual(saved, { isSaved: true, id: copy.id, owner: owner.avatarId });
      }
      const ids = copies.map(row => row.id).sort();
      const expectedCopies = copies.sort((a, b) => a.id.localeCompare(b.id));
      for (const [keys, expectedNative] of [[nativeIds, full], [nativeIds.slice(0, 2), subset]]) {
        const paired = await privateUrbitRows(owner, [...keys, ...ids], true);
        assert.equal(paired.length, expectedNative.length + 2);
        assert.deepEqual(shape(picked(paired, provider)), expectedNative);
        assert.deepEqual(shape(picked(paired, 'MongoDBOASIS')), expectedCopies);
      }
      for (const replica of replicaProviders)
        assert.deepEqual(shape(await readReplicas(owner, ids, 2, replica)), expectedCopies);
      await assert.rejects(privateUrbitRows(visitor, nativeIds), error =>
        error.cqlFailure?.status === 403 && error.cqlFailure.code === 'CQL_ACCESS_FORBIDDEN');
      for (const store of allProviders) assert.deepEqual(await read(visitor, ids, store), []);
      const result = { native: [3, 2], paired: [5, 4], copies: ids, replicaProviders, foreignPrivateRows: 0,
        foreignNativeDenied: true, ownerSessionReused: true };
      if (process.env.OASIS_SANDBOX_BROWSER_PRIVATE_ROUTING === 'true') {
        const visitorPage = visitor.page;
        await visitorPage.getByRole('tab', { name: 'Failover & Replication' }).click();
        await visitorPage.getByText('Use an existing private holon', { exact: true }).click();
        await visitorPage.locator('#fo-private-id').fill(expectedCopies[0].id);
        await visitorPage.locator('#fo-private-load').click();
        await visitorPage.waitForFunction(() => document.querySelector('#fo-save-note').textContent.includes('is missing'));
        assert.equal(await visitorPage.getByRole('cell', { name: 'STORED', exact: true }).count(), 0);
        assert.equal(await visitorPage.locator('#fo-load').isDisabled(), true);
        assert.equal(await visitorPage.locator('#fo-balance').isDisabled(), true);
        result.visibleRouting = await verifyVisibleRouting(owner, visitor, { privateRecord: true, copies: expectedCopies });
        result.foreignRoutingDenied = true;
      }
      return result;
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
    let urbitIds;
    let privateUrbit;
    let coreStorage, nativeGuidFederation;
    const id = randomUUID();
    let visitorId;
    let version;
    const publicSources = {};
    const publicFailures = [];
    const failedPublicStages = {};
    const failedPublicQueries = {};
    async function readNativeKeySql({ page }, profile) {
      const key = profile.metadataKey === null ? 'Id' : 'metadata.' + profile.metadataKey;
      const value = profile.keys[0].replace(/'/g, "''");
      const endpoint = '/api/data/query-cql/sql';
      await page.locator('[data-tab="cql"]').click();
      await page.locator('#cql-text-editor').evaluate(editor => { editor.open = true; });
      await page.locator('#cql-text').fill("SELECT * FROM " + profile.provider + " WHERE " + key + " = '" + value + "' LIMIT 1");
      assert.deepEqual(JSON.parse(await page.locator('#cql-text-parameters').inputValue()), {});
      const response = page.waitForResponse(reply => reply.url() === origin + endpoint
        && reply.request().method() === 'POST');
      await page.locator('#cql-compile').click();
      const reply = await response;
      const responseBody = await reply.json();
      if (reply.status() !== 200)
        throw cqlFailure(endpoint, reply.status(), responseBody?.result?.errorCode ?? responseBody?.errorCode);
      const compiled = responseBody.result;
      assert.equal(compiled?.path, 'data/query-cql');
      assert.equal(compiled?.body?.provider, profile.provider);
      await page.waitForFunction(expected => JSON.stringify(JSON.parse(document.querySelector('#cql-request').value))
        === JSON.stringify(expected), compiled.body);
      const rows = await queryRows(page, '/api/data/query-cql');
      assertPublicKeys(rows, profile, 1);
      return { source: profile.provider, field: key, rows: rows.length };
    }
    async function warmOwnedAsk(page, providers, publicExample = false) {
      const bridge = new URL(process.env.OASIS_SANDBOX_OLLAMA_WARM_URL);
      assert.equal(bridge.protocol, 'http:');
      assert.equal(bridge.hostname, '127.0.0.1');
      const catalogue = await page.evaluate(() => call('GET', 'data/query-cql/providers'));
      assert.ok(Array.isArray(catalogue.result) && catalogue.result.some(source => source.available));
      const webApi = path.resolve(__dirname, '../../../ONODE/NextGenSoftware.OASIS.API.ONODE.WebAPI/Services/Cql');
      const compiler = await fs.readFile(path.join(webApi, 'CqlTextCompiler.cs'), 'utf8');
      const promptName = publicExample ? 'SystemPromptScript' : 'PointLookupPromptScript';
      const compiled = compiler.match(new RegExp(String.raw`private const string ${promptName} = @"([\s\S]*?)";\r?\n`));
      assert.ok(compiled, 'The owned fixture must use the shipped WEB4 Ask prompt');
      const vm = require('node:vm');
      const context = vm.createContext({ sourcesJson: JSON.stringify(catalogue.result),
        pointProvidersJson: JSON.stringify(providers), only: providers[0], example: publicExample, mappingId: '' });
      for (const filename of ['cql-text.js', 'cql-ask.js'])
        vm.runInContext(await fs.readFile(path.join(webApi, 'Text', filename), 'utf8'), context);
      const content = vm.runInContext(compiled[1].replace(/""/g, '"'), context);
      assert.equal(typeof content, 'string');
      assert.ok(publicExample ? content.includes('For this public example') && content.length <= 3500
        : content.includes('For this ID lookup') && content.length <= 1400);
      const health = await fetch(new URL('/api/tags', bridge), { signal: AbortSignal.timeout(10000) });
      assert.equal(health.status, 200, 'The owned Ollama bridge did not reach the model runtime');
      const started = Date.now();
      const response = await fetch(new URL('/v1/chat/completions', bridge), {
        method: 'POST', redirect: 'error', signal: AbortSignal.timeout(120000),
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ model: 'llama3.2', messages: [
          { role: 'system', content }, { role: 'user', content: 'Say hello.' },
        ], max_tokens: 1, temperature: 0, stream: false })
      }).catch(error => {
        throw new Error('Owned Ollama canonical-prompt warm-up failed after ' + Math.round((Date.now() - started) / 1000)
          + 's for ' + content.length + ' characters (' + error.name + ')');
      });
      assert.equal(response.status, 200, 'The pinned runner model failed to warm with the canonical system prompt');
      const warm = await response.json();
      assert.ok(Number.isSafeInteger(warm.usage?.prompt_tokens) && warm.usage.prompt_tokens > 0
        && warm.choices?.length === 1, 'The real model did not acknowledge the warm request');
      return warm.usage.prompt_tokens;
    }

    async function verifyOwnedStorageQueries(owner, visitor, provider, id) {
      assert.ok(['FirebaseOASIS', 'LitestreamOASIS', 'RavenDBOASIS', 'AzureCosmosDBOASIS', 'AWSOASIS', 'SupabaseOASIS'].includes(provider));
      const name = 'Owned ' + provider.replace(/OASIS$/, '') + ' teaching record';
      const written = await owner.page.evaluate(async ({ id, name, provider }) => {
        const response = await call('POST', 'data/save-holon', {
          operationId: crypto.randomUUID(),
          holon: { id, name, isPublic: true },
          providerType: provider, expectedRevisions: { [id]: null },
          saveChildren: false, autoReplicationMode: 'OFF'
        });
        return { saved: response.isSaved, id: response.result?.id, isPublic: response.result?.isPublic };
      }, { id, name, provider });
      assert.deepEqual(written, { saved: true, id, isPublic: true });
      const { page } = owner;
      const exact = rows => assert.deepEqual(rows.map(item => {
        const row = item.selected?.row ?? item;
        return { id: row.id, name: row.name, isPublic: row.isPublic };
      }), [{ id, name, isPublic: true }]);
      await page.locator('[data-tab="cql"]').click();
      const refreshed = page.waitForResponse(reply => new URL(reply.url()).pathname === '/api/data/query-cql/providers'
        && reply.request().method() === 'GET');
      await page.locator('#cql-refresh').click();
      const catalogueResponse = await refreshed;
      assert.equal(catalogueResponse.status(), 200);
      const catalogue = (await catalogueResponse.json()).result;
      const exposed = catalogue.find(entry => entry.provider === provider);
      assert.equal(exposed?.available, true, provider + ' must be available after the native write');
      assert.equal(exposed.federationAvailable, true, provider + ' must advertise managed ID federation');
      assert.ok(exposed.examples?.some(example => example.id === 'public-records'
        && example.text && example.request?.filters?.[0]?.value === id));
      async function typed({ page: browser }) {
        await browser.locator('[data-tab="cql"]').click();
        await browser.locator('#cql-provider').selectOption(provider);
        await browser.locator('#cql-request').fill(JSON.stringify({
          provider, orderBy: 'None', take: 1, includeMetadata: true,
          filters: [{ field: 'Id', scalar: 'Guid', operator: 'Equal', value: id }]
        }));
        const rows = await queryRows(browser, '/api/data/query-cql');
        exact(rows);
        return rows.length;
      }
      assert.notEqual(owner.avatarId, visitor.avatarId);
      const keyProfile = { provider, metadataKey: null, keys: [id] };
      const typedRows = await typed(owner);
      const sql = await readNativeKeySql(owner, keyProfile);
      const visitorTypedRows = await typed(visitor);
      const visitorSql = await readNativeKeySql(visitor, keyProfile);
      const warmPromptTokens = await warmOwnedAsk(page, [provider], true);
      await page.locator('[data-tab="ask"]').click();
      await page.locator('#ask-example-provider').selectOption(provider);
      await page.locator('#ask-use-example').click();
      const question = await page.locator('#ask-question').inputValue();
      assert.ok(question.includes(id));
      const asked = page.waitForResponse(reply => reply.url() === origin + '/api/data/query-cql/ask'
        && reply.request().method() === 'POST', { timeout: 115000 });
      await page.locator('#ask-generate').click();
      const reply = await asked;
      assert.deepEqual(reply.request().postDataJSON(), { question, execute: false, provider, publicExample: true });
      const body = await reply.json().catch(() => null);
      if (reply.status() !== 200)
        throw cqlFailure('/api/data/query-cql/ask', reply.status(), body?.result?.errorCode ?? body?.errorCode);
      const draft = body?.result?.sql;
      await openExactAskDraft(page, draft);
      exact(await queryRows(page, '/api/data/query-cql'));
      const web6Digest = process.env.OASIS_SANDBOX_ASK_WEB6_DIGEST;
      assert.match(web6Digest, /^sha256:[a-f0-9]{64}$/);
      return { source: provider, recordId: id, typedRows, sqlRows: sql.rows, askRows: 1,
        visitorTypedRows, visitorSqlRows: visitorSql.rows, web6Digest, warmPromptTokens };
    }

    async function readSqlFederation({ page }, record, providers = allProviders) {
      const endpoint = '/api/data/query-cql/sql';
      const sql = "SELECT * FROM " + providers.join(', ') + " WHERE Id = '" + record + "'"
        + (providers === allProviders ? ' ORDER BY Id' : '') + ' LIMIT ' + providers.length;
      const request = page.waitForResponse(reply => reply.url() === origin + endpoint
        && reply.request().method() === 'POST');
      const result = await page.evaluate(query => call('POST', 'data/query-cql/sql', { query, execute: true }), sql);
      const reply = await request;
      assert.equal(reply.status(), 200, 'The backend SQL federation endpoint failed');
      assert.equal(await reply.headerValue('x-oasis-cql-path'), 'data/query-cql/federation');
      assert.equal(result.isError, false);
      assert.ok(Array.isArray(result.result?.rows), 'Backend SQL federation did not return rows');
      const executed = result.result.rows.map(item => item.selected);
      await page.locator('[data-tab="cql"]').click();
      await page.locator('#cql-text-editor').evaluate(editor => { editor.open = true; });
      await page.locator('#cql-text').fill(sql);
      assert.deepEqual(JSON.parse(await page.locator('#cql-text-parameters').inputValue()), {});
      const rendered = await queryRows(page, '/api/data/query-cql/federation', '#cql-run-text');
      assert.deepEqual(rendered.map(item => item.selected), executed,
        'SQL written in the browser must render the exact backend SQL result');
      return executed;
    }

    async function readAskFederation({ page }, record, providers = allProviders) {
      const endpoint = '/api/data/query-cql/ask';
      const warmPromptTokens = await warmOwnedAsk(page, providers);
      await page.locator('[data-tab="ask"]').click();
      const selected = page.locator('#ask-point-lookup-providers');
      await selected.locator('..').locator('summary').click();
      assert.equal((await selected.selectOption(providers)).length, providers.length);
      await page.locator('#ask-question').fill(
        'Show all fields for the record whose ID is ' + record + ' in ' + providers.join(', ') +
        '. Keep one copy per provider and return up to ' + providers.length + ' copies.');
      const response = page.waitForResponse(reply => reply.url() === origin + endpoint
        && reply.request().method() === 'POST', { timeout: 115000 });
      await page.locator('#ask-generate').click();
      const reply = await response;
      const body = await reply.json().catch(() => null);
      if (reply.status() !== 200) {
        const error = cqlFailure(endpoint, reply.status(), body?.result?.errorCode ?? body?.errorCode);
        const message = body?.result?.message ?? body?.message ?? '';
        const reasons = [
          ['remaining daily AI token allowance', 'daily token allowance'],
          ['Free AI drafting is temporarily unavailable', 'free route unavailable'],
          ['could not confirm usage', 'usage settlement'],
          ['did not answer in time', 'WEB6 deadline'],
          ['WEB6 could not be reached', 'WEB6 connectivity'],
          ['WEB6 returned no CQL statement', 'empty model response'],
          ['The drafted statement is not valid CQL', 'model produced invalid CQL'],
        ];
        const reason = reasons.find(([phrase]) => message.includes(phrase))?.[1];
        if (reason) error.message += ' (' + reason + ')';
        throw error;
      }
      await page.waitForFunction(() => document.querySelector('#ask-preview').disabled === false);
      await page.locator('#ask-preview').click();
      await page.getByText('POST /api/data/query-cql/federation', { exact: true }).waitFor();
      const rows = await queryRows(page, '/api/data/query-cql/federation');
      return { copies: rows.map(item => item.selected), warmPromptTokens };
    }

    async function verifyNativeGuidFederation({ page }) {
      const names = publicProfiles.some(profile => profile.provider === 'PostgreSQLOASIS')
        ? { ElasticsearchOASIS: 'Owned Elasticsearch record 1', PostgreSQLOASIS: 'Owned postgres record 1' }
        : { LocalFileOASIS: 'LocalFile teaching row 1' };
      const providers = names.PostgreSQLOASIS ? Object.keys(names) : ['LocalFileOASIS', 'ReservoirOASIS'];
      assert.deepEqual(publicProfiles.map(profile => profile.provider).sort(), providers);
      const record = publicProfiles.find(profile => profile.provider === providers[0]).keys[0];
      assert.equal(publicProfiles.find(profile => profile.provider === providers[1]).keys[0], record);
      const exact = copies => {
        assert.deepEqual(copies.map(copy => copy.provider).sort(), providers);
        for (const copy of copies) {
          assert.equal(copy.row.id, record);
          assert.equal(copy.row.isPublic, true);
        }
        for (const [provider, name] of Object.entries(names))
          assert.equal(copies.find(copy => copy.provider === provider).row.name, name);
        if (providers.includes('ReservoirOASIS'))
          assert.equal(copies.find(copy => copy.provider === 'ReservoirOASIS').row.metadata?.ReservoirTokenId, '91');
      };
      await page.locator('[data-tab="cql"]').click();
      await page.locator('#cql-preset').selectOption('federation');
      const body = { scope: 'Named', providers, identityMode: 'PreserveCopies', take: 2,
        maximumProviderAttempts: 2, source: { orderBy: 'None', take: 2, includeMetadata: true,
          filters: [{ field: 'Id', scalar: 'Guid', operator: 'Equal', value: record }] } };
      await page.locator('#cql-request').fill(JSON.stringify(body));
      exact((await queryRows(page, '/api/data/query-cql/federation')).map(copy => copy.selected));
      exact(await readSqlFederation({ page }, record, providers));
      const receipt = { providers, typedCqlCopies: 2, sqlCopies: 2 };
      if (process.env.OASIS_SANDBOX_BROWSER_ASK === 'true') {
        const { copies, warmPromptTokens } = await readAskFederation({ page }, record, providers);
        exact(copies);
        receipt.warmPromptTokens = warmPromptTokens;
        const web6Digest = process.env.OASIS_SANDBOX_ASK_WEB6_DIGEST;
        assert.match(web6Digest ?? '', /^sha256:[a-f0-9]{64}$/);
        receipt.askCopies = 2;
        receipt.web6Digest = web6Digest;
      }
      return receipt;
    }

    async function readTypedStorageFederation({ page }, record, providers) {
      const body = { scope: 'Named', providers, identityMode: 'PreserveCopies',
        take: providers.length, maximumProviderAttempts: providers.length,
        source: { orderBy: 'None', includeMetadata: true, take: 1,
          filters: [{ field: 'Id', scalar: 'Guid', operator: 'Equal', value: record }] } };
      await page.locator('[data-tab="cql"]').click();
      await page.locator('#cql-preset').selectOption('federation');
      await page.locator('#cql-request').fill(JSON.stringify(body));
      return (await queryRows(page, '/api/data/query-cql/federation')).map(item => item.selected);
    }

    async function openExactAskDraft(page, draft) {
      assert.ok(typeof draft === 'string' && draft.trim());
      await page.waitForFunction(() => !document.querySelector('#ask-preview').disabled);
      const compiled = page.waitForResponse(response => response.url() === origin + '/api/data/query-cql/sql'
        && response.request().method() === 'POST' && response.request().postDataJSON()?.execute === false);
      await page.locator('#ask-preview').click();
      const compilation = await compiled;
      assert.equal(compilation.status(), 200);
      assert.equal(compilation.request().postDataJSON().query, draft);
      await page.waitForFunction(text => document.querySelector('#cql-text').value === text, draft);
      return (await compilation.json()).result;
    }

    async function verifyOwnedStorageFederation(owner, visitor, record, provider) {
      const providers = [...allProviders, provider];
      const exact = copies => {
        assert.deepEqual(copies.map(copy => copy.provider).sort(), [...providers].sort());
        for (const { row } of copies) {
          assert.equal(row.id, record.id);
          assert.equal(row.name, record.name);
          assert.equal(row.createdByAvatarId, owner.avatarId);
          assert.equal(row.isPublic, false);
        }
      };

      const usesHandoff = ['AWSOASIS', 'FirebaseOASIS', 'AzureCosmosDBOASIS'].includes(provider);
      if (usesHandoff) {
        const { page } = owner;
        await page.getByRole('tab', { name: 'Failover & Replication' }).click();
        const handoff = page.waitForResponse(response => response.url() === origin + '/api/data/query-cql/sql'
          && response.request().method() === 'POST' && response.request().postDataJSON()?.execute === false);
        await page.locator('#fo-query-copy').click();
        assert.equal((await handoff).status(), 200);
        await page.waitForFunction(id => document.querySelector('#cql-text').value.includes(id)
          && document.activeElement?.id === 'cql-text', record.id);
        exact((await queryRows(page, '/api/data/query-cql/federation')).map(item => item.selected));
        exact((await queryRows(page, '/api/data/query-cql/federation', '#cql-run-text')).map(item => item.selected));
      } else {
        exact(await readTypedStorageFederation(owner, record.id, providers));
        exact(await readSqlFederation(owner, record.id, providers));
      }
      assert.deepEqual(await readTypedStorageFederation(visitor, record.id, providers), []);
      assert.deepEqual(await readSqlFederation(visitor, record.id, providers), []);

      const { page } = owner;
      const warmPromptTokens = await warmOwnedAsk(page, providers);
      const selected = page.locator('#ask-point-lookup-providers');
      if (usesHandoff) {
        await page.getByRole('tab', { name: 'Failover & Replication' }).click();
        await page.locator('#fo-ask-copy').click();
        await page.waitForFunction(id => document.querySelector('#ask-question').value.includes(id)
          && document.querySelector('#ask-scope-mode').value === 'guid'
          && document.activeElement?.id === 'ask-question', record.id);
        const selectedProviders = await selected.evaluate(control =>
          Array.from(control.selectedOptions, opt => opt.value));
        assert.deepEqual(selectedProviders.sort(), [...providers].sort());
      } else {
        await page.locator('[data-tab="ask"]').click();
        const disclosure = selected.locator('xpath=ancestor::details[1]');
        if (!await disclosure.evaluate(details => details.open)) await disclosure.locator('summary').click();
        assert.equal((await selected.selectOption(providers)).length, providers.length);
        await page.locator('#ask-question').fill('Show the record with ID ' + record.id + ' in all selected providers. Return four copies.');
      }
      const question = await page.locator('#ask-question').inputValue();
      const asked = page.waitForResponse(reply => reply.url() === origin + '/api/data/query-cql/ask'
        && reply.request().method() === 'POST', { timeout: 115000 });
      await page.locator('#ask-generate').click();
      const reply = await asked;
      const input = reply.request().postDataJSON();
      assert.equal(input.question, question);
      assert.equal(input.execute, false);
      assert.deepEqual(input.pointLookupProviders.slice().sort(), [...providers].sort());
      const drafted = await reply.json();
      if (reply.status() !== 200)
        throw cqlFailure('/api/data/query-cql/ask', reply.status(), drafted?.result?.errorCode ?? drafted?.errorCode);
      assert.match(drafted.result.sql, /^SELECT\s/i);
      const compiled = await openExactAskDraft(page, drafted.result.sql);
      assert.equal(compiled.path, 'data/query-cql/federation');
      assert.equal(compiled.body.scope, 'Named');
      assert.equal(compiled.body.identityMode, 'PreserveCopies');
      assert.deepEqual([...compiled.body.providers].sort(), [...providers].sort());
      assert.deepEqual(compiled.body.source.filters, [
        { field: 'Id', scalar: 'Guid', operator: 'Equal', value: record.id },
      ]);
      await page.getByText('POST /api/data/query-cql/federation', { exact: true }).waitFor();
      exact((await queryRows(page, '/api/data/query-cql/federation')).map(item => item.selected));

      const { page: guest } = visitor;
      await guest.locator('[data-tab="cql"]').click();
      await guest.locator('#cql-text-editor').evaluate(editor => { editor.open = true; });
      await guest.locator('#cql-text').fill(drafted.result.sql);
      assert.deepEqual(await queryRows(guest, '/api/data/query-cql/federation', '#cql-run-text'), []);

      const web6Digest = process.env.OASIS_SANDBOX_ASK_WEB6_DIGEST;
      assert.match(web6Digest, /^sha256:[a-f0-9]{64}$/);
      return { providers, typedCqlCopies: 4, sqlCopies: 4, askCopies: 4,
        foreignPrivateRows: 0, warmPromptTokens, web6Digest,
        ...(usesHandoff ? { handoffRecordId: record.id } : {}) };
    }

    async function verifyVisibleRouting(owner, visitor, prepared = null) {
      const page = owner.page;
      const routingProviders = additionalStore && additionalStore !== 'none' ? [...allProviders, additionalStore] : allProviders;
      let demoName = title + ' routing';
      let nativeRoutingRow;
      if (prepared) {
        if (prepared.privateRecord) {
          await page.getByRole('tab', { name: 'Failover & Replication' }).click();
          await page.getByText('Use an existing private holon', { exact: true }).click();
          await page.locator('#fo-private-id').fill(prepared.copies[0].id);
        } else {
          await page.locator('[data-tab="cql"]').click();
        }
        const direct = page.waitForResponse(reply => new URL(reply.url()).pathname === '/api/data/load-holon'
          && reply.request().method() === 'POST');
        if (prepared.privateRecord) await page.locator('#fo-private-load').click();
        else await page.getByRole('button', { name: 'TRY HYPERDRIVE ON MY ' + prepared.provider + ' COPY' }).click();
        const response = await direct;
        const receipt = await response.json();
        const id = response.request().postDataJSON().id;
        const exact = prepared.copies.find(copy => copy.id === id);
        assert.ok(exact, 'The routing control must use an acknowledged original-owner copy');
        assert.equal(response.status(), 200);
        assert.equal(receipt.result.result.id, exact.id);
        assert.equal(receipt.result.result.name, exact.name);
        assert.equal(receipt.result.result.createdByAvatarId, owner.avatarId);
        assert.equal(receipt.result.result.isPublic, false);
        demoName = exact.name;
      } else {
        await page.getByRole('tab', { name: 'Failover & Replication' }).click();
        await page.locator('#fo-name').fill(demoName);
        const write = page.waitForResponse(reply => new URL(reply.url()).pathname === '/api/data/save-holon'
          && reply.request().method() === 'POST');
        await page.locator('#fo-save').click();
        const written = await write;
        assert.equal(written.status(), 200, 'The visible replication save failed');
        if (['LitestreamOASIS', 'FirebaseOASIS', 'AWSOASIS', 'AzureCosmosDBOASIS', 'RavenDBOASIS', 'SupabaseOASIS'].includes(additionalStore)) {
          const payload = await written.json();
          const saved = payload.result?.result ?? payload.result;
          assert.match(saved.id, /^[a-f0-9-]{36}$/i);
          assert.equal(saved.name, demoName);
          assert.equal(saved.createdByAvatarId, owner.avatarId);
          assert.equal(saved.isPublic, false);
          nativeRoutingRow = { id: saved.id, name: demoName };
        }
      }
      assert.deepEqual((await page.locator('#fo-provider option').allTextContents()).sort(), [...routingProviders].sort());
      for (const provider of routingProviders) {
        const row = page.locator('#fo-copies tbody tr').filter({ hasText: provider });
        await row.getByText('STORED', { exact: true }).waitFor({ timeout: 30000 });
        assert.equal(await row.getByText(demoName, { exact: true }).count(), 1);
      }

      const recordId = nativeRoutingRow?.id;
      const failoverSources = [];
      for (const provider of routingProviders) {
        await page.locator('#fo-provider').selectOption(provider);
        try {
          await page.locator('#fo-offline').click();
          await page.locator('#fo-faults').getByText(new RegExp(provider + ' OFFLINE')).waitFor();
          const visitorFaults = await visitor.page.waitForResponse(reply =>
            new URL(reply.url()).pathname === '/api/sandbox/faults' && reply.request().method() === 'GET');
          assert.equal(visitorFaults.status(), 200);
          const visitorState = await visitorFaults.json();
          assert.equal(visitorState.isError, false);
          assert.deepEqual(visitorState.result, {}, 'A demo fault crossed browser sessions');
          const read = page.waitForResponse(reply => new URL(reply.url()).pathname === '/api/data/load-holon'
            && reply.request().method() === 'POST');
          await page.locator('#fo-load').click();
          const loaded = await read;
          const result = (await loaded.json().catch(() => null))?.result;
          const route = JSON.parse(result?.metaData?.hyperDriveRoute || 'null');
          const failover = JSON.parse(result?.metaData?.hyperDriveFailoverDiagnostic || 'null');
          const observed = {
            attempts: failover?.Attempts?.map(attempt => ({ provider: attempt.Provider, errorCode: attempt.ErrorCode })),
            status: loaded.status(),
            requested: route?.RequestedProvider,
            initial: route?.InitialProvider,
            served: route?.ServingProvider,
            succeeded: route?.Succeeded,
            errorCode: result?.errorCode,
          };
          assert.equal(loaded.request().postDataJSON().providerType, provider);
          assert.equal(loaded.status(), 200, JSON.stringify(observed));
          if (recordId) {
            assert.equal(loaded.request().postDataJSON().id, recordId);
            assert.equal(result?.result?.id, recordId);
            assert.equal(route?.Succeeded, true, JSON.stringify(observed));
          }
          assert.equal(route?.InitialProvider, provider, JSON.stringify(observed));
          assert.ok(routingProviders.includes(route?.ServingProvider) && route.ServingProvider !== provider,
            JSON.stringify(observed));
          await page.locator('#fo-trace').getByText(new RegExp('Failover happened:.*' + provider + ' refused')).waitFor();
          assert.ok((await page.locator('#fo-load-note').textContent()).includes('Loaded "' + demoName + '"'));
          failoverSources.push(provider);
        } finally {
          await page.locator('#fo-online').click();
          await page.locator('#fo-faults').getByText('All providers online', { exact: true }).waitFor();
        }
      }
      let balancedReads;
      if (process.env.OASIS_SANDBOX_BROWSER_BALANCING === 'true') {
        const balanceResponses = [];
        const captureBalance = reply => {
          if (new URL(reply.url()).pathname !== '/api/data/load-holon' || reply.request().method() !== 'POST') return;
          const request = reply.request().postDataJSON();
          if (request.loadBalancingStrategy === 'RoundRobin') balanceResponses.push({ request, reply });
        };
        if (recordId) page.on('response', captureBalance);
        try {
          await page.locator('#fo-balance').click();
          await page.locator('#fo-balance-note').getByText(routingProviders.length + ' of ' + routingProviders.length + ' sandbox providers served these reads.', { exact: true }).waitFor();
        } finally {
          if (recordId) page.off('response', captureBalance);
        }
        if (recordId) {
          assert.equal(balanceResponses.length, routingProviders.length);
          for (const { request, reply } of balanceResponses) {
            assert.equal(request.id, recordId);
            assert.equal(reply.status(), 200);
            const body = await reply.json();
            assert.equal(body.result?.result?.id, recordId);
          }
        }
        balancedReads = await page.locator('#fo-balance-results tbody tr td:nth-child(2)').allTextContents();
        assert.deepEqual([...balancedReads].sort(), [...routingProviders].sort());
      }
      if (nativeRoutingRow) {
        const rows = await readReplicas(owner, nativeRoutingRow.id, 1, additionalStore);
        assert.equal(rows[0].id, nativeRoutingRow.id);
        assert.equal(rows[0].name, nativeRoutingRow.name);
        assert.equal(rows[0].createdByAvatarId, owner.avatarId);
        assert.equal(rows[0].isPublic, false);
        assert.equal((await read(visitor, nativeRoutingRow.id, additionalStore)).length, 0);
        const { page: guest } = visitor;
        await guest.getByRole('tab', { name: 'Failover & Replication' }).click();
        await guest.getByText('Use an existing private holon', { exact: true }).click();
        await guest.locator('#fo-private-id').fill(nativeRoutingRow.id);
        await guest.locator('#fo-private-load').click();
        await guest.waitForFunction(() => document.querySelector('#fo-save-note').textContent.includes('is missing'));
        assert.equal(await guest.getByRole('cell', { name: 'STORED', exact: true }).count(), 0);
        assert.equal(await guest.locator('#fo-load').isDisabled(), true);
        assert.equal(await guest.locator('#fo-balance').isDisabled(), true);
        nativeRoutingRow.foreignRecordDenied = true;
      }
      return { storedCopies: routingProviders, failoverSources, visitorFaultsIsolated: true,
        ...(balancedReads ? { balancedReads } : {}), ...(nativeRoutingRow ? { nativeRoutingRow } : {}) };
    }


    async function savePrivateRecord(id, name) {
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
      }, { id, name });
      assert.deepEqual(saved, { saved: true, id, ownerId: owner.avatarId, isPublic: false, version: 1 });
      return saved;
    }
    try {
      if (urbitState) urbitIds = await waitForUrbitOwner(owner);
      const saved = await savePrivateRecord(id, title);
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
        const rows = await readReplicas(owner, id, 1, provider);
        exactCopy(rows[0]);
      }
      const paired = await read(owner, id, 'MongoDBOASIS', true);
      assert.deepEqual(paired.map(item => item.selected.provider).sort(), [...allProviders].sort());
      for (const item of paired) exactCopy(item.selected.row);
      assert.equal(await owner.page.locator('#cql-results').getByText(title, { exact: true }).count(), 3);
      assert.equal(observedPosts['/api/data/save-holon'], 1);
      const visitor = await session();
      visitorId = visitor.avatarId;
      try {
        assert.notEqual(visitor.avatarId, owner.avatarId);
        assert.deepEqual(await read(visitor, id, 'MongoDBOASIS', true), []);
        assert.equal(await visitor.page.locator('#cql-results').getByText(title, { exact: true }).count(), 0);
        if (urbitIds) privateUrbit = await verifyPrivateUrbit(owner, visitor, urbitIds);
        if (coreStores) {
          const cohort = new Map([[id, title], [randomUUID(), title + ' second'], [randomUUID(), title + ' third']]);
          for (const [record, name] of [...cohort].slice(1)) await savePrivateRecord(record, name);
          const ids = [...cohort.keys()];
          const subset = ids.slice(0, 2);
          function exactRows(rows, expected) {
            assert.deepEqual(rows.map(row => row.id).sort(), [...expected].sort());
            for (const row of rows) {
              assert.equal(row.name, cohort.get(row.id));
              assert.equal(row.description, 'Owned browser qualification');
              assert.equal(row.version, 1);
            }
          }
          for (const provider of allProviders) {
            exactRows(await readReplicas(owner, ids, 3, provider), ids);
            exactRows(await read(owner, subset, provider), subset);
            assert.deepEqual(await readReplicas(visitor, ids, 0, provider), []);
          }
          for (const selected of [ids, subset]) {
            const physical = await read(owner, selected, 'MongoDBOASIS', true);
            assert.equal(physical.length, selected.length * allProviders.length);
            for (const provider of allProviders) {
              exactRows(physical.map(row => row.selected).filter(row => row.provider === provider)
                .map(row => row.row), selected);
            }
          }
          assert.deepEqual(await read(visitor, ids, 'MongoDBOASIS', true), []);
          let sqlFederation;
          if (queryOnly || visibleRouting) {
            const sqlCopies = await readSqlFederation(owner, id);
            assert.deepEqual(sqlCopies.map(copy => copy.provider).sort(), [...allProviders].sort());
            for (const copy of sqlCopies) exactCopy(copy.row);
            assert.deepEqual(await readSqlFederation(visitor, id), []);
            sqlFederation = { providers: allProviders, exactCopies: sqlCopies.length, foreignRows: 0 };
          }
          let ordinarySqlServerFederation;
          if (process.env.OASIS_SANDBOX_BROWSER_ROUTING_STORE === 'SQLServerDBOASIS') {
            const providers = [...allProviders, 'SQLServerDBOASIS'];
            for (const copies of [await readTypedStorageFederation(owner, id, providers), await readSqlFederation(owner, id, providers)]) {
              assert.deepEqual(copies.map(copy => copy.provider).sort(), [...providers].sort());
              for (const copy of copies) exactCopy(copy.row);
            }
            assert.deepEqual(await readTypedStorageFederation(visitor, id, providers), []);
            assert.deepEqual(await readSqlFederation(visitor, id, providers), []);
            ordinarySqlServerFederation = { providers, sqlCopies: 4, typedCqlCopies: 4, foreignRows: 0 };
          }
          coreStorage = { ids, providers: allProviders, native: [3, 2], federation: [9, 6],
            replicas: replicaProviders, exactReplicaRows: 3, foreignPrivateRows: 0,
            ...(sqlFederation ? { sqlFederation } : {}),
            ...(ordinarySqlServerFederation ? { ordinarySqlServerFederation } : {}) };
          if (visibleRouting) coreStorage.visibleRouting = await verifyVisibleRouting(owner, visitor);
          if (storageQueryId) {
            coreStorage.nativeStorageQueries = await verifyOwnedStorageQueries(owner, visitor, additionalStore, storageQueryId);
            coreStorage.nativeStorageFederation = await verifyOwnedStorageFederation(
              owner, visitor, coreStorage.visibleRouting.nativeRoutingRow, additionalStore);
          }
        }
        if (process.env.OASIS_SANDBOX_BROWSER_NATIVE_GUID_FEDERATION === 'true') nativeGuidFederation = await verifyNativeGuidFederation(owner);
        for (const profile of publicProfiles) {
          const before = observedPosts['/api/data/save-holon'];
          let stage = 'native';
          try {
            const { copyFacts, ...result } = await preparePublicCopies(owner, profile, current => { stage = current; });
            if (process.env.OASIS_SANDBOX_BROWSER_NATIVE_SQL === 'true') {
              stage = 'native-sql';
              result.nativeSql = await readNativeKeySql(owner, profile);
            }
            if (routesPreparedCopy) {
              stage = 'prepared-copy-routing';
              result.visibleRouting = await verifyVisibleRouting(owner, visitor, { provider: profile.provider, copies: copyFacts });
            }
            stage = 'privacy';
            const foreign = await publicRows(visitor, profile, 'records', true);
            assert.equal(foreign.length, 3);
            assertPublicKeys(picked(foreign, profile.provider), profile, 3);
            assert.deepEqual(picked(foreign, 'MongoDBOASIS'), []);
            for (const provider of allProviders) await readReplicas(visitor, result.copies, 0, provider);
            assert.equal(observedPosts['/api/data/save-holon'] - before, 2);
            publicSources[profile.provider] = { ...result, foreignPrivateRows: 0 };
          } catch (error) {
            publicFailures.push(profile.provider);
            failedPublicStages[profile.provider] = stage;
            if (error.cqlFailure) failedPublicQueries[profile.provider] = error.cqlFailure;
            process.stderr.write(profile.provider + ': ' + String(error.stack || error).slice(0, 650) + '\n');
          }
        }
      } finally {
        await finish(visitor);
      }
    } finally {
      await finish(owner);
    }
    assert.equal(observedPosts['/api/sandbox/session'], 2);
    assert.equal(observedPosts['/api/avatar/revoke-token'], 2);
    if (!publicFailures.length) assert.deepEqual(observedPosts, expectedPosts);
    process.stdout.write(JSON.stringify({ originalOwnerRenderedPrivateRow: true, pairedPhysicalCopies: 3,
      replicaProviders, sqliteReadinessRetries, foreignPrivateRows: 0, sandboxSessionsRevoked: 2,
      publicSources, ...(nativeGuidFederation ? { nativeGuidFederation } : {}), ...(privateUrbit ? { privateUrbit } : {}), ...(coreStorage ? { coreStorage } : {}),
      failedPublicSources: publicFailures, failedPublicStages, failedPublicQueries,
      cohort: { ownerAvatarId: owner.avatarId, visitorAvatarId: visitorId, recordId: id, version } }) + '\n');
    if (publicFailures.length) {
      throw new Error('Public browser checks failed for ' + publicFailures.join(', '));
    }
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
