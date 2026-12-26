// Read-only check from WEB4's own network namespace, before the mint journey.
function matchesCollection(value, collection, owner) {
  return value?.token_id === collection && value.treasury_account_id === owner &&
    value.type === 'NON_FUNGIBLE_UNIQUE' && value.deleted === false &&
    (value.total_supply === '0' || value.total_supply === 0);
}

function matchesMintAuthority(info, collection, owner, expectedKey) {
  return typeof expectedKey === 'string' && expectedKey.length > 0 &&
    info?.tokenId?.toString() === collection && info.treasuryAccountId?.toString() === owner &&
    info.tokenType?.toString() === 'NON_FUNGIBLE_UNIQUE' && info.supplyKey?.toStringDer?.() === expectedKey;
}

module.exports = { matchesCollection, matchesMintAuthority };

async function verify() {
  let stage = 10;
  try {
    const env = process.env;
    const config = JSON.parse(env.OASIS_DNA_JSON).OASIS.StorageProviders.HashgraphOASIS;
    const endpoint = process.argv[1];
    const contractId = process.argv[2];
    const ownerId = env.OASIS_STARNET_HEDERA_MINT_OWNER;
    if (!/^0[.]0[.][1-9][0-9]*$/.test(ownerId)) throw Error();
    if (config.Network !== 'local' || config.StorageContractId !== contractId ||
        config.StorageOperatorAccountId !== '0.0.2' || !/^0\.0\.\d+$/.test(contractId) ||
        Object.keys(config.ConsensusNodes).length !== 1 || config.ConsensusNodes[endpoint] !== '0.0.3' ||
        endpoint !== '127.0.0.1:50211' || config.RpcEndpoint !== 'http://127.0.0.1:5551' ||
        !/^0[.]0[.][0-9]+$/.test(process.argv[3]) || !env.OASIS_STARNET_HEDERA_STORAGE_SIGNING_KEY ||
        env.OASIS_HEDERA_SDK_BRIDGE !== '/app/StarnetHederaSdkBridge/bridge.mjs') throw Error();
    stage = 14;
    const collection = process.argv[3];
    const mirror = await fetch(config.RpcEndpoint + '/api/v1/tokens/' + collection,
      { redirect: 'error', signal: AbortSignal.timeout(10000) });
    if (mirror.status !== 200 || !matchesCollection(await mirror.json(), collection, ownerId)) throw Error();
    stage = 11;
    const { execute } = await import(env.OASIS_HEDERA_SDK_BRIDGE);
    const request = { network: 'local', nodes: config.ConsensusNodes, contractId,
      sender: '0.0.2', keyType: 'der', privateKey: env.OASIS_STARNET_HEDERA_STORAGE_SIGNING_KEY,
      gas: 4000000, maxFeeTinybars: '10000000000' };
    stage = 12;
    const owner = await execute('storageProbe', request);
    if (owner.contractId !== contractId || owner.sender !== request.sender) throw Error();
    stage = 13;
    const keys = await execute('storageList', { ...request, prefix: '' });
    if (!Array.isArray(keys) || keys.length !== 0) throw Error();
    // The storage probe uses the genesis operator. Check the distinct mint signer
    // against the owned consensus node without sending a mint or transfer.
    stage = 15;
    const sdk = require('node:module').createRequire(env.OASIS_HEDERA_SDK_BRIDGE)('@hiero-ledger/sdk');
    const key = sdk.PrivateKey.fromStringDer(env.OASIS_STARNET_HEDERA_MINT_KEY);
    const expectedKey = env.OASIS_STARNET_HEDERA_MINT_PUBLIC_KEY;
    if (key.publicKey.toStringDer() !== expectedKey) throw Error();
    const client = sdk.Client.forNetwork(config.ConsensusNodes);
    try {
      client.setOperator(ownerId, key);
      stage = 16;
      const info = await new sdk.TokenInfoQuery().setTokenId(collection).execute(client);
      stage = 17;
      if (!matchesMintAuthority(info, collection, ownerId, expectedKey)) throw Error();
    } finally { client.close(); }
    process.exit(0);
  } catch { process.exit(stage); }
}
