'use strict';

const fs = require('node:fs');
const ethers = require('ethers');
const wrapSolc = require('solc/wrapper');
const solc = wrapSolc(require('/tmp/oasis-soljson.cjs'));
const sleep = require('node:timers/promises').setTimeout;
const native = new ethers.providers.JsonRpcProvider('http://chain:8545', 1);
const indexer = 'http://indexer:3000';
const tokenIds = ['91', '92', '93'];

async function until(label, timeoutMs, checker) {
  const expires = Date.now() + timeoutMs;
  while (Date.now() < expires) {
    try {
      const result = await checker();
      if (result) return result;
    } catch (error) {
      if (error.name !== 'TypeError' && error.name !== 'TimeoutError' && error.code !== 'NETWORK_ERROR') {
        throw error;
      }
    }
    await sleep(1500);
  }
  throw new Error(label + ' did not complete within its owned fixture budget');
}

function compileTeachingCollection() {
  const file = 'TeachingCollection.sol';
  const source = `// SPDX-License-Identifier: MIT
pragma solidity ^0.8.24;
import '@openzeppelin/contracts/token/ERC721/ERC721.sol';
contract TeachingCollection is ERC721 {
    constructor() ERC721('OASIS teaching collection', 'OACQL') {
        _mint(msg.sender, 91);
        _mint(msg.sender, 92);
        _mint(msg.sender, 93);
    }
}`;
  const input = { language: 'Solidity', sources: { [file]: { content: source } },
    settings: { evmVersion: 'paris', outputSelection: { '*': { '*': ['abi', 'evm.bytecode.object'] } } } };
  const output = JSON.parse(solc.compile(JSON.stringify(input), { import: (path) => {
    if (!path.startsWith('@openzeppelin/contracts/') || path.includes('..')) return { error: 'Unexpected source' };
    const resolved = require.resolve(path, { paths: ['/indexer/packages/contracts'] });
    return { contents: fs.readFileSync(resolved, 'utf8') };
  } }));
  const failures = (output.errors || []).filter((item) => item.severity === 'error');
  if (failures.length) throw new Error(failures.map((item) => item.message).join(' / '));
  return output.contracts[file].TeachingCollection;
}

async function requestToken(contract, tokenId) {
  const response = await fetch(indexer + '/tokens/v7?' + new URLSearchParams({ tokens: contract + ':' + tokenId }),
    { signal: AbortSignal.timeout(8000) });
  if (response.status !== 200) throw new Error('Reservoir v7 token lookup returned HTTP ' + response.status);
  return (await response.json()).tokens;
}

async function main() {
  await until('Native Hardhat', 45000, async () => (await native.getNetwork()).chainId === 1);
  const compiled = compileTeachingCollection();
  const factory = new ethers.ContractFactory(compiled.abi, compiled.evm.bytecode.object, native.getSigner());
  const deployed = await factory.deploy();
  const receipt = await deployed.deployTransaction.wait();
  if (receipt.status !== 1 || receipt.logs.length !== tokenIds.length) {
    throw new Error('Native ERC-721 deployment did not emit the exact owned catalogue');
  }
  const actualTokens = receipt.logs.map((entry) => deployed.interface.parseLog(entry).args.tokenId.toString());
  if (actualTokens.join() !== tokenIds.join()) throw new Error('Native ERC-721 Transfer identities differ');
  const contract = deployed.address.toLowerCase();
  await until('Reservoir SQL and Redis liveness', 180000, async () => {
    const response = await fetch(indexer + '/livez', { signal: AbortSignal.timeout(5000) });
    return response.status === 200 && await response.json() === true;
  });
  const ingest = { fromBlock: receipt.blockNumber, toBlock: receipt.blockNumber,
    syncDetails: { method: 'address', address: contract }, blocksPerBatch: 1, backfill: true,
    syncEventsOnly: false, useArchiveRpcProvider: false };
  const send = (headers) => fetch(indexer + '/admin/sync-events', {
    method: 'POST', headers: { 'content-type': 'application/json', ...headers },
    body: JSON.stringify(ingest), signal: AbortSignal.timeout(12000)
  });
  const denied = await send({ 'x-admin-api-key': 'unprivileged-test-reader' });
  if (denied.status !== 401) throw new Error('The Reservoir ingestion endpoint admitted an invalid admin credential');
  const authorized = await send({ 'x-admin-api-key': process.env.FIXTURE_ADMIN });
  if (authorized.status !== 200 || (await authorized.json()).message !== 'Request accepted') {
    throw new Error('The first-party Reservoir event backfill rejected the native block');
  }
  const found = await until('Native Reservoir event ingestion', 220000, async () => {
    const rows = await Promise.all(tokenIds.map((tokenId) => requestToken(contract, tokenId)));
    if (!rows.every((items) => items.length === 1)) return false;
    if (rows.some((items, position) => items[0].token.contract !== contract ||
      items[0].token.tokenId !== tokenIds[position] || items[0].token.kind !== 'erc721')) throw new Error('Reservoir returned an unreviewed token identity');
    return rows.length;
  });
  if ((await requestToken(contract, '999')).length !== 0) throw new Error('A nonexistent native token was materialized');
  process.stdout.write('SANDY_RESERVOIR_NATIVE_PROOF ' + JSON.stringify({ contract, tokenIds, indexedTokenCount: found,
    nativeErc721ReceiptsMatched: true, nonexistentAbsent: true, unauthorizedIngestionDenied: true }) + '\n');
}

main().catch((error) => {
  process.stderr.write((error && error.message || 'Native Reservoir proof failed') + '\n');
  process.exitCode = 1;
});
