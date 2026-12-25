// CI and harness only: getAsset and getAssetProof for ONE tree on a local validator, which has no DAS indexer.
// Everything comes from the tree's own transactions: the compression program's change logs give every tree node and
// Bubblegum's leaf events give owner and hashes. It refuses to answer if a leaf event does not hash to the leaf the
// compression program wrote, so the owner it reports is the owner the chain holds. Not for production.
//
//   node local-das.mjs --rpc http://127.0.0.1:8899 --tree <merkle tree> --port 8897
import { createServer } from 'node:http';
import { parseArgs } from 'node:util';
import { createUmi } from '@metaplex-foundation/umi-bundle-defaults';
import { base58 } from '@metaplex-foundation/umi/serializers';
import { getLeafSchemaSerializer, getMintV2InstructionDataSerializer } from '@metaplex-foundation/mpl-bubblegum';
import { keccak_256 } from '@noble/hashes/sha3';

const { values: args } = parseArgs({ options: { rpc: { type: 'string' }, tree: { type: 'string' }, port: { type: 'string', default: '8897' } } });
if (!args.rpc || !args.tree) throw new Error('--rpc and --tree are required.');
createUmi(args.rpc);

const NOOP = 'mnoopTCrg4p8ry25e4bcWA9XZjbNjMTfgYVGGEdRsf3';
const BUBBLEGUM = 'BGUMAp9Gq7iTEuizy4pqaxsTyUCBK68MDfK752saRPUY';
const MINT_V2 = Buffer.from([120, 121, 23, 146, 173, 110, 199, 205]);
const DEPTH = 18;
const empty = [Buffer.alloc(32)];
const keccak = (...parts) => Buffer.from(keccak_256(Buffer.concat(parts)));
for (let level = 1; level <= DEPTH; level++) empty.push(keccak(empty[level - 1], empty[level - 1]));
const b58 = (bytes) => base58.deserialize(bytes)[0];
const bytesOf = (text) => Buffer.from(base58.serialize(text));
const u64 = (value) => { const b = Buffer.alloc(8); b.writeBigUInt64LE(BigInt(value)); return b; };

async function call(method, params) {
  const response = await fetch(args.rpc, { method: 'POST', headers: { 'content-type': 'application/json' }, body: JSON.stringify({ jsonrpc: '2.0', id: 1, method, params }) });
  const body = await response.json();
  if (body.error) throw new Error(`${method}: ${body.error.message}`);
  return body.result;
}

async function index() {
  const signatures = await call('getSignaturesForAddress', [args.tree, { commitment: 'confirmed', limit: 1000 }]);
  const nodes = new Map();
  const assets = new Map();
  for (const { signature, err } of signatures.reverse()) {
    if (err) continue;
    const tx = await call('getTransaction', [signature, { commitment: 'confirmed', encoding: 'json', maxSupportedTransactionVersion: 0 }]);
    if (!tx) throw new Error(`Transaction ${signature} is not readable yet.`);
    const keys = tx.transaction.message.accountKeys;
    const inner = tx.meta.innerInstructions.flatMap((group) => group.instructions);
    const mints = tx.transaction.message.instructions
      .filter((ix) => keys[ix.programIdIndex] === BUBBLEGUM && bytesOf(ix.data).subarray(0, 8).equals(MINT_V2))
      .map((ix) => ({ metadata: getMintV2InstructionDataSerializer().deserialize(new Uint8Array(bytesOf(ix.data)))[0].metadata, collection: keys[ix.accounts[7]] }));
    const events = [];
    for (const ix of inner.filter((i) => keys[i.programIdIndex] === NOOP)) {
      const data = bytesOf(ix.data);
      if (data[0] === 0 && b58(data.subarray(2, 34)) === args.tree) {
        for (let i = 0, offset = 38; i < data.readUInt32LE(34); i++, offset += 36)
          nodes.set(data.readUInt32LE(offset + 32), Buffer.from(data.subarray(offset, offset + 32)));
      } else if (data[0] === 1 && data[6] === 1) {
        events.push(getLeafSchemaSerializer().deserialize(new Uint8Array(data.subarray(8)))[0]);
      }
    }
    for (const leaf of events) {
      const written = nodes.get(2 ** DEPTH + Number(leaf.nonce));
      const hashed = keccak(Buffer.from([2]), bytesOf(leaf.id), bytesOf(leaf.owner), bytesOf(leaf.delegate), u64(leaf.nonce),
        Buffer.from(leaf.dataHash), Buffer.from(leaf.creatorHash), Buffer.from(leaf.collectionHash), Buffer.from(leaf.assetDataHash), Buffer.from([leaf.flags]));
      if (!written?.equals(hashed)) throw new Error(`The leaf event of ${leaf.id} does not match the leaf on chain.`);
      assets.set(leaf.id, { ...assets.get(leaf.id), ...mints.shift(), leaf });
    }
  }
  return { nodes, assets };
}

async function answer(method, id) {
  const { nodes, assets } = await index();
  const asset = assets.get(id);
  if (!asset) throw new Error('Asset Not Found');
  const { leaf, metadata, collection } = asset;
  const leafNode = 2 ** DEPTH + Number(leaf.nonce);
  const burnt = nodes.get(leafNode).equals(empty[0]);
  if (method === 'getAssetProof') {
    const proof = [];
    for (let node = leafNode, level = 0; node > 1; node = Math.floor(node / 2), level++) proof.push(b58(nodes.get(node ^ 1) ?? empty[level]));
    return { root: b58(nodes.get(1)), proof, node_index: leafNode, tree_id: args.tree, leaf: b58(nodes.get(leafNode)) };
  }
  if (method !== 'getAsset') throw new Error('Method not found');
  return {
    id, burnt,
    content: { json_uri: metadata.uri, metadata: { name: metadata.name, symbol: metadata.symbol } },
    compression: { compressed: true, tree: args.tree, leaf_id: Number(leaf.nonce), data_hash: b58(leaf.dataHash), creator_hash: b58(leaf.creatorHash), asset_data_hash: b58(leaf.assetDataHash), flags: leaf.flags },
    ownership: { owner: leaf.owner, delegate: leaf.delegate },
    royalty: { basis_points: metadata.sellerFeeBasisPoints },
    grouping: [{ group_key: 'collection', group_value: collection }],
  };
}

createServer((request, response) => {
  let body = '';
  request.on('data', (chunk) => (body += chunk));
  request.on('end', async () => {
    let id = null, reply;
    try {
      const rpc = JSON.parse(body);
      id = rpc.id;
      reply = { result: await answer(rpc.method, rpc.params.id) };
    } catch (error) {
      reply = { error: { code: -32000, message: error.message } };
    }
    response.writeHead(200, { 'content-type': 'application/json' });
    response.end(JSON.stringify({ jsonrpc: '2.0', id, ...reply }));
  });
}).listen(Number(args.port), '127.0.0.1');
