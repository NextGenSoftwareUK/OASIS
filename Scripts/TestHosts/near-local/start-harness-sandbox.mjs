// Starts a NEAR sandbox, deploys the OASIS storage contract and leaves the sandbox running for the provider harness.
// Usage (from this folder, after `npm ci` and `npm run build:contract`): node start-harness-sandbox.mjs <settings file>
// Local sandbox only: the owner key exists only inside this throwaway chain.
import assert from "node:assert/strict";
import { randomBytes } from "node:crypto";
import { writeFile } from "node:fs/promises";
import { Worker } from "near-workspaces";

const settings = process.argv[2];
assert.ok(settings, "Supply the settings file to write.");
const port = 18830;
const endpoint = "http://127.0.0.1:" + port;
const worker = await Worker.init({ network: "sandbox", port, rpcAddr: endpoint });
const stop = async () => { await worker.tearDown(); process.exit(0); };
process.on("SIGTERM", stop);
process.on("SIGINT", stop);

const owner = worker.rootAccount;
const signer = await owner.getKey();
assert.ok(signer);
const contract = await owner.devDeploy("build/oasis_storage.wasm");
await owner.call(contract, "init", { owner_id: owner.accountId });
assert.deepEqual(await contract.view("entries", {}), []);
const status = await (await fetch(endpoint + "/status", { signal: AbortSignal.timeout(5000) })).json();
assert.ok(status.chain_id && !["mainnet", "testnet"].includes(status.chain_id));

const lines = [
  "NEAROASIS_RPCENDPOINT=" + endpoint,
  "NEAROASIS_NETWORKID=" + status.chain_id,
  "NEAROASIS_CHAINID=" + status.chain_id,
  "NEAROASIS_CONTRACTADDRESS=" + contract.accountId,
  "NEAROASIS_ACCOUNTID=" + owner.accountId,
  "NEAROASIS_PRIVATEKEY=" + signer.toString(),
  "OASIS_NEAR_STORAGE_ENCRYPTION_KEY=" + randomBytes(32).toString("base64"),
];
await writeFile(settings, lines.join("\n") + "\n", { mode: 0o600 });
console.log("NEAR sandbox ready with the OASIS storage contract at " + contract.accountId);
await new Promise(() => { }); // keep the sandbox running until the job ends
