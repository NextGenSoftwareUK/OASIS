const { spawn } = require('node:child_process');
const net = require('node:net');
const { once } = require('node:events');

async function main() {
  if (process.cwd() !== '/owned' || process.env.OASIS_STARNET_MINT_CONTAINER !== 'true' || process.env.SUI_CONFIG_DIR !== '/owned/network') {
    throw new Error('The Sui runtime requires its owned disposable container.');
  }
  const child = spawn('/owned/sui', ['start', '--force-regenesis', '--with-faucet=127.0.0.1:9123', '--fullnode-rpc-port', '9000'], {
    stdio: ['ignore', 'ignore', 'ignore'],
  });
  child.once('error', () => process.exit(1));
  child.once('exit', () => process.exit(1));
  const createProxy = async (external, internal) => {
    const listener = net.createServer(remote => {
      const local = net.createConnection({ host: '127.0.0.1', port: internal });
      remote.on('error', () => local.destroy());
      local.on('error', () => remote.destroy());
      remote.pipe(local).pipe(remote);
    });
    listener.listen(external, '0.0.0.0');
    await once(listener, 'listening');
  };
  await Promise.all([createProxy(8081, 9000), createProxy(8080, 9123)]);
}
main().catch(() => {
  console.error('The owned Sui node did not establish its private listeners.');
  process.exit(1);
});
