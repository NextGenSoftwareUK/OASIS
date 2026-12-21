# Wallet API

## 📋 **Table of Contents**

- [Overview](#overview)
- [Send & Transfer](#send--transfer)
- [Avatar Wallet Management](#avatar-wallet-management)
- [Default Wallets](#default-wallets)
- [Token Locks](#token-locks)
- [Import & Lookup](#import--lookup)
- [Analytics & Chains](#analytics--chains)

## Overview

The Wallet API provides comprehensive wallet management services for the OASIS ecosystem. It handles wallet creation, management, transactions, and analytics with support for multiple cryptocurrencies, real-time updates, and advanced security features.
The WEB4 Wallet API is backed by `WalletController` and `WalletManager`.  
It manages **provider wallets** per avatar across multiple chains, and all endpoints use `OASISResult<T>`.

Provider-wallet reads preserve native errors. A failed read does not mean an empty wallet collection, even when the legacy test-data setting is enabled. Null or missing successful results return `WALLET_READ_NO_RESULT`; an exception returns `WALLET_READ_FAILED`. A genuinely successful empty collection remains valid.

### Who can read wallets, and key material

- Wallet reads (lists, default wallet, lookup by public key) are for the wallet owner or a Wizard. Anyone else gets `403` with `ErrorCode` `AVATAR_OPERATION_FORBIDDEN`, whether or not keys were requested.
- Responses never carry a private key or recovery phrase, and never their stored ciphertext. Two exceptions, both for the owner only: a read with `decryptPrivateKeys=true` returns that owner's decrypted private keys, and `create-wallet` with `showPrivateKey` or `showSecretRecoveryPhase` returns the new wallet's key or phrase once. A Wizard cannot request another avatar's keys.
- Use the key endpoints (`/api/keys`) to manage keys.
- The same rules apply to the gRPC and GraphQL wallet reads (Wizard-only).
- The MCP wallet tools never decrypt or return a private key or recovery phrase, or their stored ciphertext, for the
  owner either. Owners get their keys from the REST routes above.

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

- **Burn, lock and unlock tokens**
  - `POST /api/wallet/burn-token`, `POST /api/wallet/lock-token`, `POST /api/wallet/unlock-token`
  - Body: `BurnWeb4TokenRequest`, `LockWeb4TokenRequest` or `UnlockWeb4TokenRequest`
  - These sign with the named avatar's own stored wallet key, so the avatar in `burntByAvatarId`, `lockedByAvatarId` or `unlockedByAvatarId` must be the authenticated caller (on REST, send your own avatar id; the MCP tools fill it in for you). Naming another avatar needs a caller whose stored role is Wizard; otherwise the call is refused before anything is signed (REST returns 403 `AVATAR_OPERATION_FORBIDDEN`; the manager's code is `WALLET_TOKEN_OPERATION_FORBIDDEN`). The MCP tools `web4_wallet_token_burn`, `web4_wallet_token_lock` and `web4_wallet_token_unlock` follow the same rule.

---

## Avatar Wallet Management

### Create a native provider wallet

`POST /api/wallet/avatar/{avatarId}/create-wallet` takes `CreateWalletRequest`, including `name`, `description`, `walletProviderType`, `generateKeyPair` and `isDefaultWallet`. The avatar must own the target identity or have the existing Wizard authority. The selected provider must be configured and registered for native blockchain key generation. Key generation itself does not require activating chain storage.

A wallet created with `generateKeyPair=false` is watch-only (OASIS holds no private key for it), so it cannot be created as the default: `isDefaultWallet=true` with `generateKeyPair=false` is refused with error code `WALLET_NOT_PROVEN` and nothing is saved.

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

  The save routes keep the stored private keys and recovery phrases, refuse an address, public key or chain change
  on a wallet OASIS holds the key for (`WALLET_REWRITE_REFUSED`), and refuse a new wallet that carries a key. Only a
  wallet OASIS holds the private key for can become a default: a new wallet, or a stored watch-only wallet that was
  not already its chain's default, sent with `isDefaultWallet: true` is refused with `WALLET_NOT_PROVEN` and nothing
  is saved. A watch-only wallet that already is its chain's default stays the default when the list is saved back.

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

  All three set-default routes refuse a watch-only wallet (one OASIS holds no private key for, so control of its address is not proven) with error code `WALLET_NOT_PROVEN`; the stored default is left unchanged. Import the private key or generate the wallet with OASIS first.

  A default is per chain: setting one moves the default only among the wallets on that wallet's own chain, and defaults on other chains stay as they are, whatever `providerType` is passed.

---

## Token Locks

`POST /api/wallet/lock-token` (body `LockWeb4TokenRequest`) calls `WalletManager.LockTokenAsync`. A lock is held in an escrow keyed by its lock id, so it can be released later by that id. Only providers that support this escrow (`IOASISIdBoundTokenEscrowProvider`) can lock: Ethereum, Polygon, Rootstock, Avalanche, BNB Chain, Base, TRON, Hedera, Cosmos, NEAR and Sui, plus Arbitrum in HyperDrive V2 mode. Any other provider returns error code `OASIS_ESCROW_CAPABILITY_REQUIRED` and no transaction is submitted. The gRPC and GraphQL lock operations and the MCP `web4_wallet_token_lock` tool follow the same rule.

---

## Import & Lookup

- **Import wallet using private key**
  - By avatar ID:
    - `POST /api/wallet/avatar/{avatarId}/import/private-key`
  - By username:
    - `POST /api/wallet/avatar/username/{username}/import/private-key`
  - By email:
    - `POST /api/wallet/avatar/email/{email}/import/private-key`
  - Body (`ImportPrivateKeyRequest`): `{ "key": "<private key>", "providerToImportTo": "EthereumOASIS" }`
  - The private key goes only in the JSON body. URLs are kept in access and proxy logs, so a request that
    still carries `key` in the query string is refused with HTTP 400 and error code `PRIVATE_KEY_IN_URL`
    before anything is read or stored. Send the key again in the body (and treat the refused key as exposed).
  - The response never contains the private key.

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
  - Returns the wallet only when it belongs to the caller (or the caller is a Wizard); `avatarId` names the avatar the wallet belongs to.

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
  - Body: `UpdateWalletRequest` - `{ "name": "...", "description": "..." }`
  - A wallet's chain is fixed when it is created. `walletProviderType` is optional: leave it out to keep
    the chain. A value that differs from the stored chain is refused with HTTP 400 and error code
    `WALLET_CHAIN_IMMUTABLE`, and nothing is saved. An unknown `walletId` returns HTTP 404 `WALLET_NOT_FOUND`.
    To move funds to another chain, create a wallet on that chain.

- **Update wallet for avatar by username**
  - `PUT /api/wallet/avatar/username/{username}/wallet/{walletId}`

- **Update wallet for avatar by email**
  - `PUT /api/wallet/avatar/email/{email}/wallet/{walletId}`

> For detailed DTOs see `NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.*` and  
> `NextGenSoftware.OASIS.API.Core.Objects.Wallet.*`.


