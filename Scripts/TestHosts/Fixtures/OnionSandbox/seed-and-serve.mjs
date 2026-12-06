import { createCipheriv, createHmac, randomBytes, timingSafeEqual } from 'node:crypto';
import { readFile } from 'node:fs/promises';
import { createServer } from 'node:http';
import { gzipSync } from 'node:zlib';

const { ids, owner } = JSON.parse(await readFile('/owned/records.json', 'utf8'));
const key = Buffer.from(process.env.OASIS_ONION_KEY, 'base64');
const writer = process.env.OASIS_ORBITDB_STORAGE_TOKEN;
const readerHeader = Buffer.from('Bearer ' + process.env.OASIS_ONION_READER);
const index = createHmac('sha256', key).update('OASIS private storage index v1').digest();
const format = 'oasis-aes256gcm-gzip-v2:';
const engine = 'http://127.0.0.1:9081';
const headers = { authorization: 'Bearer ' + writer };
let ready = false;
for (let attempt = 0; attempt < 60; attempt++) {
  try {
    const response = await fetch(engine + '/health', { headers, signal: AbortSignal.timeout(2500) });
    const data = response.ok ? await response.json() : {};
    if (typeof data.address === 'string' && data.address.startsWith('/orbitdb/')) {
      ready = true;
      break;
    }
  } catch (error) {
    if (error.name !== 'TypeError' && error.name !== 'TimeoutError') throw error;
  }
  await new Promise(resolve => setTimeout(resolve, 500));
}
if (!ready) throw new Error('The native OrbitDB service did not open its database.');

const publicRoutes = new Set();
for (const [offset, id] of ids.entries()) {
  const logical = 'oasis-teaching/' + id;
  const physical = 'oasis/private/v1/' + createHmac('sha256', index).update(logical).digest('hex');
  const route = '/kv?key=' + encodeURIComponent(physical);
  const record = JSON.stringify({
    id, name: 'Onion teaching holon ' + offset, holonType: 0, createdByAvatarId: owner, isPublic: offset < 3,
  });
  const nonce = randomBytes(12);
  const cipher = createCipheriv('aes-256-gcm', key, nonce);
  cipher.setAAD(Buffer.from(format + physical));
  const encrypted = Buffer.concat([cipher.update(gzipSync(JSON.stringify({ key: logical, value: record }))), cipher.final()]);
  const payload = format + Buffer.concat([nonce, cipher.getAuthTag(), encrypted]).toString('base64');
  const written = await fetch(engine + route, { method: 'PUT', headers, body: payload });
  if (!written.ok || typeof (await written.json()).hash !== 'string')
    throw new Error('OrbitDB did not acknowledge the native encrypted write.');
  const read = await fetch(engine + route, { headers });
  if (!read.ok || await read.text() !== payload) throw new Error('OrbitDB did not recover the exact ciphertext.');
  if (offset < 3) publicRoutes.add(route);
}

const server = createServer(async (request, response) => {
  const finish = (status, body = '') => {
    response.writeHead(status, { 'Cache-Control': 'no-store', 'Content-Type': 'text/plain' });
    response.end(body);
  };
  try {
    if (request.method !== 'GET') return finish(405);
    const supplied = Buffer.from(request.headers.authorization ?? '');
    if (supplied.length !== readerHeader.length || !timingSafeEqual(supplied, readerHeader)) return finish(401);
    if (!publicRoutes.has(request.url)) return finish(403);
    const upstream = await fetch(engine + request.url, { headers, signal: AbortSignal.timeout(2500) });
    return finish(upstream.status, await upstream.text());
  } catch {
    return finish(502);
  }
});
server.listen(9080, '127.0.0.1');
