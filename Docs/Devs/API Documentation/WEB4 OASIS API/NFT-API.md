# NFT API

## 📋 **Table of Contents**

- [Overview](#overview)
- [Core Endpoints](#core-endpoints)
- [GeoNFT Endpoints](#geonft-endpoints)
- [Collections & Search](#collections--search)
- [Provider Utilities](#provider-utilities)

## Overview

The NFT API provides comprehensive NFT management services for the OASIS ecosystem. It handles NFT creation, minting, trading, and analytics with support for multiple standards, real-time updates, and advanced security features.
The WEB4 NFT API is backed by `NftController` and `NFTManager`.  
It works with **Web3 NFTs**, **Web4 NFTs**, and **GeoSpatial NFTs**, and supports both on-chain and off-chain metadata.

All endpoints live under:

```http
Base: /api/nft
```

All responses are wrapped in `OASISResult<T>`.

A `{providerType}/{setGlobally}` variant runs on the provider it names. If that provider cannot be activated the request
stops with an `OASISResult` error ("The requested provider could not be activated, so nothing was done.") and never runs
on another provider.

### Who may mint, collect, import and change collections

These rules live in `NFTManager`, so REST, gRPC, GraphQL, MCP and the STAR CLI all apply them.

| Operation | Rule | Refusal |
|---|---|---|
| Mint, mint-and-place geo-NFT, on-chain collection mint, remint, remint geo-NFT | Only a Wizard can mint (minting spends the node's on-chain fees). An OLAND order paid for through checkout mints as the order's fulfilment. One request creates at most `OASIS.NFT.MaximumNumberToMint` NFTs (default 1024), counting every Web3 entry and its `NumberToMint`. | `NFT_MINT_REQUIRES_WIZARD` (403); `NFT_MINT_QUANTITY_OUT_OF_RANGE` (400) |
| Remint | The stored record must be a Web4 NFT the caller may change; any other id answers not found. The reminted record is minted by the caller. | as above, or not found |
| Mint into a collection (`CollectionPublicKey` or a Web3 entry's collection) | The collection must have been minted by the caller as OASIS records it, unless the caller is a Wizard. | `NFT_COLLECTION_OWNER_REQUIRED` (403) |
| Set collection size | Same collection-owner rule. | `NFT_COLLECTION_OWNER_REQUIRED` (403) |
| Create Web4 NFT / GeoNFT collection | The creator is the signed-in avatar; naming another avatar in `CreatedBy` needs a Wizard. | `NFT_COLLECTION_CREATOR_REQUIRED` (403) |
| Collect NFT / GeoNFT | The collector is always the signed-in avatar (any `CollectedByAvatarId` in the body is replaced). `Quantity` must be 1 to 1000. | `NFT_COLLECT_FORBIDDEN` (403); `NFT_COLLECT_QUANTITY_OUT_OF_RANGE` (400) |
| Import Web3 NFT, import Web4 NFT / GeoNFT | Only for the importer's own avatar (a Wizard may import for another). The import is always a new record with a new id, owned, minted and imported by the importer; an `Id` or owner fields in the body are not kept, so an import never changes a stored record. | `NFT_IMPORT_FORBIDDEN` (403) |

---

## Core Endpoints

- **Load Web4 NFT by ID**
  - `GET /api/nft/load-nft-by-id/{id}`
  - `GET /api/nft/load-nft-by-id/{id}/{providerType}/{setGlobally}`
  - `GET /api/nft/load-geo-nft-by-id/{id}` — loads the typed WEB4 GeoNFT placement contract, including location and spawn rules
  - `GET /api/nft/load-geo-nft-by-id/{id}/{providerType}/{setGlobally}`

- **Load Web4 NFT by On-Chain Hash**
  - `GET /api/nft/load-nft-by-hash/{hash}`
  - `GET /api/nft/load-nft-by-hash/{hash}/{providerType}/{setGlobally}`

- **Load All Web4 NFTs For Avatar**
  - `GET /api/nft/load-all-nfts-for_avatar/{avatarId}`
  - `GET /api/nft/load-all-nfts-for_avatar/{avatarId}/{providerType}/{setGlobally}`

- **Load All Web4 NFTs For Mint Wallet Address**
  - `GET /api/nft/load-all-nfts-for-mint-wallet-address/{mintWalletAddress}`
  - `GET /api/nft/load-all-nfts-for-mint-wallet-address/{mintWalletAddress}/{providerType}/{setGlobally}`

- **Load All Web4 NFTs (Admin)**
  - `GET /api/nft/load-all-nfts`
  - `GET /api/nft/load-all-nfts/{providerType}/{setGlobally}` (requires `AvatarType.Wizard`)

- **Send NFT**
  - `POST /api/nft/send-nft`
  - Body: `NFTWalletTransactionRequest`
  - Calls `NFTManager.SendNFTAsync(avatarId, ISendWeb4NFTRequest)`

- **Mint Web4 NFT**
  - `POST /api/nft/mint-nft`
  - Body: `MintNFTTransactionRequest`
  - Calls `NFTManager.MintNftAsync(IMintWeb4NFTRequest, ...)`
  - **Recipient rule** (web4, geo and collection mints all use it):
    - `SendToAvatarAfterMintingId`, `SendToAvatarAfterMintingUsername` and `SendToAvatarAfterMintingEmail` must name the same avatar.
    - With a recipient avatar and an explicit `SendToAddressAfterMinting`, the address must be **any wallet linked to that avatar for the mint's `OnChainProvider`** (it does not have to be the default wallet). It is compared exactly (case-sensitive, not trimmed), and an address linked only to another avatar does not count. Link it first with `POST /api/keys/link-provider-wallet-address-to-avatar-by-id|username|email`. An address that is not linked, including for an avatar with no wallets, is refused.
    - With a recipient avatar and no address, the avatar's default wallet for the provider is used. If it has none, or more than one, the mint is refused ("Avatar ... has no default wallet for provider ..."). Linking an address never makes it the default, so an avatar whose only wallet for the provider was linked by address has no default: mint to it by naming the linked address.
    - Every refusal is an `OASISResult` error (`isError: true` with a message such as "The recipient address ... is not linked to avatar ..."), never an exception, and nothing is sent to the chain.
    - `SendToAddressAfterMinting` without any recipient avatar is used as given.
    - The rule is checked once, in `NFTManager`, before any provider is called, and the manager then sets `SendToAddressAfterMinting`. Providers mint to that address; a provider reached with a recipient avatar but no address refuses the mint with an `OASISResult` error and never falls back to the minter's wallet.

  - **Compressed NFTs (Solana)**: `Compressed` (`true`, `false` or omitted). Omitted means compressed for a `SolanaOASIS` mint once the node's DNA names a Merkle tree (`Scripts/Solana/cnft/README.md`), unless `CollectionPublicKey` names another collection; otherwise normal. A compressed NFT is minted straight to the recipient, its `NFTTokenAddress` is the asset id, and it is not a token account: wallets need the DAS API to show it, and the send and burn requests take that asset id (the owner signs, the node needs `DasRpcUrl`; `SOLANA_COMPRESSED_TRANSACTION_UNCONFIRMED` means unknown, so check the owner before retrying). A failed compressed mint is an error, never a normal mint instead. A compressed mint needs a recipient: a missing or invalid address is refused before anything is sent. To retry an unconfirmed mint safely, send it again with the same `IdempotencyKey`; it then never mints twice. Without a key every request is a new mint, so check the recipient before sending again. The same key protects a normal (uncompressed) Solana mint too: a retry checks the chain for the first signed transaction and signs a new one only if that failed or expired without landing. Error code `SOLANA_COMPRESSED_MINT_UNCONFIRMED` means the outcome is unknown.

- **Remint NFT**
  - `POST /api/nft/remint-nft`
  - Body: `RemintWeb4NFTRequest`
  - Calls `NFTManager.RemintNftAsync(IRemintWeb4NFTRequest, ...)`. Wizard only (see the rules above).

- **Collect NFT**
  - `POST /api/nft/collect-nft` and `POST /api/nft/collect-nft/{providerType}/{setGlobally}`
  - `POST /api/nft/collect-geo-nft` and `POST /api/nft/collect-geo-nft/{providerType}/{setGlobally}`
  - Body: `CollectGeoNFTRequest` (`GeoNFTId`, `Quantity` 1 to 1000). The collector is the signed-in avatar.

- **Import Web3 NFT → Web4**
  - `POST /api/nft/import-web3-nft`
  - Body: `IImportWeb3NFTRequest`
  - Calls `NFTManager.ImportWeb3NFTAsync`. The new record is owned by the importer.

- **Import Web4 NFT (object or the content of an NFT JSON file)**
  - `POST /api/nft/import-web4-nft/{importedByAvatarId}`
  - Body: `IWeb4NFT`, for example the content of a JSON file saved from an export. Optional `providerType` query param.
    Only the importing avatar itself (or a Wizard) may import for `importedByAvatarId`. The import is a new record with
    a new id, owned by the importer.
  - The former `import-web4-nft-from-file/{importedByAvatarId}` and `export-web4-nft-to-file/{oasisNFTId}` routes were
    removed: this route takes the same body, and `GET /api/nft/load-nft-by-id/{id}` returns an NFT as JSON to save. The
    STAR CLI still imports from and exports to local files through `NFTManager`.

- **Export Web4 NFT object**
  - `POST /api/nft/export-web4-nft`
  - Body: `IWeb4NFT`. The NFT is returned in the response; the server writes no file.

- **Load Web3 NFT by ID**
  - `GET /api/nft/load-web3-nft-by-id/{id}`
  - Optional `providerType` route param

- **Load Web3 NFT by On-Chain Hash**
  - `GET /api/nft/load-web3-nft-by-hash/{onChainNftHash}`
  - Optional `providerType` route param

- **Load All Web3 NFTs For Avatar**
  - `GET /api/nft/load-all-web3-nfts-for-avatar/{avatarId}`
  - Optional: `parentWeb4NFTId`, `providerType`

- **Load All Web3 NFTs For Mint Address**
  - `GET /api/nft/load-all-web3-nfts-for-mint-address/{mintWalletAddress}`
  - Optional: `parentWeb4NFTId`, `providerType`

- **Load All Web3 NFTs (Admin)**
  - `GET /api/nft/load-all-web3-nfts`

---

## GeoNFT Endpoints

- **Load All GeoNFTs For Avatar**
  - `GET /api/nft/load-all-geo-nfts-for-avatar/{avatarId}`
  - `GET /api/nft/load-all-geo-nfts-for-avatar/{avatarId}/{providerType}/{setGlobally}`

- **Load All GeoNFTs For Mint Wallet Address**
  - `GET /api/nft/load-all-geo-nfts-for-mint-wallet-address/{mintWalletAddress}`
  - `GET /api/nft/load-all-geo-nfts-for-mint-wallet-address/{mintWalletAddress}/{providerType}/{setGlobally}`

- **Load All GeoNFTs (Admin)**
  - `GET /api/nft/load-all-geo-nfts`
  - `GET /api/nft/load-all-geo-nfts/{providerType}/{setGlobally}`

- **Place an existing Web4 NFT as GeoNFT**
  - `POST /api/nft/place-geo-nft`
  - Body: `PlaceGeoSpatialNFTRequest`

- **Mint & Place GeoNFT in one step**
  - `POST /api/nft/mint-and-place-geo-nft`
  - Body: `MintAndPlaceGeoSpatialNFTRequest`

---

## Collections & Search

- **Create Web4 NFT Collection**
  - `POST /api/nft/create-web4-nft-collection`
  - Body: `ICreateWeb4NFTCollectionRequest`

- **Create Collection NFT** *(Solana/Metaplex on-chain)*
  - `POST /api/nft/create-collection-nft`
  - Auth: required
  - Body:
    ```json
    {
      "title": "My Collection",
      "symbol": "MYCOL",
      "metadataUri": "https://arweave.net/your-collection-metadata.json",
      "initialSize": 0,
      "onChainProvider": "SolanaOASIS"
    }
    ```
  - Returns: `OASISResult<IWeb3NFTTransactionResponse>` — `Web3NFT.NFTTokenAddress` = collection mint address; `VerifyCollectionTransactionHash` = SetCollectionSize tx hash
  - **Why:** Mints a Metaplex collection parent NFT with `collectionDetails` set. Required for the Helius DAS API (used by Phantom on mainnet) to group child NFTs under the Collections tab.

- **Set Collection Size** *(Solana/Metaplex on-chain)*
  - `POST /api/nft/set-collection-size`
  - Auth: required
  - Body:
    ```json
    {
      "collectionMintAddress": "<collection-mint-pubkey>",
      "size": 1,
      "onChainProvider": "SolanaOASIS"
    }
    ```
  - Returns: `OASISResult<string>` — the transaction signature
  - **Why:** Sends Metaplex Token Metadata instruction 33 (`SetCollectionSize`) to add `collectionDetails` to an existing collection NFT that was minted without it. Without this, Helius DAS will not recognise it as a collection parent and Phantom will not show child NFTs under Collections.

- **Search Web4 NFTs**
  - `GET /api/nft/search-web4-nfts/{searchTerm}/{avatarId}`
  - Optional: `searchOnlyForCurrentAvatar`, `providerType`

- **Search GeoNFTs**
  - `GET /api/nft/search-web4-geo-nfts/{searchTerm}/{avatarId}`

- **Search Web4 NFT Collections**
  - `GET /api/nft/search-web4-nft-collections/{searchTerm}/{avatarId}`

---

## Provider Utilities

- **Get NFT Provider from ProviderType**
  - `GET /api/nft/get-nft-provider-from-provider-type/{providerType}`
  - Auth: required.
  - Returns `NFTProviderDescription` (`ProviderType`, `ProviderName`, `ProviderDescription`, `IsProviderActivated`) for
    the registered NFT provider. Nothing is activated, and the provider's configuration is not returned.

> For full DTO definitions, see `NextGenSoftware.OASIS.API.Core.Interfaces.NFT.*` and  
> `NextGenSoftware.OASIS.API.Core.Objects.NFT.*`.


