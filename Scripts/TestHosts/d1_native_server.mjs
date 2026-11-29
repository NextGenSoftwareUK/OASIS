import { Miniflare } from 'miniflare';
import { writeFile } from 'node:fs/promises';
import path from 'node:path';
const owned = process.env.OASIS_D1_OWNED;
const mf = new Miniflare({
  host: '127.0.0.1', port: 0, inspectorPort: 0, modules: true,
  compatibilityDate: '2026-01-01', unsafeLocalExplorer: true,
  d1Databases: { OASIS: 'oasis-ci' }, d1Persist: path.join(owned, 'native-d1'),
  script: 'export default { fetch() { return new Response("OASIS D1 native fixture"); } }'
});
const ready = await mf.ready;
await writeFile(path.join(owned, 'server-ready.json'), JSON.stringify({ address: ready.origin, explorerApi: new URL('/cdn-cgi/explorer/api/',ready).href, port: Number(ready.port), databaseId: 'oasis-ci' }));
let stopping = false;
process.on('SIGTERM', async () => {
  if (stopping) return;
  stopping = true;
  let observation;
  try {
    const db = await mf.getD1Database('OASIS');
    const row = await db.prepare('SELECT COUNT(*) AS n FROM oasis_records_v2').first();
    const engine = await db.prepare('SELECT sqlite_version() AS version').first();
    const tables = await db.prepare("SELECT name FROM sqlite_master WHERE type='table' AND name IN ('oasis_avatars','oasis_avatar_details','oasis_holons')").all();
    const legacyCounts = {};
    for (const { name } of tables.results) {
      if (!['oasis_avatars','oasis_avatar_details','oasis_holons'].includes(name)) throw new Error('Unexpected legacy table.');
      legacyCounts[name] = (await db.prepare('SELECT COUNT(*) AS n FROM ' + name).first()).n;
    }
    observation = { nativeRecordCount: row.n, sqliteVersion: engine.version, legacyCounts };
  } catch (error) {
    observation = { nativeObservationError: error.name };
  } finally {
    await mf.dispose();
  }
  await writeFile(path.join(owned, 'server-stopped.json'), JSON.stringify({ gracefulStop: true, ...observation }));
  process.exit(0);
});
