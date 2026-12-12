import { Miniflare } from 'miniflare';
import { writeFile, readFile } from 'node:fs/promises';
import { watch, existsSync } from 'node:fs';
import path from 'node:path';
const owned = process.env.OASIS_D1_OWNED;
const mf = new Miniflare({
  host: '127.0.0.1', port: 0, inspectorPort: 0, modules: true,
  compatibilityDate: '2026-01-01', unsafeLocalExplorer: true,
  d1Databases: { OASIS: 'oasis-ci' }, d1Persist: path.join(owned, 'native-d1'),
  script: 'export default { fetch() { return new Response("OASIS D1 native fixture"); } }'
});
const ready = await mf.ready;
await writeFile(path.join(owned, 'server-ready.json'), JSON.stringify({
  address: ready.origin, explorerApi: new URL('/cdn-cgi/explorer/api/', ready).href,
  port: Number(ready.port), databaseId: 'oasis-ci'
}));
// Miniflare's synchronous signal-exit hook tears workerd down before asynchronous
// SIGTERM observers can finish. Use an explicit owned request, then its public dispose API.
const requestPath = path.join(owned, 'stop-request.json');
let watcher;
await new Promise(resolve => {
  watcher = watch(owned, (_, name) => { if (name === 'stop-request.json') resolve(); });
  if (existsSync(requestPath)) resolve();
});
try {
  const request = JSON.parse(await readFile(requestPath, 'utf8'));
  const state = JSON.parse(await readFile(path.join(owned, 'owner.json'), 'utf8'));
  if (request.owner !== state.owner || request.operation !== 'observe-and-dispose') throw new Error('Foreign shutdown request.');
  let observation;
  let observationPhase = 'binding';
  try {
    const db = await mf.getD1Database('OASIS');
    observationPhase = 'record-count';
    let row;
    if (state.nativeDataOnly) {
      const leftovers = await db.prepare("SELECT COUNT(*) AS n FROM sqlite_master WHERE type='table' AND (name='oasis_records_v2' OR name GLOB 'inventory_*')").first();
      if (leftovers.n !== 0) throw new Error('The native data fixture or an unexpected provider table remains.');
      row = { n: 0 };
    } else {
      row = await db.prepare('SELECT COUNT(*) AS n FROM oasis_records_v2').first();
    }
    observationPhase = 'legacy-catalogue';
    const tables = await db.prepare("SELECT name FROM sqlite_master WHERE type='table' AND name IN ('oasis_avatars','oasis_avatar_details','oasis_holons')").all();
    const legacyCounts = {};
    for (const { name } of tables.results) {
      if (!['oasis_avatars','oasis_avatar_details','oasis_holons'].includes(name)) throw new Error('Unexpected legacy table.');
      legacyCounts[name] = (await db.prepare('SELECT COUNT(*) AS n FROM ' + name).first()).n;
    }
    observation = { nativeRecordCount: row.n, legacyCounts };
  } catch (error) {
    observation = { nativeObservationError: error.name, phase: observationPhase, message: String(error.message).slice(0, 600) };
  } finally {
    await mf.dispose();
  }
  await writeFile(path.join(owned, 'server-stopped.json'), JSON.stringify({ gracefulStop: true, shutdownProtocol: 'owned-request-public-dispose', ...observation }));
} finally {
  watcher.close();
}
