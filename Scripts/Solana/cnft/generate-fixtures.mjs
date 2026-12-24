// Writes the byte-for-byte fixtures the C# unit tests compare against, from the official Metaplex SDK.
// Usage: npm install && node generate-fixtures.mjs <output.json>. Needs no network and no funds.
import { writeFileSync } from 'node:fs';
import { createNoopSigner, createSignerFromKeypair, publicKey, signerIdentity, some, none } from '@metaplex-foundation/umi';
import { createUmi } from '@metaplex-foundation/umi-bundle-defaults';
import { mplBubblegum, mintV2, findTreeConfigPda, findLeafAssetIdPda, getTreeConfigAccountDataSerializer, getLeafSchemaSerializer } from '@metaplex-foundation/mpl-bubblegum';
import { setComputeUnitLimit, setComputeUnitPrice } from '@metaplex-foundation/mpl-toolbox';
import { getMerkleTreeSize } from '@metaplex-foundation/spl-account-compression';

const umi = createUmi('http://127.0.0.1:8899').use(mplBubblegum());
const signer = (seed) => createSignerFromKeypair(umi, umi.eddsa.createKeypairFromSeed(new Uint8Array(32).fill(seed)));
const payer = signer(1);
umi.use(signerIdentity(payer));
const merkleTree = signer(2).publicKey;
const collection = signer(3).publicKey;
const recipient = signer(4).publicKey;
const creator = payer.publicKey;
const hex = (bytes) => Buffer.from(bytes).toString('hex');

const mint = (name, args) => {
  const ix = mintV2(umi, {
    merkleTree, leafOwner: recipient, coreCollection: collection,
    collectionAuthority: createNoopSigner(payer.publicKey),
    metadata: {
      name: args.name, symbol: args.symbol, uri: args.uri, sellerFeeBasisPoints: args.fee, isMutable: args.mutable,
      collection: some(collection), creators: [{ address: creator, verified: true, share: 100 }],
    },
  }).getInstructions()[0];
  return { name, args, data: hex(ix.data), programId: ix.programId, accounts: ix.keys.map((k) => ({ pubkey: k.pubkey, signer: k.isSigner, writable: k.isWritable })) };
};

const leafId = findLeafAssetIdPda(umi, { merkleTree, leafIndex: 7n })[0];
const leafEvent = getLeafSchemaSerializer().serialize({
  __kind: 'V2', id: leafId, owner: recipient, delegate: recipient, nonce: 7n,
  dataHash: new Uint8Array(32), creatorHash: new Uint8Array(32), collectionHash: new Uint8Array(32), assetDataHash: new Uint8Array(32), flags: 0,
});
const treeConfig = getTreeConfigAccountDataSerializer().serialize({
  treeCreator: payer.publicKey, treeDelegate: payer.publicKey, totalMintCapacity: 262144n, numMinted: 235930n, isPublic: false, isDecompressible: 1, version: 1,
});

writeFileSync(process.argv[2], JSON.stringify({
  keys: { payer: payer.publicKey, merkleTree, collection, recipient, creator },
  treeConfigPda: findTreeConfigPda(umi, { merkleTree })[0],
  mints: [
    mint('mutable', { name: 'OASIS NFT', symbol: 'OASISNFT', uri: 'https://example.invalid/n.json', fee: 500, mutable: true }),
    mint('immutable-unicode', { name: 'Ünïcode 🌍', symbol: '', uri: 'https://example.invalid/' + 'a'.repeat(100), fee: 0, mutable: false }),
  ],
  leaf: { nonce: 7, assetId: leafId, schema: hex(leafEvent) },
  treeConfigAccount: hex(treeConfig),
  computeBudget: {
    limit: hex(setComputeUnitLimit(umi, { units: 200000 }).getInstructions()[0].data),
    price: hex(setComputeUnitPrice(umi, { microLamports: 10000 }).getInstructions()[0].data),
  },
  treeAccountSize: getMerkleTreeSize(18, 64, 10),
}, null, 2) + '\n');
