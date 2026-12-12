import { readFile } from 'node:fs/promises';
import { Miniflare } from 'miniflare';

const seed = JSON.parse(await readFile('/fixture/records.json', 'utf8'));
const readerToken = process.env.CF_TEACHING_READER;
if (!/^[0-9a-f]{64}$/.test(readerToken || '') || seed.length !== 5) {
  throw new Error('Owned Workers KV requires a restricted reader and five native seed rows.');
}
const exposed = seed.slice(0, 3).map((row) => row.id);
const runtime = new Miniflare({
  host: '0.0.0.0',
  port: 8787,
  modules: true,
  compatibilityDate: '2026-01-01',
  scriptPath: '/fixture/worker.mjs',
  kvNamespaces: { HOLONS: 'oasis-workerd-teaching' },
  kvPersist: '/fixture/kv',
  bindings: { READER_TOKEN: readerToken, CATALOGUE_IDS: JSON.stringify(exposed) },
});
await runtime.ready;
const kv = await runtime.getKVNamespace('HOLONS');
for (const record of seed) await kv.put('oasis-teaching/' + record.id, JSON.stringify(record));
for (const record of seed) {
  const actual = await kv.get('oasis-teaching/' + record.id, 'json');
  if (JSON.stringify(actual) !== JSON.stringify(record)) throw new Error('Native Workers KV persist/read differs.');
}
console.log('Owned workerd stored and read all five Workers KV teaching records.');
for (const signal of ['SIGTERM', 'SIGINT']) {
  process.once(signal, async () => {
    await runtime.dispose();
    process.exit(0);
  });
}
