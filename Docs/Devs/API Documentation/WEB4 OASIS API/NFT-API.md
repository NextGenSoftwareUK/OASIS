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

## Who may mint

Minting is paid for by this node's own key. It is open to a **Wizard**, or to an avatar with an **active paid plan** (Bronze, Silver, Gold or Enterprise, status `active`, period not ended, including a plan an administrator granted). Free, trial, cancelled, expired and late-payment (`past_due`) plans do not count. The plan is read from the server's subscription records for the signed-in avatar.

- **Monthly limits.** A paid plan mints up to its monthly number of normal and compressed NFTs (Bronze 2/50, Silver 7/250, Gold 22/1,000, Enterprise by contract); Wizards are not limited. Going over is refused with HTTP 403 and code `MINT_LIMIT_REACHED`.
- **Paid orders are always delivered.** An OLAND order whose payment the server has verified is minted by the server as its own work, whatever the buyer's plan, the chain or any switch above, up to `OASIS.NFT.MaximumNumberToMint`. No request field can ask for this. A quote never takes more parcels than that maximum.
- **Your own machine.** The STAR CLI and desktop apps mint with the user's own accounts, so the chain list and storage list do not apply to them. A hosted node can never run in that mode.
- **Retries.** A repeat of an unfinished or partly failed request with the same `Idempotency-Key` holds everything it may still mint again, under the monthly limit, and is refused if the key is reused for a different request.
- **When a mint fails.** If nothing was sent to the chain, including when the node refuses the transaction before sending it (for example the server wallet is out of SOL), the slot is given back at once. If the server cannot tell whether the mint happened, the slot stays counted until the month ends and the answer says so.
- **One place counts.** Plan mints are made by WEB4. A host that does not count monthly limits refuses them; the WEB6 mint tools send a non-Wizard's mint to WEB4 with the caller's token.
- **Per-request maximum.** A paid plan creates at most `OASIS.NFT.PaidPlanMaximumNumberToMint` NFTs (default 10) in one mint or remint; `OASIS.NFT.MaximumNumberToMint` (default 1024) applies to every request. More is refused before any provider is called (HTTP 400, `errorCode` `NFT_MINT_QUANTITY_OUT_OF_RANGE`).
- It applies to `mint-nft`, `mint-and-place-geo-nft`, `mint-on-chain-collection-nft`, `remint-nft`, `set-collection-size`, `POST /api/solana/mint`, the matching GraphQL and gRPC operations and the WEB6 MCP mint tools.
- Refusal: "NFT minting requires an active subscription. Please upgrade to a paid plan to use this feature." (HTTP 403). If the plan cannot be read: "We couldn't check your plan, so nothing was minted. Please try again." (HTTP 503). Both bodies are an `OASISResult` with `isError: true` and that `message`, and both are sent before any provider is called, so neither means a mint with an unknown result. GraphQL and gRPC return their own refusal errors with the same text.
- A paid plan mints on Solana only. Another chain is refused before any provider is called: "Paid plans mint on Solana, not <chain>. Please choose Solana." (HTTP 403, `errorCode` `NFT_MINT_CHAIN_NOT_ON_PLAN`). The chains are set in `OASIS.NFT.PaidPlanMintChains` (default `["SolanaOASIS"]`). Wizards may use any chain.
- A paid plan cannot have the NFT's data saved to a chain (`StoreNFTMetaDataOnChain`, or a chain as `OffChainProvider` or `GeoNFTMetaDataProvider`): HTTP 403, `errorCode` `NFT_MINT_STORAGE_NOT_ON_PLAN`, before anything is minted. The stores it may use are set in `OASIS.NFT.PaidPlanMintStorageProviders`.
- A paid plan mints only as itself (`MintedByAvatarId` may not name another avatar), may only remint its own NFTs, and may only mint into or resize a collection it minted through `mint-on-chain-collection-nft`.
- Sending, bridge orders and burning with the node's key stay Wizard only.

## Core Endpoints

- **Load Web4 NFT by ID**
  - `GET /api/nft/load-nft-by-id/{id}`
  - `GET /api/nft/load-nft-by-id/{id}/{providerType}/{setGlobally}`
  - `GET /api/nft/load-geo-nft-by-id/{id}` — loads the typed WEB4 GeoNFT placement contract, including location and spawn rules
  - `GET /api/nft/load-geo-nft-by-id/{id}/{providerType}/{setGlobally}`

- **Update a GeoNFT placement**
  - `PUT /api/nft/geo-nft/{id}` — the placement's creator only
  - Body: `UpdateWeb4GeoNFTRequest`; every field is optional. `Lat` and `Long` are degrees, decimals kept (whole numbers are accepted), within -90 to 90 and -180 to 180.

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
  - Wizard avatars only.
  - Body: `NFTWalletTransactionRequest`
  - Calls `NFTManager.SendNFTAsync(avatarId, ISendWeb4NFTRequest)`

- **Mint Web4 NFT**
  - `POST /api/nft/mint-nft`
  - **Mint rule** (see "Who may mint").
  - Body: `MintNFTTransactionRequest`
  - Calls `NFTManager.MintNftAsync(IMintWeb4NFTRequest, ...)`
  - Optional fields include `Tags`, `RoyaltyPercentage`, `JSONMetaData`, `IsForSale`, `SaleStartDate`, `SaleEndDate` and `IdempotencyKey`. `mint-and-place-geo-nft` takes the same fields plus the placement: `Lat` and `Long` in degrees, decimals kept.
  - A Wizard may name another avatar in `MintedByAvatarId`, on this route and on `mint-and-place-geo-nft` (which then also places it for that avatar).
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
  - **Mint rule** (see "Who may mint").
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
  - **Mint rule** (see "Who may mint").
  - To publish an NFT you already own, use `place-geo-nft`.
  - Body: `MintAndPlaceGeoSpatialNFTRequest`

---

## Collections & Search

- **Mint into an on-chain collection**
  - `POST /api/nft/mint-on-chain-collection-nft`
  - **Mint rule** (see "Who may mint").

- **Create Web4 NFT Collection**
  - `POST /api/nft/create-web4-nft-collection`
  - Body: `ICreateWeb4NFTCollectionRequest`

- **Set Collection Size** *(Solana/Metaplex on-chain)*
  - `POST /api/nft/set-collection-size`
  - **Mint rule** (see "Who may mint").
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

## Monthly allowance and Founders

`GET /api/subscription/mint-allowance` (signed in) returns `Result.Unlimited` (Wizards) or `Result.Normal` and `Result.Compressed`, each with the month's `Used`, `Reserved`, `Left` and `ResetsUtc`. GraphQL `myMintAllowance`, gRPC `SubscriptionService.GetMyMintAllowance`.

The Founders endpoints answer 503 until Founders allowances are switched on.

| Endpoint | Who | Body | Answers |
|---|---|---|---|
| `POST /api/founders/wallet-challenge` | signed in | none | the message to sign (valid 5 minutes, once) |
| `POST /api/founders/wallet-proof` | signed in | `{ "address", "signature" }` (base64 signature of the message) | `true`, or 400 |
| `POST /api/founders/claim` | signed in | `{ "mintAddress" }` | the tier, or 403 |
| `POST /api/founders/sales` | the Founders shop, header `X-OASIS-Shop-Key` | `{ "orderId", "mintAddress", "tier": "genesis\|core\|supporter", "network": "mainnet\|devnet" }` | 200; 400 wrong sale, or the tier is full (20 Genesis, 50 Core Builder, 100 Early Supporter per network); 401; 503 try again |
