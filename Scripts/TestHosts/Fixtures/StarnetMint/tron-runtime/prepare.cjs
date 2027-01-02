const fs = require('node:fs/promises');
const { TronWeb } = require('tronweb');
const solc = require('solc');

const genesis = '0000000000000000c93baa76a4a508f798a96f59156d9eb17ecede8ec845df2f';
const endpoint = process.env.OASIS_STARNET_TRON_RPC;
let stage = 'genesis';

async function native(path, body) {
  const response = await fetch(endpoint + path, { method: 'POST', redirect: 'error', signal: AbortSignal.timeout(10_000),
    headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body) });
  if (!response.ok) throw new Error('Owned native TRON request failed.');
  return response.json();
}
async function verifyGenesis() {
  for (const api of ['/wallet', '/walletsolidity']) {
    if ((await native(api + '/getblockbynum', { num: 0 })).blockID !== genesis) {
      throw new Error('The full and solidity nodes must belong to the exact private TRE network.');
    }
  }
}
async function confirmed(transactionId, contract = false) {
  if (!/^[0-9a-f]{64}$/.test(transactionId)) throw new Error('Missing native transaction identity.');
  for (let i = 0; i < 90; i++) {
    const transaction = await native('/walletsolidity/gettransactionbyid', { value: transactionId });
    const info = await native('/walletsolidity/gettransactioninfobyid', { value: transactionId });
    if (transaction.txID === transactionId && info.id === transactionId) {
      if (transaction.ret?.[0]?.contractRet !== 'SUCCESS' || info.result === 'FAILED' || (contract && info.receipt?.result !== 'SUCCESS')) {
        throw new Error('The owned original TRON transaction did not succeed.');
      }
      return info;
    }
    await new Promise(resolve => setTimeout(resolve, 1000));
  }
  throw new Error('The owned original TRON transaction was not solidified.');
}
async function main() {
  if (process.cwd() !== '/owned' || process.env.OASIS_STARNET_MINT_CONTAINER !== 'true' ||
      !/^http:\/\/(?:10\.\d+\.\d+\.\d+|172\.(?:1[6-9]|2\d|3[01])\.\d+\.\d+|192\.168\.\d+\.\d+):9090$/.test(endpoint ?? '')) {
    throw new Error('The TRON fixture requires its private TRE network.');
  }
  await verifyGenesis();
  stage = 'accounts';
  // The TRE default key funds only this checked disposable chain. The mint signer is generated anew.
  const sponsor = new TronWeb({ fullHost: endpoint, privateKey: '1'.padStart(64, '0') });
  const owner = await sponsor.createAccount();
  const recipient = await sponsor.createAccount();
  const fundingBlocks = [];
  for (const account of [owner, recipient]) {
    stage = 'funding';
    const tx = await sponsor.transactionBuilder.sendTrx(account.address.base58, 3_000_000_000, sponsor.defaultAddress.base58);
    const sent = await sponsor.trx.sendRawTransaction(await sponsor.trx.sign(tx));
    if (sent.result !== true || sent.txid !== tx.txID) throw new Error('The private test wallet funding was not accepted.');
    stage = 'funding-receipt';
    const receipt = await confirmed(tx.txID);
    if (!Number.isSafeInteger(receipt.blockNumber) || receipt.blockNumber <= 0) {
      throw new Error('The confirmed funding receipt lacks a valid block height.');
    }
    fundingBlocks.push(receipt.blockNumber);
  }
  stage = 'compile';
  const source = await fs.readFile('/owned/LocalNFT.sol', 'utf8');
  const storageSource = await fs.readFile('/owned/OASISKeyValueStore.sol', 'utf8');
  if (!solc.version().startsWith('0.8.26+')) throw new Error('Unexpected Solidity compiler.');
  const compiled = JSON.parse(solc.compile(JSON.stringify({ language: 'Solidity', sources: { 'LocalNFT.sol': { content: source }, 'OASISKeyValueStore.sol': { content: storageSource } },
    settings: { evmVersion: 'paris', optimizer: { enabled: true, runs: 200 }, outputSelection: { '*': { '*': ['abi', 'evm.bytecode.object'] } } } })));
  if (compiled.errors?.some(error => error.severity === 'error')) throw new Error('The exact local NFT contract could not compile.');
  const client = new TronWeb({ fullHost: endpoint, privateKey: owner.privateKey });
  async function deployContract(file, name, method) {
    const kind = name === 'LocalNFT' ? 'nft' : 'storage';
    stage = kind + '-deploy';
    const artifact = compiled.contracts[file][name];
    const unsigned = await client.transactionBuilder.createSmartContract({ abi: artifact.abi, bytecode: artifact.evm.bytecode.object,
      feeLimit: 1_000_000_000, callValue: 0, userFeePercentage: 100, originEnergyLimit: 10_000_000, name }, owner.address.base58);
    const sent = await client.trx.sendRawTransaction(await client.trx.sign(unsigned));
    if (sent.result !== true || sent.txid !== unsigned.txID) throw new Error('The private contract deployment was not accepted.');
    stage = kind + '-receipt';
    const receipt = await confirmed(unsigned.txID, true);
    stage = kind + '-authority';
    const address = TronWeb.address.fromHex(receipt.contract_address);
    const instance = await client.contract(artifact.abi, address);
    if (TronWeb.address.toHex(await instance[method]().call()).toLowerCase() !== owner.address.hex.toLowerCase()) {
      throw new Error('The deployed contract has the wrong native authority.');
    }
    return address;
  }
  const contract = await deployContract('LocalNFT.sol', 'LocalNFT', 'minter');
  const storage = await deployContract('OASISKeyValueStore.sol', 'OASISKeyValueStore', 'owner');
  stage = 'save';
  await fs.writeFile('/owned/tron-fixture.json', JSON.stringify({ genesis, fundingBlocks, owner: owner.address.base58,
    privateKey: owner.privateKey, publicKey: owner.publicKey, recipient: recipient.address.base58, contract, storage }), { flag: 'wx', mode: 0o600 });
}
main().catch(() => {
  console.error('STARNET_TRON_STAGE=' + stage);
  process.exit(1);
});
