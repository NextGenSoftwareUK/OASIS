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
