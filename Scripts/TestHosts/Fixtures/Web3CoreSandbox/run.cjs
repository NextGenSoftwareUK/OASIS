const fs = require('node:fs/promises');
const path = require('node:path');
const { createHash } = require('node:crypto');
const { createServer } = require('node:http');
const { createRequire } = require('node:module');

const runtime = '/owned';
const load = createRequire(path.join(runtime, 'package.json'));
process.env.HARDHAT_CONFIG = path.join(runtime, 'hardhat.config.cjs');
process.env.HARDHAT_NETWORK = 'hardhat';
process.env.LOCAL_CHAIN_ID = '1337';
const hardhat = load('hardhat');
const solc = load('solc');
const { ethers } = load('ethers');

async function main() {
  const node = await hardhat.run('node:create-server', {
    hostname: '127.0.0.1', port: 0, provider: hardhat.network.provider,
  });
  const { port } = await node.listen();
  const upstream = 'http://127.0.0.1:' + port;
  const provider = new ethers.JsonRpcProvider(upstream);
  const owner = await provider.getSigner(0);
  const foreign = await provider.getSigner(1);
  const directory = path.join(runtime, 'Contracts');
  const contractName = 'Web3CoreOASIS.sol';
  const source = await fs.readFile(path.join(directory, contractName), 'utf8');
  const importSource = require('node:fs').readFileSync;
  const compiled = JSON.parse(solc.compile(JSON.stringify({
    language: 'Solidity',
    sources: { [contractName]: { content: source } },
    settings: { evmVersion: 'paris', optimizer: { enabled: true, runs: 200 },
      outputSelection: { '*': { '*': ['abi', 'evm.bytecode.object'] } } },
  }), { import: name => ({ contents: importSource(path.join(directory, name), 'utf8') }) }));
  if (compiled.errors?.some(issue => issue.severity === 'error'))
    throw new Error('The shipping Web3Core storage contract did not compile.');
  const artifact = compiled.contracts[contractName].Web3CoreOASIS;
  const factory = new ethers.ContractFactory(artifact.abi, artifact.evm.bytecode.object, owner);
  const contract = await factory.deploy();
  await contract.waitForDeployment();
  if (await contract.owner() !== await owner.getAddress()) throw new Error('The owned contract authority differs.');
  const address = contract.target.toLowerCase();

  const { records } = JSON.parse(await fs.readFile('/owned/records.json', 'utf8'));
  const slots = new Set();
  for (const record of records) {
    const idHex = '0x' + record.id.replaceAll('-', '');
    const id = BigInt(idHex);
    const externalId = ethers.zeroPadBytes(idHex, 32);
    const bytes = ethers.toUtf8Bytes(JSON.stringify(record));
    const committed = await (await contract.upsertHolon(id, externalId, bytes)).wait();
    const loaded = await contract.lookupHolon(id);
    if (committed.status !== 1 || loaded.EntityId !== id || loaded.ExternalId !== externalId ||
        ethers.toUtf8String(loaded.Info) !== JSON.stringify(record))
      throw new Error('The native Web3Core contract did not commit the exact teaching record.');
    if (record.isPublic) slots.add(contract.interface.encodeFunctionData('lookupHolon', [id]));
  }
  const publicRecord = records[0];
  const nativeId = BigInt('0x' + publicRecord.id.replaceAll('-', ''));
  let denied = false;
  try {
    await contract.connect(foreign).upsertHolon.staticCall(nativeId, ethers.ZeroHash, '0x');
  } catch (error) {
    if (error.code !== 'CALL_EXCEPTION') throw error;
    denied = true;
  }
  if (!denied || await contract.getHolonsCount() !== BigInt(records.length))
    throw new Error('The native Web3Core owner checks did not preserve the records.');

  const hash = createHash('sha256').update(Buffer.from((await provider.getCode(address)).slice(2), 'hex')).digest('hex');
  const server = createServer(async (request, response) => {
    const finish = (status, body = '') => {
      response.writeHead(status, { 'Content-Type': 'application/json', 'Cache-Control': 'no-store' });
      response.end(body);
    };
    try {
      if (request.method !== 'POST' || request.url !== '/') return finish(405);
      const chunks = [];
      let length = 0;
      for await (const chunk of request) {
        length += chunk.length;
        if (length > 4096) return finish(413);
        chunks.push(chunk);
      }
      const input = JSON.parse(Buffer.concat(chunks).toString('utf8'));
      if (input?.jsonrpc !== '2.0' || !Array.isArray(input.params) || Array.isArray(input) ||
          !['number', 'string'].includes(typeof input.id)) return finish(400);
      const [target, block] = input.params;
      const permitted = input.method === 'eth_chainId' && input.params.length === 0 ||
        input.method === 'eth_getCode' && input.params.length === 2 && target === address && block === 'latest' ||
        input.method === 'eth_call' && input.params.length === 2 && block === 'latest' &&
          target?.to?.toLowerCase() === address && slots.has(target?.data?.toLowerCase()) &&
          Object.keys(target).every(field => ['to', 'data', 'from'].includes(field));
      if (!permitted) return finish(403);
      const result = await fetch(upstream, {
        method: 'POST', headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify(input), signal: AbortSignal.timeout(3500),
      });
      return finish(result.status, await result.text());
    } catch {
      return finish(502);
    }
  });
  server.listen(8545, '0.0.0.0');
  await fs.writeFile('/owned/ready.json', JSON.stringify({ address, hash, selectors: [...slots] }));
  process.once('SIGTERM', async () => {
    server.close();
    provider.destroy();
    await node.close();
    process.exit(0);
  });
}

main().catch(error => {
  console.error(error.name, error.message.slice(0, 240));
  process.exit(1);
});
