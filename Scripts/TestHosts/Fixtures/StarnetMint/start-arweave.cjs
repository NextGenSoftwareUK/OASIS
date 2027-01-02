const fs = require('node:fs/promises');
const net = require('node:net');
const { once } = require('node:events');
let stage = 'environment';

async function main() {
  if (process.cwd() !== '/owned' || process.env.OASIS_STARNET_MINT_CONTAINER !== 'true') {
    throw new Error('The Arweave fixture requires its owned disposable container.');
  }
  stage = 'dependencies';
  const ArLocal = require('/owned/LocalState/COSMIC/ArweaveRuntime/node_modules/arlocal').default;
  const Arweave = require('/owned/LocalState/COSMIC/ArweaveRuntime/node_modules/arweave');
  stage = 'listener';
  const localPort = 1984;
  await fs.mkdir('/owned/arweave-data', { recursive: true });
  const node = new ArLocal(localPort, false, '/owned/arweave-data', true);
  await node.start();
  const listener = node.getServer();
  if (!listener.listening) await once(listener, 'listening');
  if (listener.address().address !== '127.0.0.1') throw new Error('Unexpected native listener.');
  stage = 'network';
  const arweave = Arweave.init({ host: '127.0.0.1', port: localPort, protocol: 'http' });
  const initial = await arweave.network.getInfo();
  if (!Number.isInteger(initial.height) || initial.height < 0 || initial.height > 1) {
    throw new Error('Expected a fresh test network.');
  }
  stage = 'wallet';
  const wallet = await arweave.wallets.generate();
  const address = await arweave.wallets.jwkToAddress(wallet);
  stage = 'funding';
  const funded = await arweave.api.get('mint/' + address + '/100000000000000');
  const mined = await arweave.api.get('mine');
  if (funded.status !== 200 || mined.status !== 200 || BigInt(await arweave.wallets.getBalance(address)) <= 0n) {
    throw new Error('The private test faucet could not fund the fixture.');
  }
  // The runner validates the Docker network is owned and internal before starting this container.
  // Only the private container interface and loopback native listener participate.
  stage = 'bridge';
  const proxy = net.createServer(remote => {
    const local = net.createConnection({ host: '127.0.0.1', port: localPort });
    remote.on('error', () => local.destroy());
    local.on('error', () => remote.destroy());
    remote.pipe(local).pipe(remote);
  });
  proxy.listen(8081, '0.0.0.0');
  await once(proxy, 'listening');
  stage = 'handoff';
  await fs.writeFile('/owned/arweave-fixture.tmp', JSON.stringify({ address, wallet }), { flag: 'wx', mode: 0o600 });
  await fs.rename('/owned/arweave-fixture.tmp', '/owned/arweave-fixture.json');
}

main().catch(() => {
  console.error('STARNET_ARWEAVE_STAGE=' + stage);
  process.exit(1);
});
