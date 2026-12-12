const assert = require('node:assert/strict');
const { randomUUID } = require('node:crypto');

async function qualifyMcpPlaces(endpoint, bearer, point) {
    assert.equal(process.env.GITHUB_ACTIONS, 'true');
    const url = new URL(endpoint);
    assert.equal(url.protocol, 'http:');
    assert.equal(url.hostname, '127.0.0.1');
    assert.equal(url.pathname, '/mcp');
    assert.ok(url.port && !url.search && !url.hash && !url.username && !url.password);

    let requestId = 0;
    let protocol = '2025-06-18';
    async function request(method, params, operation = randomUUID()) {
        const id = ++requestId;
        const response = await fetch(url, {
            method: 'POST',
            redirect: 'error',
            signal: AbortSignal.timeout(20000),
            headers: {
                Accept: 'application/json, text/event-stream',
                Authorization: 'Bearer ' + bearer,
                'Content-Type': 'application/json',
                'MCP-Protocol-Version': protocol,
                'X-Forwarded-Proto': 'https',
                'Idempotency-Key': operation,
                'X-COSMIC-Operation-Id': operation
            },
            body: JSON.stringify({ jsonrpc: '2.0', id, method, params })
        });
        assert.equal(response.status, 200, method + ' HTTP status');
        if (method === 'tools/call') {
            assert.equal(response.headers.get('x-oasis-usage-settlement'), 'settled', params.name + ' WEB6 usage settlement');
            assert.ok(response.headers.get('x-oasis-operation-id'), params.name + ' metered operation ID');
        }
        const body = await response.text();
        const frames = response.headers.get('content-type')?.startsWith('text/event-stream')
            ? body.split(/\r?\n\r?\n/).map(frame => frame.split(/\r?\n/)
                .filter(line => line.startsWith('data:')).map(line => line.slice(5).trimStart()).join('\n')).filter(Boolean)
            : [body];
        const message = frames.map(frame => JSON.parse(frame)).find(frame => frame.id === id);
        assert.ok(message?.result && !message.error, method + ' acknowledgement');
        return message.result;
    }

    const hello = await request('initialize', {
        protocolVersion: protocol, capabilities: {}, clientInfo: { name: 'oasis-places-qualification', version: '1.0.0' }
    });
    assert.equal(hello.serverInfo.name, 'oasis-web4-to-web10-mcp');
    assert.match(hello.protocolVersion, /^\d{4}-\d{2}-\d{2}$/);
    protocol = hello.protocolVersion;

    async function places(name, args, operation) {
        const result = await request('tools/call', { name: 'web4_places_' + name, arguments: args }, operation);
        assert.notEqual(result.isError, true, name + ' tool error');
        const content = result.content?.find(block => block.type === 'text');
        assert.ok(content, name + ' text result');
        const value = JSON.parse(content.text);
        assert.equal(value.isError, false, name + ' WEB4 acknowledgement');
        assert.notEqual(value.isWarning, true, name + ' storage warning');
        return value.result;
    }

    const { id: placeId, latitude, longitude } = point;
    const nearby = await places('nearby', { category: 'Mountain', latitude, longitude });
    assert.ok(nearby.some(row => row.id === placeId));
    const operation = randomUUID();
    const observed = await places('observe', {
        id: operation, placeId, latitude, longitude, observedUtc: new Date().toISOString(), sourceApp: 'MCP CI'
    }, operation);
    assert.equal(observed.oApp, 'MCP CI');
    assert.equal(observed.placeId, placeId);
    assert.equal(observed.karma, 100);
    const active = await places('presence', {});
    assert.deepEqual(active.map(row => row.id), [observed.id]);
    const history = await places('visits', { offset: 0, limit: 1 });
    assert.equal(history.total, 1);
    assert.deepEqual(history.items.map(row => row.id), [observed.id]);
    return observed.id;
}

if (require.main === module) {
    (async () => {
        const { endpoint, bearer, point } = JSON.parse(require('node:fs').readFileSync(0, 'utf8'));
        const id = await qualifyMcpPlaces(endpoint, bearer, point);
        console.log('MCP_PLACES_PROOF:' + id);
    })().catch(error => {
        console.error('MCP_PLACES_FAILURE:' + (error.code === 'ERR_ASSERTION' ? 'ASSERTION_FAILED' : 'REQUEST_FAILED'));
        process.exitCode = 1;
    });
}

module.exports = { qualifyMcpPlaces };
