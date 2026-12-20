import { readFileSync, writeFileSync } from 'node:fs';
import { createRequire } from 'node:module';
import { resolve } from 'node:path';
import { execute } from './SdkBridge/bridge.mjs';

if (process.env.GITHUB_ACTIONS !== 'true' || process.env.OASIS_STARNET_HEDERA_OWNED !== 'true' ||
    !process.cwd().startsWith(resolve(process.env.RUNNER_TEMP ?? '') + '/oasis-hedera.')) {
  throw new Error('The Hedera fixture requires its owned local consensus environment.');
}
const requireSdk = createRequire(new URL('./SdkBridge/package.json', import.meta.url));
const requireRuntime = createRequire(new URL('./package.json', import.meta.url));
const { AccountCreateTransaction, AccountInfoQuery, Client, Hbar, PrivateKey, TokenAssociateTransaction,
  TokenCreateTransaction, TokenSupplyType, TokenType, TransactionId } = requireSdk('@hiero-ledger/sdk');
const solc = requireRuntime('solc');
const sponsorKey = PrivateKey.fromStringDer(process.env.OASIS_HEDERA_LOCAL_SIGNING_KEY);
const nodes = { '127.0.0.1:50211': '0.0.3' };
const client = Client.forNetwork(nodes).setOperator('0.0.2', sponsorKey);

async function receipt(transaction, key) {
  const frozen = await transaction.freezeWith(client);
  const signed = key ? await frozen.sign(key) : frozen;
  const reply = await signed.execute(client);
  const result = await reply.getReceipt(client);
  if (result.status.toString() !== 'SUCCESS') throw new Error('Owned HTS fixture failed consensus receipt.');
  return result;
}
async function mirror(path) {
  const response = await fetch('http://127.0.0.1:5551/api/v1/' + path, { redirect: 'error', signal: AbortSignal.timeout(10_000) });
  return response.ok ? response.json() : null;
}

try {
  const sponsor = await new AccountInfoQuery().setAccountId('0.0.2').execute(client);
  if (sponsor.key.toString() !== sponsorKey.publicKey.toString()) throw new Error('Local genesis account identity differs.');
  const ownerKey = PrivateKey.generateED25519();
  const recipientKey = PrivateKey.generateED25519();
  const owner = (await receipt(new AccountCreateTransaction().setKeyWithoutAlias(ownerKey.publicKey).setInitialBalance(new Hbar(100)))).accountId.toString();
  const recipient = (await receipt(new AccountCreateTransaction().setKeyWithoutAlias(recipientKey.publicKey).setInitialBalance(new Hbar(100)))).accountId.toString();
  const collection = (await receipt(new TokenCreateTransaction().setTokenName('STARNET private NFT').setTokenSymbol('STARNET')
    .setTokenType(TokenType.NonFungibleUnique).setSupplyType(TokenSupplyType.Finite).setMaxSupply(50).setInitialSupply(0)
    .setTreasuryAccountId(owner).setAdminKey(ownerKey.publicKey).setSupplyKey(ownerKey.publicKey), ownerKey)).tokenId.toString();
  await receipt(new TokenAssociateTransaction().setAccountId(recipient).setTokenIds([collection]), recipientKey);
  const source = readFileSync(new URL('./OASISKeyValueStore.sol', import.meta.url), 'utf8');
  if (!solc.version().startsWith('0.8.26+')) throw new Error('Unexpected Solidity compiler.');
  const compiled = JSON.parse(solc.compile(JSON.stringify({ language: 'Solidity', sources: { 'Store.sol': { content: source } },
    settings: { evmVersion: 'paris', outputSelection: { '*': { '*': ['evm.bytecode.object'] } } } })));
  if (compiled.errors?.some(error => error.severity === 'error')) throw new Error('The shipping storage contract did not compile.');
  const bytecode = compiled.contracts['Store.sol'].OASISKeyValueStore.evm.bytecode.object;
  const request = { network: 'local', nodes, sender: '0.0.2', keyType: 'der', privateKey: process.env.OASIS_HEDERA_LOCAL_SIGNING_KEY,
    gas: 4_000_000, maxFeeTinybars: '10000000000' };
  async function submit(action, data) {
    const transactionId = TransactionId.generate(request.sender).toString();
    const result = await execute(action, { ...request, ...data, transactionId });
    if (result.transactionId !== transactionId || result.status !== 'SUCCESS') throw new Error('Owned storage deployment receipt did not succeed.');
    return result;
  }
  const file = await submit('bytecodeFileCreate', { contents: bytecode.slice(0, 1024) });
  for (let offset = 1024; offset < bytecode.length; offset += 1024) {
    await submit('bytecodeFileAppend', { fileId: file.fileId, contents: bytecode.slice(offset, offset + 1024) });
  }
  const storage = await submit('contractCreate', { fileId: file.fileId });
  const storageProbe = await execute('storageProbe', { ...request, contractId: storage.contractId });
  if (storageProbe.contractId !== storage.contractId || storageProbe.sender !== request.sender) throw new Error('Native storage owner verification failed.');
  let mirrored;
  for (let attempt = 0; attempt < 120; attempt++) {
    mirrored = await mirror('tokens/' + collection);
    if (mirrored?.token_id === collection && mirrored.treasury_account_id === owner && mirrored.type === 'NON_FUNGIBLE_UNIQUE') break;
    await new Promise(resolve => setTimeout(resolve, 1000));
  }
  if (mirrored?.token_id !== collection || mirrored.treasury_account_id !== owner) throw new Error('The owned mirror did not verify the new NFT collection.');
  writeFileSync('hedera-fixture.json', JSON.stringify({ owner, recipient, collection, storageContractId: storage.contractId,
    ownerPrivateKey: ownerKey.toStringDer(), ownerPublicKey: ownerKey.publicKey.toStringDer() }), { flag: 'wx', mode: 0o600 });
} finally {
  client.close();
}
