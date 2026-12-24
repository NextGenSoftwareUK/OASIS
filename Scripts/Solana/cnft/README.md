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
id, and SPL token tools do not see it. This version does not transfer or burn compressed NFTs.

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

`node generate-fixtures.mjs <file>` writes the byte-for-byte fixtures of the C# tests from the official SDK
(`Providers/Blockchain/TestProjects/...SOLANAOASIS.UnitTests/Fixtures/bubblegum-v2.json`).
