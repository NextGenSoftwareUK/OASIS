'use strict';
const test = require('node:test');
const assert = require('node:assert/strict');
const http2 = require('node:http2');
const http = require('node:http');
const { once } = require('node:events');
const { forward, start, targets } = require('./mint-loopback.cjs');

test('relay startup rejects public, duplicate and malformed targets before binding', async () => {
  for (const address of ['10.1.0.2', '192.0.2.1', '10.1.0.3:80', 'localhost', '127.0.0.1', '10.0.0.999']) {
    await assert.rejects(start('hedera', '10.1.0.2', address), /private fixture|Unexpected mint/);
  }
});

test('mint relays only bind the protocol ports for each owned profile', () => {
  assert.deepEqual(targets('tron', ['172.18.0.2']), [[50051, '172.18.0.2'], [50052, '172.18.0.2']]);
  assert.deepEqual(targets('hedera', ['10.0.0.5', '10.0.0.6']), [[50211, '10.0.0.5'], [5551, '10.0.0.6']]);
  assert.throws(() => targets('tron', ['127.0.0.1']));
  assert.throws(() => targets('tron', ['10.0.0.1', '10.0.0.2']));
  assert.throws(() => targets('unknown', ['10.0.0.1']));
});

test('loopback carries concurrent HTTP/2 streams and HTTP mirror responses intact', {timeout: 10000}, async t => {
  const body = Buffer.alloc(1048576, 37);
  for (const protocol of [http2, http]) {
    const service = protocol.createServer((request, response) => response.end(body));
    service.listen(0, '127.0.0.1');
    await once(service, 'listening');
    t.after(() => { service.close(); });
    const relay = await forward(0, '127.0.0.1', service.address().port);
    t.after(() => { relay.close(); });
    assert.equal(relay.address().address, '127.0.0.1');
    const origin = 'http://127.0.0.1:' + relay.address().port;
    if (protocol === http2) {
      await require('./verify-tron-web4.cjs').checkTransport(relay.address().port);
      const client = http2.connect(origin);
      t.after(() => client.destroy());
      await Promise.all([1, 2].map(async index => {
        const request = client.request({ ':path': '/' + index });
        request.end();
        const chunks = [];
        for await (const chunk of request) chunks.push(chunk);
        assert.ok(Buffer.concat(chunks).equals(body));
      }));
      client.close();
    } else {
      await assert.rejects(require('./verify-tron-web4.cjs').checkTransport(relay.address().port));
      const response = await fetch(origin, { headers: { Connection: 'close' } });
      assert.ok(Buffer.from(await response.arrayBuffer()).equals(body));
    }
  }
});

test('TRON relays require the exact genesis from both native RPC services', async t => {
  const { checkGenesis, matchesGenesis } = require('./verify-tron-web4.cjs');
  const genesis = 'ab'.repeat(32);
  const id = Buffer.from('1a20' + genesis, 'hex');
  const frame = payload => {
    const header = Buffer.alloc(5);
    header.writeUInt32BE(payload.length, 1);
    return Buffer.concat([header, payload]);
  };
  const header = Buffer.concat([Buffer.from([18, 128, 1]), Buffer.alloc(128)]);
  const valid = frame(Buffer.concat([header, id]));
  for (const bad of [frame(header), frame(Buffer.concat([id, id])), valid.subarray(0, -1),
    frame(Buffer.concat([id, Buffer.from([10, 128])])), frame(Buffer.concat([Buffer.from([10, id.length]), id]))]) {
    assert.equal(matchesGenesis(bad, genesis), false);
  }
  const service = http2.createServer();
  let status = '0';
  const paths = [];
  service.on('stream', (stream, headers) => {
    paths.push(headers[':path']);
    const chunks = [];
    stream.on('data', chunk => chunks.push(chunk));
    stream.on('end', () => {
      assert.deepEqual(Buffer.concat(chunks), Buffer.alloc(5));
      stream.respond({ ':status': 200, 'content-type': 'application/grpc' }, { waitForTrailers: true });
      stream.on('wantTrailers', () => stream.sendTrailers({ 'grpc-status': status }));
      stream.write(valid.subarray(0, 7));
      stream.end(valid.subarray(7));
    });
  });
  service.listen(0, '127.0.0.1');
  await once(service, 'listening');
  t.after(() => service.close());
  const relay = await forward(0, '127.0.0.1', service.address().port);
  t.after(() => relay.close());
  const port = relay.address().port;
  for (const name of ['Wallet', 'WalletSolidity']) await checkGenesis(port, name, genesis);
  assert.deepEqual(paths, ['/protocol.Wallet/GetBlockByNum2', '/protocol.WalletSolidity/GetBlockByNum2']);
  await assert.rejects(checkGenesis(port, 'Wallet', 'ff'.repeat(32)), /genesis/);
  status = '14';
  await assert.rejects(checkGenesis(port, 'Wallet', genesis), /genesis/);
});

test('Hedera consensus must confirm the exact treasury and supply authority', () => {
  const { matchesMintAuthority } = require('./verify-hedera-web4.cjs');
  const info = { tokenId: '0.0.77', treasuryAccountId: '0.0.42', tokenType: 'NON_FUNGIBLE_UNIQUE',
    supplyKey: { toStringDer: () => 'fixture-authority' } };
  const matches = changes => matchesMintAuthority({ ...info, ...changes }, '0.0.77', '0.0.42', 'fixture-authority');
  assert.equal(matches({}), true);
  for (const change of [{ tokenId: '0.0.78' }, { treasuryAccountId: '0.0.43' }, { tokenType: 'FUNGIBLE_COMMON' },
    { supplyKey: null }, { supplyKey: {} }, { supplyKey: { toStringDer: () => 'another-authority' } }]) {
    assert.equal(matches(change), false);
  }
});

test('Hedera mirror must identify the fresh owned NFT treasury before minting', () => {
  const { matchesCollection } = require('./verify-hedera-web4.cjs');
  const token = { token_id: '0.0.500', treasury_account_id: '0.0.400', type: 'NON_FUNGIBLE_UNIQUE',
    total_supply: '0', deleted: false };
  const matches = overrides => matchesCollection({ ...token, ...overrides }, token.token_id, token.treasury_account_id);
  assert.equal(matches({}), true);
  assert.equal(matches({ total_supply: 0 }), true);
  for (const change of [{ token_id: '0.0.501' }, { treasury_account_id: '0.0.401' },
    { type: 'FUNGIBLE_COMMON' }, { total_supply: '1' }, { total_supply: ['0'] },
    { deleted: true }, { deleted: undefined }]) assert.equal(matches(change), false);
});
