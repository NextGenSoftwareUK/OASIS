'use strict';

const http = require('node:http');

for (const [listenPort, targetPort] of [[18080, 8080], [18081, 8081]]) {
  http.createServer((request, response) => {
    const upstream = http.request({
      hostname: 'mongo',
      port: targetPort,
      path: request.url,
      method: request.method,
      headers: { ...request.headers, 'x-forwarded-proto': 'https' },
    }, incoming => {
      response.writeHead(incoming.statusCode, incoming.headers);
      incoming.pipe(response);
    });
    upstream.on('error', () => {
      response.writeHead(502);
      response.end();
    });
    request.pipe(upstream);
  }).listen(listenPort, '0.0.0.0');
}
