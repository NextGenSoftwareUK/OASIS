# Compressed NFTs (Solana, Bubblegum v2)

SOLANAOASIS mints compressed NFTs into a Merkle tree and an MPL-Core collection named in the DNA
(`OASIS:StorageProviders:SOLANAOASIS`):

| Key | Meaning |
|---|---|
| `MerkleTree` | Tree new compressed NFTs go into. Empty means compression is not set up and Solana mints stay normal. |
| `NextMerkleTree` | Used once `MerkleTree` is full. |
| `CoreCollection` | MPL-Core collection with the BubblegumV2 plugin. |
| `DasRpcUrl` | RPC with the Metaplex DAS API, used to read a compressed NFT from the chain. May hold an API key. |
| `PriorityFeeMicroLamports` | Priority fee per compute unit of a mint. Default 10000; 0 adds none. |

Once `MerkleTree` is set, a Solana mint is compressed unless the request says `compressed: false` or names another
collection. **Anything that must stay a normal NFT (the Founders sale) must send `compressed: false` before the tree
is set.** A failed compressed mint returns an error; it is never retried as a normal mint.

A compressed NFT has no mint or token account. Wallets show it only if they read the DAS API, its address is an asset
id, and SPL token tools do not see it.

## Transfer and burn

The ordinary send and burn requests work with the asset id in place of the mint address; `DasRpcUrl` must be set.
Only the leaf owner can sign, as with a token NFT. The owner is read before every send. A stale proof is fetched again,
at most 5 attempts. An unconfirmed transaction returns `SOLANA_COMPRESSED_TRANSACTION_UNCONFIRMED` and nothing else is
sent: check the owner before retrying. No journal is kept for these two, because a leaf can only leave an owner once.
Compressed delegates are not supported.

## Create a tree (a person, never automatically)

```
npm install
node create-tree.mjs --rpc <url> --keypair <oasis wallet keypair.json>            # shows the rent, sends nothing
node create-tree.mjs --rpc <url> --keypair <oasis wallet keypair.json> --confirm  # creates collection and tree
```

From 90% full every mint returns a warning. Create the next tree with `--collection <CoreCollection>` and set it as
`NextMerkleTree`.

## Mint retries

The signed transaction is stored (a `nftMintAttempt` system holon) before it is sent. Send the same `idempotencyKey`
again to finish an unconfirmed mint: it is re-read or re-sent, and signed again only once the first can no longer land.
An error with code `SOLANA_COMPRESSED_MINT_UNCONFIRMED` means the outcome is unknown.

## Fixtures

`local-das.mjs` answers `getAsset` and `getAssetProof` for one tree on a local validator, for CI and the harness only;
it is not evidence that any hosted DAS service behaves the same.

`node generate-fixtures.mjs <file>` writes the byte-for-byte fixtures of the C# tests from the official SDK
(`Providers/Blockchain/TestProjects/...SOLANAOASIS.UnitTests/Fixtures/bubblegum-v2.json`).
