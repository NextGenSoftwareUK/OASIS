import { readFile } from 'node:fs/promises';
import { Miniflare } from 'miniflare';

const runtime = new Miniflare({
  modules: true,
  scriptPath: '/fixture/worker.mjs',
  compatibilityDate: '2026-07-30',
  host: '0.0.0.0',
  port: 8787,
  d1Databases: { DB: 'owned-cql-symbols' },
  d1Persist: '/fixture/state',
  telemetryEnabled: false,
});
try {
  const db = await runtime.getD1Database('DB');
  await db.exec((await readFile('/fixture/schema.sql', 'utf8')).trim());
  const { results } = await db.prepare('SELECT symbol FROM demo_symbols ORDER BY symbol').all();
  if (results.map(row => row.symbol).join(',') !== 'BTC-USDT,ETH-USDT,SOL-USDT')
    throw new Error('The native D1 fixture did not persist its exact symbol catalogue.');
  await runtime.ready;
  await new Promise(resolve => process.once('SIGTERM', resolve));
} finally {
  await runtime.dispose();
}
