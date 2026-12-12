'use strict';

const fs = require('node:fs');
const https = require('node:https');
const { timingSafeEqual } = require('node:crypto');

const contract = process.env.RESERVOIR_TEACHING_CONTRACT;
const reader = process.env.RESERVOIR_TEACHING_READER;
if (!/^0x[0-9a-f]{40}$/.test(contract) || !/^[0-9a-f]{64}$/.test(reader)) {
  throw new Error('The owned Reservoir gateway needs an exact native contract and read credential');
}
const credential = Buffer.from('Bearer ' + reader);
const tokens = new Set(['91', '92', '93'].map((id) => contract + ':' + id));

function send(response, status, body = '') {
  response.writeHead(status, { 'content-type': 'application/json', 'cache-control': 'no-store' });
  response.end(body);
}

const server = https.createServer({
  key: fs.readFileSync('/run/teaching/key.pem'),
  cert: fs.readFileSync('/run/teaching/server.pem'),
}, async (request, response) => {
  const received = Buffer.from(request.headers.authorization || '');
  if (received.length !== credential.length || !timingSafeEqual(received, credential)) {
    send(response, 401);
    return;
  }
  let url;
  try {
    url = new URL(request.url, 'https://reservoir-owned');
  } catch {
    send(response, 400);
    return;
  }
  const token = url.searchParams.get('tokens');
  if (request.method !== 'GET' || url.pathname !== '/tokens/v7' ||
      [...url.searchParams].length !== 1 || !tokens.has(token)) {
    send(response, 404);
    return;
  }
  try {
    const native = await fetch('http://indexer:3000/tokens/v7?' + new URLSearchParams({ tokens: token }),
      { signal: AbortSignal.timeout(8000), redirect: 'error' });
    if (native.status !== 200 || !native.body) {
      send(response, 502);
      return;
    }
    let length = 0;
    const parts = [];
    for await (const part of native.body) {
      length += part.byteLength;
      if (length > 128 * 1024) {
        send(response, 502);
        return;
      }
      parts.push(part);
    }
    send(response, 200, Buffer.concat(parts));
  } catch {
    send(response, 502);
  }
});
server.listen(8443, '0.0.0.0');
