'use strict';
const test = require('node:test');
const assert = require('node:assert/strict');
const http2 = require('node:http2');
const http = require('node:http');
const { once } = require('node:events');
const { forward, start } = require('./hedera-loopback.cjs');

test('relay startup rejects public, duplicate and malformed targets before binding', async () => {
  for (const address of ['10.1.0.2', '192.0.2.1', '10.1.0.3:80', 'localhost', '127.0.0.1', '10.0.0.999']) {
    await assert.rejects(start('10.1.0.2', address), /distinct private/);
  }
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
      const response = await fetch(origin, { headers: { Connection: 'close' } });
      assert.ok(Buffer.from(await response.arrayBuffer()).equals(body));
    }
  }
});
