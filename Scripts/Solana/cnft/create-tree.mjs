// Operator script: creates a Bubblegum v2 Merkle tree (depth 18, buffer 64, canopy 10: 262,144 compressed NFTs) and,
// unless --collection is given, the MPL-Core collection they belong to. Run by a person only; nothing calls it.
//
//   node create-tree.mjs --rpc <url> --keypair <solana keypair .json> [--collection <address>] [--name <name> --uri <url>] [--confirm]
//
// The keypair is the OASIS SOLANAOASIS wallet: it pays, and becomes tree creator and collection authority.
// Without --confirm it only reads the rent from the RPC and says what it would cost. It prints the DNA values to set.
import { readFileSync } from 'node:fs';
import { parseArgs } from 'node:util';
import { generateSigner, keypairIdentity, publicKey } from '@metaplex-foundation/umi';
import { createUmi } from '@metaplex-foundation/umi-bundle-defaults';
import { mplBubblegum, createTreeV2 } from '@metaplex-foundation/mpl-bubblegum';
import { mplCore, createCollection } from '@metaplex-foundation/mpl-core';
import { getMerkleTreeSize } from '@metaplex-foundation/spl-account-compression';

const { values: args } = parseArgs({ options: {
  rpc: { type: 'string' }, keypair: { type: 'string' }, collection: { type: 'string' },
  name: { type: 'string', default: 'OASIS' }, uri: { type: 'string', default: 'https://oasisomniverse.one' },
  confirm: { type: 'boolean', default: false },
  depth: { type: 'string', default: '18' }, buffer: { type: 'string', default: '64' }, canopy: { type: 'string', default: '10' },
} });
if (!args.rpc || !args.keypair) throw new Error('--rpc and --keypair are required.');

const umi = createUmi(args.rpc, 'finalized').use(mplBubblegum()).use(mplCore());
const payer = umi.eddsa.createKeypairFromSecretKey(Uint8Array.from(JSON.parse(readFileSync(args.keypair, 'utf8'))));
umi.use(keypairIdentity(payer));

const [maxDepth, maxBufferSize, canopyDepth] = [Number(args.depth), Number(args.buffer), Number(args.canopy)];
const size = getMerkleTreeSize(maxDepth, maxBufferSize, canopyDepth);
const rent = await umi.rpc.getRent(size);
console.log(`Tree account: ${size} bytes, rent ${Number(rent.basisPoints) / 1e9} SOL. Payer ${payer.publicKey}.`);
if (!args.confirm) {
  console.log('Nothing was sent. Add --confirm to create it.');
  process.exit(0);
}

let collection = args.collection && publicKey(args.collection);
if (!collection) {
  const signer = generateSigner(umi);
  await createCollection(umi, { collection: signer, name: args.name, uri: args.uri, plugins: [{ type: 'BubblegumV2' }] })
    .sendAndConfirm(umi);
  collection = signer.publicKey;
}
const tree = generateSigner(umi);
await (await createTreeV2(umi, { merkleTree: tree, maxDepth, maxBufferSize, canopyDepth })).sendAndConfirm(umi);

console.log(JSON.stringify({ MerkleTree: tree.publicKey, CoreCollection: collection }));
console.log('Set these in OASIS:StorageProviders:SOLANAOASIS in the DNA (NextMerkleTree for a follow-on tree).');
