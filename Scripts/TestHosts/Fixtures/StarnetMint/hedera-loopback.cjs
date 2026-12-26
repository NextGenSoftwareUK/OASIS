'use strict';

// The shipping SDK requires local consensus and HTTP mirror addresses to be
// loopback. Both listeners live and die in the disposable WEB4 container.
const net = require('node:net');

function forward(port, host, targetPort) {
  const server = net.createServer(client => {
    const remote = net.connect({ host, port: targetPort });
    const close = () => { client.destroy(); remote.destroy(); };
    for (const socket of [client, remote]) {
      socket.on('error', close);
      socket.on('close', close);
    }
    client.pipe(remote).pipe(client);
  });
  return new Promise((resolve, reject) => {
    server.once('error', reject);
    server.listen(port, '127.0.0.1', () => resolve(server));
  });
}

async function start(consensus, mirror) {
  if (consensus === mirror || ![consensus, mirror].every(host =>
    net.isIPv4(host) && /^(?:10\.|172\.(?:1[6-9]|2\d|3[01])\.|192\.168\.)/.test(host))) {
    throw new Error('Expected distinct private fixture addresses.');
  }
  await forward(50211, consensus, 50211);
  await forward(5551, mirror, 5551);
}

module.exports = { forward, start };
if (process.argv[1] === 'owned-hedera-relay') {
  start(process.argv[2], process.argv[3]).catch(() => process.exit(1));
}
