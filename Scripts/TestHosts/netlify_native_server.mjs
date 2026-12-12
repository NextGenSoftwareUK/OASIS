import { BlobsServer } from '@netlify/blobs/server';
import { writeFile } from 'node:fs/promises';
import path from 'node:path';
const owned = process.env.OASIS_NETLIFY_OWNED;
const operations = Object.create(null);
const server = new BlobsServer({ directory: path.join(owned, 'native-blobs'), token: process.env.OASIS_NETLIFY_NATIVE_TOKEN, logger: () => {}, onRequest: ({ type }) => { operations[type] = (operations[type] || 0) + 1; } });
const address = await server.start();
await writeFile(path.join(owned, 'server-ready.json'), JSON.stringify({ address: address.address, port: address.port }));
let stopping = false;
process.on('SIGTERM', async () => {
  if (stopping) return;
  stopping = true;
  try { await server.stop(); await writeFile(path.join(owned, 'server-stopped.json'), JSON.stringify({ gracefulStop: true, operations })); process.exit(0); }
  catch { process.exit(1); }
});
