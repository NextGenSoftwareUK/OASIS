import assert from "node:assert/strict";
import { spawn } from "node:child_process";
import { once } from "node:events";
import { join } from "node:path";
import { Worker } from "near-workspaces";

assert.equal(process.env.GITHUB_ACTIONS, "true");
const root = process.env.OASIS_TRACK4_NEAR_REPO;
const fixture = process.env.OASIS_TRACK4_NEAR_FIXTURE;
assert.ok(root && fixture);
const port = 18830;
const endpoint = "http://127.0.0.1:" + port;
const worker = await Worker.init({ network: "sandbox", port, rpcAddr: endpoint });
try {
  const owner = worker.rootAccount;
  const contract = await owner.devDeploy("build/oasis_storage.wasm");
  await owner.call(contract, "init", { owner_id: owner.accountId });
  const first = await owner.callRaw(contract, "put", { key: "track4/alpha", value: "original-alpha" });
  const second = await owner.callRaw(contract, "put", { key: "track4/omega", value: "original-omega" });
  assert.ok(first.succeeded && second.succeeded);
  const hashes = [first.result.transaction.hash, second.result.transaction.hash];
  assert.equal(new Set(hashes).size, 2);
  assert.ok(hashes.every(hash => /^[1-9A-HJ-NP-Za-km-z]{32,44}$/.test(hash)));
  const rpc = await fetch(endpoint + "/status", { signal: AbortSignal.timeout(5000) });
  assert.ok(rpc.ok);
  const state = await rpc.json();
  assert.ok(state.chain_id && !["mainnet", "testnet"].includes(state.chain_id));
  const project = "Providers/Blockchain/TestProjects/NextGenSoftware.OASIS.API.Providers.NEAROASIS.IntegrationTests";
  const child = spawn("dotnet", [
    "test", project, "--filter", "FullyQualifiedName~NearNativeDataTests",
    "--artifacts-path", join(fixture, "dotnet"), "/p:NearDirectProviderOnly=true",
    "/m:2", "/nr:false", "/p:UseSharedCompilation=false",
  ], {
    cwd: root,
    stdio: "inherit",
    env: {
      ...process.env, OASIS_TRACK4_NEAR_RPC: endpoint,
      OASIS_TRACK4_NEAR_CHAIN: state.chain_id, OASIS_TRACK4_NEAR_SIGNER: owner.accountId,
      OASIS_TRACK4_NEAR_RECEIVER: contract.accountId, OASIS_TRACK4_NEAR_TXIDS: hashes.join(","),
    },
  });
  const [code] = await once(child, "exit");
  assert.equal(code, 0);
} finally {
  await worker.tearDown();
}
