// Runs the OCHAIN anchor harness against an in-process Hardhat chain with a throwaway key.
//   node Scripts/TestHosts/run-local-ochain-evm-anchor.cjs   (build the harness in Release first)
//   Add 1 to give the same local chain the chain id of Ethereum mainnet. That checks the fee limits; its coins have no value.
const fs = require('node:fs');
const path = require('node:path');
const { createRequire } = require('node:module');
const { spawn } = require('node:child_process');

const root = path.resolve(__dirname, '../..');
const runtime = path.join(root, 'Providers/Blockchain/NextGenSoftware.OASIS.API.Providers.Web3CoreOASIS');
const load = createRequire(path.join(runtime, 'package.json'));
process.env.HARDHAT_CONFIG = path.join(runtime, 'hardhat.config.cjs');
process.env.HARDHAT_NETWORK = 'hardhat';
const chainId = process.argv[2] === '1' ? '1' : '1337';
process.env.LOCAL_CHAIN_ID = chainId;
const hardhat = load('hardhat');
const solc = load('solc');
const { ethers } = load('ethers');

async function main() {
  const server = await hardhat.run('node:create-server', { hostname: '127.0.0.1', port: 0, provider: hardhat.network.provider });
  const { port } = await server.listen();
  const rpc = 'http://127.0.0.1:' + port;
  const provider = new ethers.JsonRpcProvider(rpc);
  try {
    const owner = ethers.Wallet.createRandom().connect(provider);
    const funder = await provider.getSigner(0);
    await (await funder.sendTransaction({ to: owner.address, value: ethers.parseEther('10') })).wait();
    // The EVM provider only starts when its storage contract exists. Anchors do not use it.
    const contracts = path.join(runtime, 'Contracts');
    const entry = 'Web3CoreOASIS.sol';
    const compiled = JSON.parse(solc.compile(JSON.stringify({
      language: 'Solidity', sources: { [entry]: { content: fs.readFileSync(path.join(contracts, entry), 'utf8') } },
      settings: { evmVersion: 'paris', optimizer: { enabled: true, runs: 200 }, outputSelection: { '*': { '*': ['abi', 'evm.bytecode.object'] } } }
    }), { import: name => ({ contents: fs.readFileSync(path.join(contracts, name), 'utf8') }) }));
    const errors = (compiled.errors || []).filter(error => error.severity === 'error');
    if (errors.length) throw new Error(errors.map(error => error.formattedMessage).join('\n'));
    const artifact = compiled.contracts[entry].Web3CoreOASIS;
    const contract = await new ethers.ContractFactory(artifact.abi, artifact.evm.bytecode.object, owner).deploy();
    await contract.waitForDeployment();

    await new Promise((resolve, reject) => {
      const harness = spawn('dotnet', ['run', '--no-build', '-c', 'Release', '--project',
        'OASIS Architecture/NextGenSoftware.OASIS.API.Core.OChain.TestHarness', '--', 'anchor', 'evm', rpc, chainId, contract.target],
        { cwd: root, stdio: 'inherit', env: { ...process.env, OCHAIN_TEST_PRIVATE_KEY: owner.privateKey } });
      harness.once('error', reject);
      harness.once('exit', code => code === 0 ? resolve() : reject(new Error('The anchor harness exited with ' + code)));
    });
  } finally {
    provider.destroy();
    await server.close();
  }
}

main().catch(error => {
  console.error(error.message);
  process.exitCode = 1;
});
