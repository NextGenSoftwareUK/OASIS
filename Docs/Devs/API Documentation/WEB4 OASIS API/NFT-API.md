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

- **Remint NFT**
  - `POST /api/nft/remint-nft`
  - Body: `RemintWeb4NFTRequest`
  - Calls `NFTManager.RemintNftAsync(IRemintWeb4NFTRequest, ...)`

- **Import Web3 NFT → Web4**
  - `POST /api/nft/import-web3-nft`
  - Body: `IImportWeb3NFTRequest`
  - Calls `NFTManager.ImportWeb3NFTAsync`

- **Import Web4 NFT from JSON file**
  - `POST /api/nft/import-web4-nft-from-file/{importedByAvatarId}`
  - Body: the content of the NFT JSON file (`Web4NFT`, as the export routes return it). The server reads no file, so there is no path to send.
  - Optional `providerType` query param. Only the importing avatar itself (or a Wizard) may import for `importedByAvatarId`.

- **Import Web4 NFT object**
  - `POST /api/nft/import-web4-nft/{importedByAvatarId}`
  - Body: `IWeb4NFT`

- **Export Web4 NFT as JSON**
  - `POST /api/nft/export-web4-nft-to-file/{oasisNFTId}`
  - The NFT is returned in the response; the server writes no file. There is no path to send, so save the result on your side.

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
  - Returns `IOASISNFTProvider` for the given `ProviderType`.

> For full DTO definitions, see `NextGenSoftware.OASIS.API.Core.Interfaces.NFT.*` and  
> `NextGenSoftware.OASIS.API.Core.Objects.NFT.*`.


