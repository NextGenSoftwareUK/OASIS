// Deploys one OASIS storage contract per EVM provider to a local Anvil chain and writes the settings the
// provider TestHarnesses read. Local chain only: the owner key is random, funded from Anvil, and never leaves the run.
const fs = require('node:fs');
const path = require('node:path');
const { createRequire } = require('node:module');

const root = path.resolve(__dirname, '../..');
const runtime = path.join(root, 'Providers/Blockchain/NextGenSoftware.OASIS.API.Providers.Web3CoreOASIS');
const load = createRequire(path.join(runtime, 'package.json'));
const solc = load('solc');
const { ethers } = load('ethers');

const providers = ['EthereumOASIS', 'ArbitrumOASIS', 'PolygonOASIS', 'OptimismOASIS', 'BaseOASIS', 'LineaOASIS',
  'ScrollOASIS', 'zkSyncOASIS', 'AbstractOASIS', 'BerachainOASIS', 'FantomOASIS', 'MonadOASIS', 'RootstockOASIS',
  'SeiOASIS', 'BNBChainOASIS', 'Web3CoreOASIS', 'FhenixOASIS', 'BasechainOASIS', 'RoninOASIS', 'ImmutableZkEVMOASIS', 'AvalancheOASIS'];

async function main() {
  const [rpc, out] = process.argv.slice(2);
  if (!rpc || !out) throw new Error('Supply the local RPC URL and the settings file to write.');
  const url = new URL(rpc);
  if (!['127.0.0.1', 'localhost'].includes(url.hostname)) throw new Error('Only a loopback chain may be used.');

  const provider = new ethers.JsonRpcProvider(rpc);
  const chainId = (await provider.getNetwork()).chainId;
  if (chainId !== 31337n) throw new Error('Expected the local Anvil chain.');

  const owner = ethers.Wallet.createRandom().connect(provider);
  const funder = await provider.getSigner(0);
  await (await funder.sendTransaction({ to: owner.address, value: ethers.parseEther('100') })).wait();

  const contracts = path.join(runtime, 'Contracts');
  const entry = 'Web3CoreOASIS.sol';
  const compiled = JSON.parse(solc.compile(JSON.stringify({
    language: 'Solidity',
    sources: { [entry]: { content: fs.readFileSync(path.join(contracts, entry), 'utf8') } },
    settings: { evmVersion: 'paris', optimizer: { enabled: true, runs: 200 }, outputSelection: { '*': { '*': ['abi', 'evm.bytecode.object'] } } }
  }), { import: name => ({ contents: fs.readFileSync(path.join(contracts, name), 'utf8') }) }));
  const errors = (compiled.errors || []).filter(error => error.severity === 'error');
  if (errors.length) throw new Error(errors.map(error => error.formattedMessage).join('\n'));
  const artifact = compiled.contracts[entry].Web3CoreOASIS;
  const factory = new ethers.ContractFactory(artifact.abi, artifact.evm.bytecode.object, owner);

  const settings = [`OASIS_LOCAL_EVM_RPC=${rpc}`, `OASIS_LOCAL_EVM_CHAIN_ID=${chainId}`,
    `OASIS_LOCAL_EVM_PRIVATE_KEY=${owner.privateKey}`];
  let nonce = await owner.getNonce();
  for (const name of providers) {
    const contract = await factory.deploy({ nonce: nonce++ });
    await contract.waitForDeployment();
    settings.push(`OASIS_LOCAL_EVM_CONTRACT_${name}=${contract.target}`);
  }
  fs.writeFileSync(out, settings.join('\n') + '\n', { mode: 0o600 });
  console.log(`Deployed ${providers.length} storage contracts.`);
  provider.destroy();
}

main().catch(error => {
  console.error(error.message);
  process.exitCode = 1;
});
