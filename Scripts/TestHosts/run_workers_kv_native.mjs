import { spawn } from 'node:child_process';
import { readFile } from 'node:fs/promises';
import { resolve } from 'node:path';
import { Miniflare } from 'miniflare';

const fixturePath = process.env.OASIS_TRACK4_KV_FIXTURE;
const repository = process.env.OASIS_TRACK4_KV_REPO;
if (process.env.GITHUB_ACTIONS !== 'true' || !fixturePath || !repository) {
  throw new Error('The Workers KV fixture requires an isolated Actions workspace.');
}

const lock = JSON.parse(await readFile(resolve(fixturePath, 'package-lock.json'), 'utf8'));
const dependency = lock.packages['node_modules/miniflare'];
if (dependency.version !== '4.20260730.0' ||
    dependency.integrity !== 'sha512-1Z9SB9r/o//80UA02Re3QhtcecSHAyAjf5EcKBfQVlQrCg7Miy79hl2PvtkwFLIaJ5rcrOPdDcRr577okwZPsg==') {
  throw new Error('Unexpected official Miniflare package.');
}

const runtime = new Miniflare({
  host: '127.0.0.1',
  port: 0,
  inspectorPort: 0,
  modules: true,
  compatibilityDate: '2026-01-01',
  unsafeLocalExplorer: true,
  kvNamespaces: { FIXTURE: 'oasisfixture' },
  kvPersist: resolve(fixturePath, 'kv'),
  script: 'export default { fetch() { return new Response("Workers KV fixture"); } }',
});
try {
  const origin = await runtime.ready;
  const namespace = await runtime.getKVNamespace('FIXTURE');
  for (let index = 0; index < 66; index++) {
    const number = String(index).padStart(2, '0');
    await namespace.put('app:' + number, 'original-' + number);
  }
  await namespace.put('app:zz%', new Uint8Array([0, 255, 13, 10]).buffer);
  await namespace.put('oasis/private/hidden', 'canonical record');
  const explorer = new URL('/cdn-cgi/explorer/api/', origin);
  const openapi = await fetch(new URL('/cdn-cgi/explorer/api', origin));
  if (!openapi.ok) throw new Error('Official Local Explorer OpenAPI failed.');
  const spec = await openapi.json();
  if (!Object.keys(spec.paths).some(path => path.includes('/storage/kv/namespaces/') && path.endsWith('/keys'))) {
    throw new Error('Official Local Explorer did not advertise Workers KV key listing.');
  }

  const args = [
    'test',
    'Providers/Cloud/TestProjects/NextGenSoftware.OASIS.API.Providers.CloudflareOASIS.IntegrationTests/NextGenSoftware.OASIS.API.Providers.CloudflareOASIS.IntegrationTests.csproj',
    '--filter', 'FullyQualifiedName~CloudflareKvNativeDataTests|FullyQualifiedName~CloudflareNativeCqlTests',
    '--artifacts-path', resolve(fixturePath, 'build'),
    '/m:2', '/nr:false', '/p:UseSharedCompilation=false',
  ];
  const child = spawn('dotnet', args, {
    cwd: repository,
    stdio: 'inherit',
    env: { ...process.env, OASIS_TRACK4_WORKERS_KV: explorer.href },
  });
  const exitCode = await new Promise((resolveExit, reject) => {
    child.once('error', reject);
    child.once('exit', resolveExit);
  });
  if (exitCode !== 0) throw new Error('Workers KV native data integration failed.');
} finally {
  await runtime.dispose();
}
