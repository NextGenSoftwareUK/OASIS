'use strict';

// The shipping providers require local gRPC and HTTP mirror addresses to be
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

function targets(profile, hosts) {
  if (!hosts.every(host => net.isIPv4(host) &&
    /^(?:10\.|172\.(?:1[6-9]|2\d|3[01])\.|192\.168\.)/.test(host))) {
    throw new Error('Expected private fixture addresses.');
  }
  if (profile === 'hedera' && hosts.length === 2 && hosts[0] !== hosts[1]) {
    return [[50211, hosts[0]], [5551, hosts[1]]];
  }
  if (profile === 'tron' && hosts.length === 1) {
    return [[50051, hosts[0]], [50052, hosts[0]]];
  }
  throw new Error('Unexpected mint relay configuration.');
}

async function start(profile, ...hosts) {
  for (const [port, host] of targets(profile, hosts)) await forward(port, host, port);
}

module.exports = { forward, start, targets };
if (process.argv[1] === 'owned-mint-relay') {
  start(...process.argv.slice(2)).catch(() => process.exit(1));
}
