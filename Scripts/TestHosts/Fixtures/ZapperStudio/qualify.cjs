'use strict';

const fs = require('node:fs');
const { setTimeout: pause } = require('node:timers/promises');
const { createPublicClient, http, parseAbi } = require('viem');
const app = 'http://127.0.0.1:5001/apps/aave-v2/tokens?network=ethereum&groupIds%5B%5D=supply';
const dataProvider = '0x057835ad21a177dbdd3090bb1cae03eacf78fc6d';
const catalogue = new Map([
  ['0x6b175474e89094c44da98b954eedeac495271d0f', '0x028171bca77440897b824ca71d1c56cac55b68a3'],
  ['0xa0b86991c6218b36c1d19d4a2e9eb0ce3606eb48', '0xbcca60bb61934080951369a648fb03df4f96263c'],
  ['0xc02aaa39b223fe8d0a0e5c4f27ead9083c756cc2', '0x030ba81f1c18d280636f32af80b9aad02cf0854e']
]);

async function readStudio() {
  const deadline = Date.now() + 150000;
  let observed = 0;
  while (Date.now() < deadline) {
    try {
      const response = await fetch(app, { signal: AbortSignal.timeout(45000) });
      if (response.ok) {
        const positions = await response.json();
        if (!Array.isArray(positions) || positions.length > 250) throw new Error('Unexpected Zapper position response');
        observed = positions.length;
        if (positions.length > 0) return positions;
      } else if (response.status < 500) throw new Error('Zapper Studio replied HTTP ' + response.status);
    } catch (error) {
      if (error.name !== 'TypeError' && error.name !== 'TimeoutError') throw error;
    }
    await pause(2000);
  }
  throw new Error('Native Aave positions did not become available in Zapper Studio, rows: ' + observed);
}

async function main() {
  const client = createPublicClient({ transport: http(process.env.ETHEREUM_NETWORK_PROVIDER) });
  const chain = await client.getChainId();
  if (chain !== 1) throw new Error('Zapper fixture must read Ethereum mainnet');
  const blockNumber = await client.getBlockNumber();
  const abi = parseAbi(['function getReserveTokensAddresses(address asset) view returns (address, address, address)']);
  for (const [asset, expected] of catalogue) {
    const result = await client.readContract({ address: dataProvider, abi, functionName: 'getReserveTokensAddresses',
      args: [asset], blockNumber });
    if (result[0].toLowerCase() !== expected) throw new Error('An exact Aave supply token did not match its native reserve');
  }
  const positions = await readStudio();
  if (!Array.isArray(positions) || positions.length > 250) throw new Error('Unexpected Zapper position response');
  for (const [asset, expected] of catalogue) {
    const matches = positions.filter((row) => row.address?.toLowerCase() === expected && row.groupId === 'supply');
    if (matches.length !== 1 || matches[0].network !== 'ethereum' ||
      !matches[0].tokens?.some((token) => token.address?.toLowerCase() === asset)) {
      throw new Error('Zapper did not resolve the exact native Ethereum supply position');
    }
  }
  fs.writeFileSync(process.env.ZAPPER_PROOF_PATH,
    JSON.stringify({ source: 'Zapper Studio registry', chainId: chain, exactAaveSupplyPositions: catalogue.size }));
}
main().catch((error) => { process.stderr.write(error.message + '\n'); process.exitCode = 1; });
