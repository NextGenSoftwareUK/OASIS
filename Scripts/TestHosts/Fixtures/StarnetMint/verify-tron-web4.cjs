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

async function checkBoth() {
  for (const port of [50051, 50052]) {
    try { await checkTransport(port); }
    catch { process.exit(port === 50051 ? 21 : 22); }
  }
}

module.exports = { checkTransport };
if (process.argv[1] === 'owned-tron-transport') void checkBoth();
