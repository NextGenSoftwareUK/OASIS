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
  - `POST /api/wallet/send-token`
  - Body: `SendWeb4TokenRequest`. `fromProvider` and `toProvider` are both required, each as an object: `{ "value": "SolanaOASIS" }`
  - Sending from one chain to another creates a bridge order and needs a **Wizard** account (403 otherwise). Bridge orders (`POST /api/v1/bridge/orders` and `/orders/private`) need one too.
  - Calls `WalletManager.SendTokenAsync(avatarId, request)`

- **Transfer between provider wallets**
  - `POST /api/wallet/transfer`
  - Body: `SendWeb4TokenRequest`
  - Delegates to `WalletManager.SendTokenAsync` for the authenticated avatar; provider capability, authorization and native transaction outcome apply.
  - The same body and the same Wizard rule as `send-token`.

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


