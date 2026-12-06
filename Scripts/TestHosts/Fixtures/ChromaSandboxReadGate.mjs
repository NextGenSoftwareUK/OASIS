import { createServer } from 'node:http';
import { timingSafeEqual } from 'node:crypto';

const [collection, ...ids] = process.argv.slice(2);
const isGuid = value => /^[0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12}$/.test(value);
if (!isGuid(collection) || ids.length !== 3 || new Set(ids).size !== 3 || !ids.every(isGuid))
  throw new Error('An exact owned Chroma collection and catalogue are required.');
const key = process.env.OASIS_CHROMA_GATE_KEY;
if (!/^[0-9a-f]{64}$/.test(key ?? ''))
  throw new Error('An owned Chroma reader credential is required.');

const route = '/api/v2/tenants/default_tenant/databases/default_database/collections/' + collection + '/get';
const authorization = Buffer.from('Bearer ' + key);
const allowed = new Set(ids);

createServer(async (request, response) => {
  const supplied = Buffer.from(request.headers.authorization ?? '');
  if (supplied.length !== authorization.length || !timingSafeEqual(supplied, authorization)) {
    response.writeHead(401).end();
    return;
  }
  if (request.method !== 'POST' || request.url !== route) {
    response.writeHead(403).end();
    return;
  }

  try {
    const parts = [];
    let size = 0;
    for await (const chunk of request) {
      size += chunk.length;
      if (size > 4096) {
        response.writeHead(413).end();
        return;
      }
      parts.push(chunk);
    }
    const body = JSON.parse(Buffer.concat(parts).toString('utf8'));
    if (Object.keys(body).length !== 4 || !Array.isArray(body.ids) || body.ids.length < 1 ||
        body.ids.length > 3 || new Set(body.ids).size !== body.ids.length ||
        !body.ids.every(id => allowed.has(id)) || JSON.stringify(body.include) !== '["documents"]' ||
        body.limit !== body.ids.length + 1 || body.offset !== 0) {
      response.writeHead(403).end();
      return;
    }

    const upstream = await fetch('http://chroma-engine:8000' + route, {
      method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body),
      redirect: 'error', signal: AbortSignal.timeout(8000)
    });
    const bytes = [];
    let length = 0;
    for await (const chunk of upstream.body) {
      length += chunk.byteLength;
      if (length > 65536) throw new Error('Owned native response was too large.');
      bytes.push(chunk);
    }
    response.writeHead(upstream.status, { 'Content-Type': 'application/json' }).end(Buffer.concat(bytes));
  } catch {
    if (!response.headersSent) response.writeHead(502).end();
    else response.destroy();
  }
}).listen(8000, '0.0.0.0');
