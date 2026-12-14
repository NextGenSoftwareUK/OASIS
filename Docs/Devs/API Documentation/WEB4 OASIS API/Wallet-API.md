# Wallet API

## 📋 **Table of Contents**

- [Overview](#overview)
- [Send & Transfer](#send--transfer)
- [Avatar Wallet Management](#avatar-wallet-management)
- [Default Wallets](#default-wallets)
- [Import & Lookup](#import--lookup)
- [Analytics & Chains](#analytics--chains)

## Overview

The Wallet API provides comprehensive wallet management services for the OASIS ecosystem. It handles wallet creation, management, transactions, and analytics with support for multiple cryptocurrencies, real-time updates, and advanced security features.
The WEB4 Wallet API is backed by `WalletController` and `WalletManager`.  
It manages **provider wallets** per avatar across multiple chains, and all endpoints use `OASISResult<T>`.

Provider-wallet reads preserve native errors. A failed read does not mean an empty wallet collection, even when the legacy test-data setting is enabled. Null or missing successful results return `WALLET_READ_NO_RESULT`; an exception returns `WALLET_READ_FAILED`. A genuinely successful empty collection remains valid.

All endpoints live under:

```http
Base: /api/wallet
```

---

## Send & Transfer

- **Send Web4 Token**
  - `POST /api/wallet/send_token`
  - Body: `ISendWeb4TokenRequest`
  - Calls `WalletManager.SendTokenAsync(avatarId, request)`

- **Transfer between provider wallets**
  - `POST /api/wallet/transfer`
  - Body: `SendWeb4TokenRequest`
  - Delegates to `WalletManager.SendTokenAsync` for the authenticated avatar; provider capability, authorization and native transaction outcome apply.

### Who signs EVM transactions

On the EVM providers (Ethereum, Arbitrum, Avalanche, Optimism and the shared Web3Core providers) a transaction is signed only with the key of the avatar that makes the request. No provider-wide key signs on a user's behalf.

- **Sends from a default wallet** (by avatar id, username or email) load the sender's own wallet for the provider's own chain, decrypted only for the call, and only when the sender is the signed-in avatar. Another avatar's wallet is refused with `OASIS_PRIVATE_KEY_ACCESS_DENIED`. A wallet linked by address only is refused with `WALLET_ADDRESS_ONLY_CANNOT_SIGN`.
- **Sends given only a from-address** (`SendTransactionAsync(fromAddress, toAddress, amount, memo)`) carry no key, so they are refused with `OWNER_KEY_REQUIRED` before any chain call.
- **Token burns and NFT sends and burns** are signed with the owner's key from the request. The key's address must equal the request's `FromWalletAddress`, and for NFTs also the on-chain `ownerOf(tokenId)`. A missing key gives `OWNER_KEY_REQUIRED`; a burn amount of zero or less is refused. NFT sends carry no ETH value.
- **Token mints, NFT mints and escrow releases** are signed with the caller's own keys. The wallet and NFT managers resolve them for the signed-in avatar and pass them in the request's `SigningPrivateKeys` (`IMintWeb3TokenRequest`, `IMintWeb3NFTRequest`, `IUnlockWeb3TokenRequest`). The property is never serialised, so it cannot be sent in a request body. Minting or unlocking for another avatar is refused with `OASIS_PRIVATE_KEY_ACCESS_DENIED`, and a caller with no signing wallet with `OWNER_KEY_REQUIRED`.
- **Token and NFT lock and unlock** on providers without an escrow contract return `OASIS_ESCROW_CAPABILITY_REQUIRED`; they no longer move funds from a hot wallet.
- **Results report the chain outcome.** A transaction whose receipt status is not 1 (reverted) returns `IsError` with `NATIVE_TRANSACTION_REVERTED`, including bridge withdrawals and deposits.

---

## Avatar Wallet Management

### Create a native provider wallet

`POST /api/wallet/avatar/{avatarId}/create-wallet` takes `CreateWalletRequest`, including `name`, `description`, `walletProviderType`, `generateKeyPair` and `isDefaultWallet`. The avatar must own the target identity or have the existing Wizard authority. The selected provider must be configured and registered for native blockchain key generation. Key generation itself does not require activating chain storage.

With `generateKeyPair=true`, missing, failed or incomplete native keys stop creation before a wallet is saved. Generic keys from another network are never substituted. A created wallet contains the requested provider's actual keys/address; private material follows the existing encrypted storage and owner-read controls.

The shared native key contract returns keys/address, not a recovery mnemonic. New wallets therefore do not receive an unrelated random recovery phrase. An optional phrase is decrypted only when present; existing stored records are not rewritten. Use the supported private-key export/import path where the provider does not supply recoverable seed material.

Billable requests require their operation identity (`Idempotency-Key`) on every verb; current SDK clients supply one per operation. A REST error can omit its null `result`. Check `isError` before using a returned wallet.

All provider wallets are returned as:

```csharp
Dictionary<ProviderType, List<IProviderWallet>>
```

- **Load provider wallets for avatar by ID**
  - `GET /api/wallet/avatar/{id}/wallets/{showOnlyDefault}/{decryptPrivateKeys}`
  - Optional query/route: `providerType`
  - Calls `WalletManager.LoadProviderWalletsForAvatarByIdAsync`

- **Load provider wallets for avatar by username**
  - `GET /api/wallet/avatar/username/{username}/wallets/{showOnlyDefault}/{decryptPrivateKeys}`
  - Calls `WalletManager.LoadProviderWalletsForAvatarByUsernameAsync`

- **Load provider wallets for avatar by email**
  - `GET /api/wallet/avatar/email/{email}/wallets`
  - `GET /api/wallet/avatar/email/{email}/wallets/{showOnlyDefault}/{decryptPrivateKeys}/{providerType}`
  - Calls `WalletManager.LoadProviderWalletsForAvatarByEmailAsync`

- **Save provider wallets for avatar by ID**
  - `POST /api/wallet/avatar/{id}/wallets`
  - Body: `Dictionary<ProviderType, List<IProviderWallet>>`

- **Save provider wallets for avatar by username**
  - `POST /api/wallet/avatar/username/{username}/wallets`

- **Save provider wallets for avatar by email**
  - `POST /api/wallet/avatar/email/{email}/wallets`

---

## Default Wallets

- **Get default wallet (by ID)**
  - `GET /api/wallet/avatar/{id}/default-wallet`
  - Calls `WalletManager.GetAvatarDefaultWalletByIdAsync`

- **Get default wallet (by username)**
  - `GET /api/wallet/avatar/username/{username}/default-wallet/{showOnlyDefault}/{decryptPrivateKeys}`
  - Calls `WalletManager.GetAvatarDefaultWalletByUsernameAsync`

- **Get default wallet (by email)**
  - `GET /api/wallet/avatar/email/{email}/default-wallet`
  - Calls `WalletManager.GetAvatarDefaultWalletByEmailAsync`

- **Set default wallet (by ID)**
  - `POST /api/wallet/avatar/{id}/default-wallet/{walletId}`
  - Calls `WalletManager.SetAvatarDefaultWalletByIdAsync`

- **Set default wallet (by username)**
  - `POST /api/wallet/avatar/username/{username}/default-wallet/{walletId}`

- **Set default wallet (by email)**
  - `POST /api/wallet/avatar/email/{email}/default-wallet/{walletId}`

---

## Import & Lookup

- **Import wallet using private key**
  - By avatar ID:
    - `POST /api/wallet/avatar/{avatarId}/import/private-key`
  - By username:
    - `POST /api/wallet/avatar/username/{username}/import/private-key`
  - By email:
    - `POST /api/wallet/avatar/email/{email}/import/private-key`
  - Parameters: `key`, `providerToImportTo`

- **Import wallet using public key**
  - By avatar ID:
    - `POST /api/wallet/avatar/{avatarId}/import/public-key`
  - By username:
    - `POST /api/wallet/avatar/username/{username}/import/public-key`
  - By email:
    - `POST /api/wallet/avatar/email/{email}/import/public-key`
  - Parameters: `key`, `walletAddress`, `providerToImportTo`

- **Lookup wallet by public key**
  - `GET /api/wallet/find-wallet?providerKey={key}&providerType={providerType}`
  - Calls `WalletManager.GetWalletThatPublicKeyBelongsTo`

---

## Analytics & Chains

These endpoints use the supported native wallet capabilities and configured price sources. Unavailable networks, unsupported operations and unavailable prices return explicit errors; a successful empty wallet catalogue does not certify populated chain analytics.

- **Portfolio value for avatar**
  - `GET /api/wallet/avatar/{avatarId}/portfolio/value`

- **Wallets by chain**
  - `GET /api/wallet/avatar/{avatarId}/wallets/chain/{chain}`

- **Wallet analytics**
  - `GET /api/wallet/avatar/{avatarId}/wallet/{walletId}/analytics`

- **Supported chains**
  - `GET /api/wallet/supported-chains`

- **Tokens in a wallet**
  - `GET /api/wallet/avatar/{avatarId}/wallet/{walletId}/tokens`

---

## Wallet Creation & Update

These map directly to the `CreateWalletForAvatar*` and `UpdateWalletForAvatar*` methods in `WalletManager`:

- **Create wallet for avatar by ID**
  - `POST /api/wallet/avatar/{avatarId}/create-wallet`
  - Body: `CreateWalletRequest`

- **Create wallet for avatar by username**
  - `POST /api/wallet/avatar/username/{username}/create-wallet`

- **Create wallet for avatar by email**
  - `POST /api/wallet/avatar/email/{email}/create-wallet`

- **Update wallet for avatar by ID**
  - `PUT /api/wallet/avatar/{avatarId}/wallet/{walletId}`
  - Body: `UpdateWalletRequest`

- **Update wallet for avatar by username**
  - `PUT /api/wallet/avatar/username/{username}/wallet/{walletId}`

- **Update wallet for avatar by email**
  - `PUT /api/wallet/avatar/email/{email}/wallet/{walletId}`

> For detailed DTOs see `NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.*` and  
> `NextGenSoftware.OASIS.API.Core.Objects.Wallet.*`.


