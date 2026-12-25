// CI only: a throwaway payer for a local validator. Writes a Solana keypair file and prints its base58 keys.
//   node new-local-payer.mjs <keypair.json>
import { writeFileSync } from 'node:fs';
import { generateSigner } from '@metaplex-foundation/umi';
import { createUmi } from '@metaplex-foundation/umi-bundle-defaults';
import { base58 } from '@metaplex-foundation/umi/serializers';

const payer = generateSigner(createUmi('http://127.0.0.1:8899'));
writeFileSync(process.argv[2], JSON.stringify([...payer.secretKey]));
console.log(`${payer.publicKey} ${base58.deserialize(payer.secretKey)[0]}`);
