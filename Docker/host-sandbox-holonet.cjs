/* The HoloNET sandbox service (sandbox/ in the HoloNET repository) as an on-demand sidecar of WEB4. It uses the Holochain conductor WEB4 already
   runs (Services/Cql/HoloOasisDevelopmentConductor.cs), which WEB4 starts first; its apps there are separate and it removes them when it stops.
   It listens on this host only and answers only WEB4, which signs the visitor in (Controllers/HoloNETSandboxController.cs). */
'use strict';
const crypto = require('node:crypto');
const { setTimeout: delay } = require('node:timers/promises');

const ENDPOINT = 'http://127.0.0.1:24600', CONDUCTOR = 'ws://127.0.0.1:65464';

// WEB4 is given the endpoint and token through its environment. The service gets no WEB4 setting or secret.
function serviceConfiguration(environment, { folder = '/opt/holonet-sandbox', probe = fetch, readyMilliseconds = 80000 } = {}) {
  const token = crypto.randomBytes(32).toString('hex');
  environment.OASIS_HOLONET_SANDBOX_URL = ENDPOINT;
  environment.OASIS_HOLONET_SANDBOX_TOKEN = token;
  const env = { ASPNETCORE_URLS: ENDPOINT, SANDBOX_GATEWAY_TOKEN: token, SANDBOX_MODE: 'web4',
    HOLONET_ADMIN_URI: CONDUCTOR, SANDBOX_CONDUCTOR_VERSION: '0.7.1', DOTNET_GCHeapHardLimit: '0x10000000', Logging__LogLevel__Default: 'Warning' };
  for (const key of ['PATH', 'HOME', 'RAILWAY_REPLICA_REGION']) if (environment[key]) env[key] = environment[key];
  return {
    // Lower priority than WEB4, so the demos never take its processor time.
    command: 'nice', args: ['-n', '10', 'dotnet', `${folder}/HoloNET.Sandbox.dll`], cwd: folder, env,
    async check(signal) {
      const deadline = Date.now() + readyMilliseconds;
      while (Date.now() < deadline) {
        signal.throwIfAborted();
        try {
          const response = await probe(ENDPOINT + '/api/sandbox/holonet/status',
            { headers: { 'X-Sandbox-Token': token }, signal: AbortSignal.any([signal, AbortSignal.timeout(5000)]) });
          if (response.ok && (await response.json()).result?.ready === true) return;
        } catch { signal.throwIfAborted(); /* It is not listening yet. */ }
        await delay(200, undefined, { signal });
      }
      throw Error('The HoloNET sandbox did not become ready in time.');
    }
  };
}

module.exports = { serviceConfiguration, ENDPOINT, CONDUCTOR };
