'use strict';

const http2 = require('node:http2');

function checkTransport(port) {
  const session = http2.connect('http://127.0.0.1:' + port);
  return new Promise((resolve, reject) => {
    const timeout = setTimeout(() => finish(new Error('timeout')), 5000);
    function finish(error) {
      clearTimeout(timeout);
      session.destroy();
      if (error) reject(error);
      else resolve();
    }
    session.once('error', finish);
    session.once('remoteSettings', () => {
      if (!session.ping(error => finish(error))) finish(new Error('ping unavailable'));
    });
  });
}

// GetBlockByNum2 returns one uncompressed BlockExtention. Its three
// top-level fields are length-delimited, and only field 3 is the block ID.
function matchesGenesis(frame, expected) {
  if (!/^[0-9a-f]{64}$/.test(expected) || frame.length < 5 ||
      frame[0] !== 0 || frame.readUInt32BE(1) !== frame.length - 5) return false;
  let found = false;
  for (let i = 5; i < frame.length;) {
    const tag = frame[i++];
    if (![10, 18, 26].includes(tag)) return false;
    let length = 0;
    for (let shift = 0; ; shift += 7) {
      if (shift > 28 || i >= frame.length) return false;
      const byte = frame[i++];
      length += (byte & 127) * 2 ** shift;
      if (!(byte & 128)) break;
    }
    if (i + length > frame.length) return false;
    if (tag === 26) {
      if (found || length !== 32 || frame.toString('hex', i, i + length) !== expected) return false;
      found = true;
    }
    i += length;
  }
  return found;
}

function checkGenesis(port, service, expected) {
  return new Promise((resolve, reject) => {
    const session = http2.connect('http://127.0.0.1:' + port);
    const timer = setTimeout(() => finish(false), 5000);
    function finish(ok) {
      clearTimeout(timer);
      session.destroy();
      if (ok) resolve();
      else reject(new Error('Private TRON genesis verification failed.'));
    }
    session.on('error', () => finish(false));
    const rpc = session.request({ ':method': 'POST', ':path': '/protocol.' + service + '/GetBlockByNum2',
      'content-type': 'application/grpc', te: 'trailers' });
    let valid = false;
    let status;
    const chunks = [];
    let size = 0;
    rpc.on('error', () => finish(false));
    rpc.on('response', headers => {
      valid = headers[':status'] === 200 && /^application\/grpc(?:[;+]|$)/.test(headers['content-type']);
    });
    rpc.on('trailers', headers => { status = headers['grpc-status']; });
    rpc.on('data', chunk => {
      size += chunk.length;
      if (size > 4 * 1024 * 1024) return finish(false);
      chunks.push(chunk);
    });
    rpc.on('end', () => finish(valid && status === '0' && matchesGenesis(Buffer.concat(chunks), expected)));
    // An empty NumberMessage selects block zero.
    rpc.end(Buffer.alloc(5));
  });
}

async function checkBoth() {
  await Promise.all([50051, 50052].map(async port => {
    try { await checkTransport(port); }
    catch { process.exit(port === 50051 ? 21 : 22); }
    try { await checkGenesis(port, port === 50051 ? 'Wallet' : 'WalletSolidity', process.argv[2]); }
    catch { process.exit(port === 50051 ? 23 : 24); }
  }));
}

module.exports = { checkTransport, checkGenesis, matchesGenesis };
if (process.argv[1] === 'owned-tron-transport') void checkBoth();
