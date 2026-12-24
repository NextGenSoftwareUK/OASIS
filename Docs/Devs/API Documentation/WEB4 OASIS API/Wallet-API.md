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

### Who signs EVM transactions

On the EVM providers (Ethereum, Arbitrum, Avalanche, Optimism and the shared Web3Core providers) a transaction is signed only with the key of the avatar that makes the request. No provider-wide key signs on a user's behalf.

- **Who the caller is.** On the API hosts (WEB4 to WEB10 and the WEB5 STAR API) the caller is the avatar of the current request, taken from its token. It is never the avatar that last signed in to the process, so a background job or a call with no request avatar has no caller and cannot sign or read keys. A job that carries out something an avatar already authorised names that avatar explicitly with `OASISCallerIdentity.ActFor(avatarId)`, for that piece of work only; the OLAND fulfilment worker does this for each paid order's buyer. `ActFor` is refused inside a flow that already acts for a different avatar. WEB4, the WEB5 STAR API and WEB7 to WEB10 declare this at startup with `OASISCallerIdentity.UseApiHostMode()`, and it is the default for every other process too (WEB6 included). A single-user process (the STAR CLI) opts in with `OASISCallerIdentity.UseSingleUserProcessMode()`, and only then does its signed-in avatar act as the caller. An API host cannot opt in, and the system-account stand-in is never a caller.
- **Sends from a default wallet** (by avatar id, username or email, for the native coin or a token) check that the sender is the caller first, before any wallet is loaded. Only then is the sender's own wallet for the provider's own chain loaded, decrypted only for the call. The receiver is paid at its default wallet's address. Another avatar's wallet is refused with `OASIS_PRIVATE_KEY_ACCESS_DENIED` and nothing is decrypted. A wallet linked by address only is refused with `WALLET_ADDRESS_ONLY_CANNOT_SIGN`. The legacy Arbitrum and Avalanche providers send only their native coin this way; another token is refused with `WALLET_SEND_REQUEST_INVALID`.
- **Sends given only a from-address** (`SendTransactionAsync(fromAddress, toAddress, amount, memo)`) carry no key, so they are refused with `OWNER_KEY_REQUIRED` before any chain call.
- **Token sends, token burns and NFT sends and burns** are signed with the owner's key from the request, bound to the provider's chain id. The key's address must equal the request's `FromWalletAddress`, and for NFTs also the on-chain `ownerOf(tokenId)`; a mismatch is refused before any chain call. A missing key gives `OWNER_KEY_REQUIRED`; an amount of zero or less is refused. Token amounts are exact (scaled by the token's decimals), and NFT sends carry no ETH value.
- **Token mints, NFT mints and escrow releases** are signed with the caller's own keys. The wallet and NFT managers resolve them for the caller and pass them in the request's `SigningPrivateKeys` (`IMintWeb3TokenRequest`, `IMintWeb3NFTRequest`, `IUnlockWeb3TokenRequest`), and clear them when the provider call returns or fails. The property is never serialised, so it cannot be sent in a request body. Minting or unlocking for another avatar is refused with `OASIS_PRIVATE_KEY_ACCESS_DENIED`, and a caller with no signing wallet with `OWNER_KEY_REQUIRED`.
- **ERC-20 token mints have no WEB4 route.** No WEB4 to WEB10 endpoint mints an existing ERC-20 token. Code that mints calls `WalletManager.MintTokenAsync(request, providerType)` (or `MintToken`), which resolves the minting avatar's keys as above. A direct provider call without `SigningPrivateKeys` is refused with `OWNER_KEY_REQUIRED`; a key in the request's `MetaData` is never used.
- **NFT mints on the legacy Arbitrum and Avalanche providers** are refused with `OASIS_MINTER_SIGNED_MINT_UNSUPPORTED` before any chain call. Their NFT contracts mint only for the contract owner (the provider's configured account), and that key never mints on an avatar's behalf.
- **Holon and avatar saves** on the legacy Arbitrum and Avalanche providers are storage writes paid by the provider: the configured account sends them, and the record names the avatar in its data. An avatar's wallet never has to fund or sign a storage write.
- **Token and NFT lock and unlock** on providers without an escrow contract return `OASIS_ESCROW_CAPABILITY_REQUIRED`; they no longer move funds from a hot wallet. NFT bridge withdrawals and deposits on those providers (Arbitrum, Avalanche, Optimism, Ethereum, and the Web3Core withdrawal) are refused the same way, with a `Canceled` bridge result. A blank escrow release key is refused with `OWNER_KEY_REQUIRED`.
- **Chains that cannot do an operation say so.** Aztec, Miden, Cardano, Zcash and BlockStack (Stacks) refuse token and bridge operations they cannot sign with the caller's own key, or cannot carry out at all, with `PROVIDER_OPERATION_NOT_SUPPORTED`; nothing is sent. Radix sends XRD with the sender's own key and refuses other tokens, minting, burning, locking and unlocking.
- **Linking a public key** that another avatar has proved it controls is refused with `WALLET_KEY_ALREADY_LINKED`.
- **Results report the chain outcome.** A transaction whose receipt status is not 1 (reverted) returns `IsError` with `NATIVE_TRANSACTION_REVERTED`, including storage writes and bridge withdrawals and deposits.

### Bridge orders

`POST /api/v1/bridge/orders` and `POST /api/v1/bridge/orders/private` place an order for the signed-in avatar; a `userId` in the body is ignored. Send `fromToken`, `toToken`, `amount`, `fromAddress`, `destinationAddress`, `proofPayload` and `proofType`. GraphQL (`createBridgeOrder`, `createPrivateBridgeOrder`), gRPC (`BridgeService`) and the MCP tools (`web4_bridge_create_order`, `web4_bridge_create_private_order`) take the same fields and apply the same checks.

Every check runs before anything is sent. A refused order returns HTTP 400 with `errorCode`:

| Code | Meaning |
|---|---|
| `BRIDGE_PAIR_NOT_SUPPORTED` | The bridge has no provider for one of the two tokens. |
| `BRIDGE_PROOF_REQUIRED` | `proofPayload` or `proofType` is missing. |
| `BRIDGE_PROOF_VERIFIER_UNAVAILABLE` | No verifier for bridge proofs is configured. |
| `BRIDGE_SOURCE_KEY_REQUIRED` | The signed-in avatar has no wallet that controls `fromAddress`. |
| `BRIDGE_SOURCE_FAILED` | The source chain rejected the withdrawal. The destination was not paid. |
| `BRIDGE_SOURCE_NOT_CONFIRMED` | The source transaction is not confirmed. The destination was not paid; keep the transaction id. |
| `BRIDGE_DESTINATION_FAILED`, `BRIDGE_DESTINATION_NOT_CONFIRMED` | The source moved but the payout failed or is not confirmed. The order needs reconciling by its transaction ids. |

No proof verifier exists yet, so every order is refused with one of the two proof codes, and `GET /api/v1/bridge/networks` reports every network as `unavailable`. Every order is recorded before anything moves; if it cannot be, it is refused with `BRIDGE_ORDER_NOT_RECORDED`. `GET /api/v1/bridge/orders/{orderId}/check-balance` returns one of the signed-in avatar's own orders: its recorded `status` (`Pending`, `Completed`, `Failed` when nothing moved, or `NeedsReconciliation` when something may have moved), its transaction ids and what each chain says about them now. It returns HTTP 404 (`BRIDGE_ORDER_NOT_FOUND`) for any other id, including another avatar's order.

---

## Avatar Wallet Management

### Create a native provider wallet

`POST /api/wallet/avatar/{avatarId}/create-wallet` takes `CreateWalletRequest`, including `name`, `description`, `walletProviderType`, `generateKeyPair` and `isDefaultWallet`. The avatar must own the target identity or have the existing Wizard authority. The selected provider must be configured and registered for native blockchain key generation. Key generation itself does not require activating chain storage.

A wallet created with `generateKeyPair=false` is watch-only (OASIS holds no private key for it), so it cannot be created as the default: `isDefaultWallet=true` with `generateKeyPair=false` is refused with error code `WALLET_NOT_PROVEN` and nothing is saved.

The wallet is kept only once its encrypted private key has been read back from a storage provider, and is made the default only after that. If the key is not there, or no storage provider in use keeps private keys, the wallet is not created, the avatar's other wallets and default stay as they were, and the error code is `WALLET_KEY_NOT_STORED`. JSON wallet imports follow the same rule. If the wallet is saved but cannot be made the default, the call succeeds with a warning and the wallet is listed as not the default.

With `generateKeyPair=true`, missing, failed or incomplete native keys stop creation before a wallet is saved. Generic keys from another network are never substituted. A created wallet contains the requested provider's actual keys/address; private material follows the existing encrypted storage and owner-read controls.

Saving a wallet or avatar without its private key never removes the stored key: an empty key means "not supplied". If the stored key cannot be read at that moment, the save is refused with error code `AVATAR_SAVE_UNAVAILABLE` and can be tried again.

The shared native key contract returns keys/address, not a recovery mnemonic. New wallets therefore do not receive an unrelated random recovery phrase. An optional phrase is decrypted only when present; existing stored records are not rewritten. Use the supported private-key export/import path where the provider does not supply recoverable seed material.

Billable requests require their operation identity (`Idempotency-Key`) on every verb; current SDK clients supply one per operation. A REST error can omit its null `result`. Check `isError` before using a returned wallet.

Every wallet in a reply has two extra entries in `metaData`, worked out for that reply and never stored:

| Entry | Meaning |
|---|---|
| `chainAddress` | The address to send to. It is `walletAddress`, except for some older wallets that hold a Bitcoin script there; theirs is worked out from the public key. |
| `controlProven` | `true` when the owner has proven the wallet: OASIS holds its private key, or the owner signed with it (see [Keys API](Keys-API.md#prove-a-wallet-by-signing)). `false` means watch-only. |

A send to an avatar, or from one of its wallets, uses `chainAddress`.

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

`POST /api/wallet/lock-token` (body `LockWeb4TokenRequest`) calls `WalletManager.LockTokenAsync`. Tokens are locked from
a proven wallet of the locking avatar (one OASIS holds the private key for), the same rule as sends: the wallet at
`FromWalletAddress`, else the avatar's default proven wallet. The escrow transaction is signed with that wallet's stored
key; a `FromWalletPrivateKey` in the body is only checked against it, and a different key is refused with
`WALLET_OWNERSHIP_NOT_PROVEN`. A watch-only wallet, or another avatar's wallet, cannot lock. A missing body answers 400 on
burn, lock, unlock and create-token. A lock is held in an escrow keyed by its lock id, so it can be released later by that id. Only providers that support this escrow (`IOASISIdBoundTokenEscrowProvider`) can lock: Ethereum, Polygon, Rootstock, Avalanche, BNB Chain, Base, TRON, Hedera, Cosmos, NEAR and Sui, plus Arbitrum in HyperDrive V2 mode. Any other provider returns error code `OASIS_ESCROW_CAPABILITY_REQUIRED` and no transaction is submitted. The gRPC and GraphQL lock operations and the MCP `web4_wallet_token_lock` tool follow the same rule.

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


