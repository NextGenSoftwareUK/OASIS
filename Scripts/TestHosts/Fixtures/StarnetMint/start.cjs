'use strict';

const fs = require('node:fs/promises');
const path = require('node:path');
const { createRequire } = require('node:module');

let stage = 'validate-owned-container';

async function main() {
  const root = '/owned';
  if (process.cwd() !== root || process.env.OASIS_STARNET_MINT_CONTAINER !== 'true') {
    throw new Error('An owned STARNET mint fixture container is required.');
  }
  process.env.HARDHAT_CONFIG = path.join(root, 'hardhat.config.cjs');
  process.env.HARDHAT_NETWORK = 'hardhat';
  const load = createRequire(path.join(root, 'package.json'));
  const hardhat = load('hardhat');
  const solc = load('solc');
  const { ethers } = load('ethers');
  if (hardhat.network.name !== 'hardhat' || hardhat.network.config.forking?.enabled) {
    throw new Error('The mint fixture requires a fresh private chain without a fork.');
  }

  stage = 'start-private-chain';
  const server = await hardhat.run('node:create-server', {
    hostname: '0.0.0.0', port: 8081, provider: hardhat.network.provider,
  });
  await server.listen();
  const provider = new ethers.JsonRpcProvider('http://127.0.0.1:8081');
  try {
    const network = await provider.getNetwork();
    const genesis = await provider.getBlock(0);
    if (network.chainId !== 1337n || await provider.getBlockNumber() !== 0 || !genesis?.hash) {
      throw new Error('The mint fixture did not start a fresh chain with the expected test chain ID.');
    }

    stage = 'compile-owned-contracts';
    const entry = 'Web3CoreOASIS.sol';
    const multiTokenEntry = 'Web3CoreOASIS1155.sol';
    const directory = path.join(root, 'Contracts');
    const source = await fs.readFile(path.join(directory, entry), 'utf8');
    const multiTokenSource = await fs.readFile(path.join(directory, multiTokenEntry), 'utf8');
    const { readFileSync } = require('node:fs');
    const compiled = JSON.parse(solc.compile(JSON.stringify({
      language: 'Solidity',
      sources: { [entry]: { content: source }, [multiTokenEntry]: { content: multiTokenSource } },
      settings: { evmVersion: 'paris', optimizer: { enabled: true, runs: 200 }, outputSelection: { '*': { '*': ['abi', 'evm.bytecode.object'] } } },
    }), { import: (name) => ({ contents: readFileSync(path.join(directory, name), 'utf8') }) }));
    if (compiled.errors?.some((error) => error.severity === 'error')) {
      throw new Error('The mint fixture could not compile the shipping Web3Core contract.');
    }
    stage = 'deploy-erc721';
    const artifact = compiled.contracts[entry].Web3CoreOASIS;
    const owner = ethers.Wallet.createRandom().connect(provider);
    const deployer = new ethers.NonceManager(owner);
    await provider.send('hardhat_setBalance', [owner.address, ethers.toQuantity(ethers.parseEther('100'))]);
    const contract = await new ethers.ContractFactory(artifact.abi, artifact.evm.bytecode.object, deployer).deploy();
    await contract.waitForDeployment();
    if (await contract.owner() !== owner.address) throw new Error('The mint fixture contract has the wrong owner.');
    stage = 'deploy-erc1155';
    const multiTokenArtifact = compiled.contracts[multiTokenEntry].Web3CoreOASIS1155;
    const multiToken = await new ethers.ContractFactory(multiTokenArtifact.abi, multiTokenArtifact.evm.bytecode.object, deployer).deploy();
    await multiToken.waitForDeployment();
    if (await multiToken.owner() !== owner.address || !(await multiToken.supportsInterface('0xd9b67a26')))
      throw new Error('The owned ERC1155 fixture did not establish its exact contract model.');

    stage = 'verify-contract-abi-and-publish-receipt';
    const metadataSelector = new ethers.Interface(artifact.abi).getFunction('nftMetadata').selector;
    if (new ethers.Interface(multiTokenArtifact.abi).getFunction('nftMetadata').selector !== metadataSelector)
      throw new Error('The two owned NFT contracts must expose the same native metadata getter.');
    const staged = path.join(root, 'mint-fixture.tmp');
    await fs.writeFile(staged, JSON.stringify({
      chainId: Number(network.chainId), genesisHash: genesis.hash,
      contractAddress: await contract.getAddress(), erc1155ContractAddress: await multiToken.getAddress(),
      ownerAddress: owner.address, signingKey: owner.privateKey, metadataSelector,
      destinationAddress: ethers.Wallet.createRandom().address,
    }), { flag: 'wx', mode: 0o600 });
    await fs.rename(staged, path.join(root, 'mint-fixture.json'));
  } finally {
    provider.destroy();
  }
}

main().catch(() => {
  console.error('STARNET_MINT_FIXTURE_FAILURE:' + stage);
  process.exit(1);
});
