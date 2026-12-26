// Read-only check from WEB4's own network namespace, before the mint journey.
(async () => {
  let stage = 10;
  try {
    const env = process.env;
    const config = JSON.parse(env.OASIS_DNA_JSON).OASIS.StorageProviders.HashgraphOASIS;
    const endpoint = process.argv[1];
    const contractId = process.argv[2];
    if (config.Network !== 'local' || config.StorageContractId !== contractId ||
        config.StorageOperatorAccountId !== '0.0.2' || !/^0\.0\.\d+$/.test(contractId) ||
        Object.keys(config.ConsensusNodes).length !== 1 || config.ConsensusNodes[endpoint] !== '0.0.3' ||
        !/^(?:10\.|172\.(?:1[6-9]|2\d|3[01])\.|192\.168\.)/.test(endpoint) ||
        require('node:net').isIPv4(endpoint.split(':')[0]) !== true || endpoint.split(':').length !== 2 ||
        !endpoint.endsWith(':50211') || !env.OASIS_STARNET_HEDERA_STORAGE_SIGNING_KEY ||
        env.OASIS_HEDERA_SDK_BRIDGE !== '/app/StarnetHederaSdkBridge/bridge.mjs') throw Error();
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
    process.exit(0);
  } catch { process.exit(stage); }
})();
