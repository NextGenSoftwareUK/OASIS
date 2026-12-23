# Keys API

## 📋 **Table of Contents**

- [Overview](#overview)
- [Cache & Provider Key Linking](#cache--provider-key-linking)
- [Keypair & Wallet Address Generation](#keypair--wallet-address-generation)
- [Lookup by Keys](#lookup-by-keys)
- [WIF & Encoding Utilities](#wif--encoding-utilities)
- [Key Records](#key-records)

## Overview

The Keys API provides comprehensive cryptographic key management services for the OASIS ecosystem. It handles key generation, storage, rotation, and security with support for multiple key types, encryption algorithms, and advanced security features.
The WEB4 Keys API is backed by `KeysController` and `KeyManager`.  
It manages linking provider public/private keys and wallet addresses to avatars and generating provider-specific keypairs.

All endpoints live under:

```http
Base: /api/keys
```

All responses are wrapped in `OASISResult<T>`.

---

## Cache & Provider Key Linking

- **Clear key cache**
  - `POST /api/keys/clear-cache`
  - Calls `KeyManager.ClearCache`

- **Link provider public key to avatar (by ID)**
  - `POST /api/keys/link-provider-public-key-to-avatar-by-id`
  - Body: `LinkProviderKeyToAvatarParams`
  - Calls `KeyManager.LinkProviderPublicKeyToAvatarById`

- **Link provider public key to avatar (by username)**
  - `POST /api/keys/link-provider-public-key-to-avatar-by-username`

- **Link provider public key to avatar (by email)**
  - `POST /api/keys/link-provider-public-key-to-avatar-by-email`

> A wallet linked by public key alone holds no private key, so it is address-only (watch-only) and is never made the avatar's default wallet, even when the avatar has no default for that provider.

- **Link provider private key to avatar (by ID)**
  - `POST /api/keys/link-provider-private-key-to-avatar-by-id`

- **Link provider private key to avatar (by username)**
  - `POST /api/keys/link-provider-private-key-to-avatar-by-username`

> The new wallet is proven (OASIS holds its key), so it becomes the avatar's default wallet for the provider when the avatar has no proven default for it, and then replaces a watch-only default. A key that a Wizard links for an avatar other than itself is never made that avatar's default (REST, GraphQL `linkProviderPrivateKey`, gRPC `LinkProviderPrivateKey` and the WEB6 MCP tools `web4_key_link_private_key_by_id` and `_by_username`; `KeyManager.LinkProviderPrivateKeyToAvatar*` take `linkedOnBehalfOfAnotherAvatar`). The same holds for a key a Wizard imports for another avatar (WEB6 MCP tool `web4_wallet_import_key`; `WalletManager.ImportWalletUsingPrivateKey*` take `linkedOnBehalfOfAnotherAvatar`).

> Linking the private key for an address the avatar itself linked watch-only (by address or public key) upgrades that wallet in place: it keeps its `WalletId`, gets the derived public key and the encrypted key, and is then proven, so the default rule above applies to it (a Wizard linking it for another avatar still never makes it the default). Proof is per avatar: another avatar's watch-only link of the same address stays separate and unproven. A key whose public key or address is already on another wallet of the avatar for the provider is still refused, including a watch-only wallet with the same public key but a different address.

> The email-based private key endpoint is intentionally commented out for security reasons in the controller.

The two private-key link routes take the key only in the JSON body (`providerKey`). A request that also carries a key in
the query string, as `providerKey` or under any private-key, WIF or recovery-phrase name, is refused with HTTP 400 and
error code `PRIVATE_KEY_IN_URL`.

**The address belongs to the chain.** The address of a wallet linked by private key is worked out from the key, by the chain's own rule:

| Chain | Private key | Address |
|---|---|---|
| Ethereum and every EVM chain | 64 hex characters (with or without `0x`) or WIF | `0x…`, EIP-55 letter case |
| TRON | 64 hex characters or WIF | `T…` |
| Bitcoin | WIF or 64 hex characters | `1…`, with the `3…` address in `walletAddressSegwitP2SH`, for the network in the DNA |
| Solana | The base58 secret key | base58 public key |

A private key for any other chain, or one that cannot be read, is refused with `WALLET_KEY_FORMAT_UNSUPPORTED`. A public key linked **without** an address follows the same table; for EOSIO, Telos, SEEDS and Holochain the account name or agent id is the address. For any other chain give the address as well, or the link is refused with `WALLET_ADDRESS_REQUIRED`.

### Prove a wallet by signing

Links a wallet the owner keeps in their own wallet app. OASIS never sees the private key.

1. `POST /api/keys/wallet-link-challenge`
   - Body: `{ "providerType": "EthereumOASIS", "walletAddress": "0x…" }`. In a browser the site comes from the `Origin` header; a server may send `origin`.
   - Returns `{ providerType, walletAddress, message, nonce, expiresAt }`.
2. The owner signs `message`, exactly as given, in the wallet app.
3. `POST /api/keys/link-wallet-with-signature`
   - Body: `{ "nonce": "…", "signature": "…" }`
   - Returns the wallet.

| Chain | Sign with | Signature format |
|---|---|---|
| Ethereum and every EVM chain | `personal_sign` (EIP-191) | hex, 65 bytes |
| Solana | `signMessage` | base58, base64 or hex |
| TRON | `signMessageV2` | hex, 65 bytes |
| Bitcoin (`1…`, `3…`, `bc1q…`) | Sign message (BIP-137) | base64 |

- Both routes act for the signed-in avatar only. A Wizard cannot prove a wallet for someone else.
- The nonce works once and for five minutes. An avatar has one open request; a new one replaces it.
- A watch-only wallet the avatar already has for the address keeps its id, and everything else about it, and gets the proof.
- A proven wallet identifies its avatar in public-key lookups and may be made the default. It becomes the default by itself only when the chain has no default.
- OASIS cannot sign with it: a send, burn or lock from it needs a key in the request, or is refused with `WALLET_ADDRESS_ONLY_CANNOT_SIGN`.
- Existing wallets are not changed. One that was never proven stays watch-only, keeps receiving, and can be proven at any time.

| Error code | Meaning |
|---|---|
| `WALLET_PROOF_UNSUPPORTED` | OASIS cannot check a signature for this chain or kind of address yet (contract wallets, `bc1p…`). Link it as watch-only. |
| `WALLET_ADDRESS_INVALID` | Not an address of that chain. |
| `WALLET_LINK_ORIGIN_NOT_ALLOWED` | The site is not in the DNA list `OASIS.Security.WalletLinkOrigins`. |
| `WALLET_LINK_NOT_CONFIGURED` | The server has no `OASIS.Security.RecordIdKey` in its DNA, so it cannot keep the request safely. |
| `WALLET_PROOF_CHALLENGE_NOT_FOUND` | No open request with this nonce; a newer one may have replaced it. |
| `WALLET_PROOF_CHALLENGE_USED` | The nonce was already used. |
| `WALLET_PROOF_CHALLENGE_EXPIRED` | More than five minutes have passed. |
| `WALLET_PROOF_INVALID` | The signature is not from this address over this text. |
| `WALLET_KEY_ALREADY_LINKED` | Another avatar has already proven this key. |
| `WALLET_PROOF_NOT_STORED` | The storage provider did not keep the proof, so the wallet stays watch-only. |

The same two operations are in gRPC and GraphQL (generated from the REST routes), in the WEB6 MCP tools `web4_key_create_wallet_link_challenge` and `web4_key_link_wallet_with_signature`, and in the STAR CLI (`keys link signature`).

- **Link provider wallet address to avatar (by ID, username or email)**
  - `POST /api/keys/link-provider-wallet-address-to-avatar-by-id`
  - `POST /api/keys/link-provider-wallet-address-to-avatar-by-username`
  - `POST /api/keys/link-provider-wallet-address-to-avatar-by-email`
  - Body: `LinkProviderKeyToAvatarParams` (`WalletId` empty to create a new wallet, the avatar selector, `ProviderType`, `WalletAddress`)
  - Calls `KeyManager.LinkProviderWalletAddressToAvatar`
  - Only the avatar's owner or a Wizard may link.
  - **Idempotent for the same avatar:** linking an address that is already linked to that avatar succeeds and returns the existing wallet; nothing is saved.
  - **A linked address never becomes the default wallet**, even when the avatar has no wallet or no default for that provider, whether the owner or a Wizard links it. The link proves no control of the address, and a mint or send to the avatar with no explicit address goes to the default, so an address linked for an unverified email (as the Founders site does for a paid order) must not receive those. To send to a linked address, name it explicitly (for example as `SendToAddressAfterMinting`). A wallet becomes the default only when it holds a key that the avatar linked or generated itself, and the avatar has no default wallet for that provider yet. A link never replaces an existing default wallet, and a link naming the default wallet's `WalletId` is refused.
  - For `SolanaOASIS` the address must be a base58 encoded 32 byte public key, with no whitespace (it is stored and compared exactly as sent, case-sensitive, never trimmed).
  - Within one avatar an address can be on only one wallet per provider. It is not checked against other avatars: the same address can be linked to more than one avatar. This is deliberate. A link by address proves no ownership of the address, so a first-come rule across avatars would let anyone block another person's address by linking it first. The link gives no signing power (see below), and the NFT mint recipient rule only accepts an address linked to the recipient avatar itself.
  - A wallet linked by address holds no private key or recovery phrase. It can receive (for example as an NFT mint recipient) but cannot sign. Sends from it without explicit credentials are refused with an `OASISResult` error: error code `WALLET_ADDRESS_ONLY_CANNOT_SIGN` for NFT sends, bound sends and token sends between providers, and `WALLET_OWNERSHIP_NOT_PROVEN` for burns. A token send on one provider without credentials signs only with the avatar's default wallet for that provider when that wallet holds a private key, and is refused otherwise (message "Could not resolve the authenticated avatar's token signing wallet.", no error code).

---

## Keypair & Wallet Address Generation

> A generated wallet is proven, so it becomes the avatar's default wallet for the provider when the avatar has no proven default for it, also when watch-only wallets are already linked. A key pair a Wizard generates for an avatar other than itself is linked but never made that avatar's default (REST `generate-keypair-and-link-provider-keys-to-avatar-by-id|username|email` and `generate-keypair-with-wallet-address-and-link-provider-keys-to-avatar-by-id|username|email`, GraphQL `generateKeyPairAndLink`, gRPC `GenerateKeyPairAndLink` and the WEB6 MCP tools `web4_key_generate_and_link_by_id`, `_by_username` and `_by_email`; `KeyManager.GenerateKeyPairWithWalletAddressAndLinkProviderKeysToAvatar*` take `linkedOnBehalfOfAnotherAvatar`).

### What the reply shows

The six generate-and-link routes below take these flags in the body (all `false` by default). The reply always has the wallet's address.

| Flag | Adds to the reply | Who may ask |
|---|---|---|
| `showPublicKey` | The public key | The avatar's owner or a Wizard |
| `showPrivateKey` | The private key | The avatar's owner only |
| `showSecretRecoveryWords` | Nothing. The chain providers make a key, not recovery words, so there are none to show | |

The two `link-provider-private-key-to-avatar-by-id` and `-by-username` routes follow the same rule for `showPrivateKey`. When a Wizard acts for another avatar, that flag is ignored and the key is left out.

### The private key must be stored first

Generating a key pair, or linking a private key, keeps the wallet only once its encrypted private key has been read back from a storage provider. It becomes the default wallet only after that. If the key is not there, or no storage provider in use keeps private keys, nothing is linked and the error code is `WALLET_KEY_NOT_STORED`: a wallet whose key was lost could receive but never send. A watch-only wallet that was being upgraded goes back to what it was.

- **Generate keypair and link provider keys to avatar (by ID)**
  - `POST /api/keys/generate-keypair-and-link-provider-keys-to-avatar-by-id`
  - Body: `LinkProviderKeyToAvatarParams`
  - Calls `KeyManager.GenerateKeyPairAndLinkProviderKeysToAvatarById`

- **Generate keypair and link provider keys to avatar (by username)**
  - `POST /api/keys/generate-keypair-and-link-provider-keys-to-avatar-by-username`

- **Generate keypair and link provider keys to avatar (by email)**
  - `POST /api/keys/generate-keypair-and-link-provider-keys-to-avatar-by-email`

- **Generate keypair with wallet address & link to avatar (by ID)**
  - `POST /api/keys/generate-keypair-with-wallet-address-and-link-provider-keys-to-avatar-by-id`

- **Generate keypair with wallet address & link to avatar (by username)**
  - `POST /api/keys/generate-keypair-with-wallet-address-and-link-provider-keys-to-avatar-by-username`

- **Generate keypair with wallet address & link to avatar (by email)**
  - `POST /api/keys/generate-keypair-with-wallet-address-and-link-provider-keys-to-avatar-by-email`

- **Generate keypair for provider (no avatar linkage)**
  - `POST /api/keys/generate-keypair-for-provider/{providerType}`
  - Returns `KeyPair`

- **Generate keypair with wallet address (no avatar linkage)**
  - `POST /api/keys/generate-keypair-with-wallet-address-for-provider/{providerType}`
  - Returns `IKeyPairAndWallet`

- **Link provider wallet address to avatar (by ID)**
  - `POST /api/keys/link-provider-wallet-address-to-avatar-by-id`
  - Calls `KeyManager.LinkProviderWalletAddressToAvatarById`

- **Link provider wallet address to avatar (by username)**
  - `POST /api/keys/link-provider-wallet-address-to-avatar-by-username`

- **Link provider wallet address to avatar (by email)**
  - `POST /api/keys/link-provider-wallet-address-to-avatar-by-email`

---

## Lookup by Keys

These endpoints resolve avatars or keys from provider-specific storage/public/private keys.

- **Get provider unique storage key for avatar**
  - By ID:
    - `GET /api/keys/get-provider-unique-storage-key-for-avatar-by-id`
  - By username:
    - `GET /api/keys/get-provider-unique-storage-key-for-avatar-by-username`
  - By email:
    - `GET /api/keys/get-provider-unique-storage-key-for-avatar-by-email`

- **Get provider private key(s) for avatar**
  - By ID:
    - `GET /api/keys/get-provider-private-key-for-avatar-by-id`
  - By username:
    - `GET /api/keys/get-provider-private-key-for-avatar-by-username`
  - (Email variant is intentionally commented out)

- **Get provider public keys for avatar**
  - By ID:
    - `GET /api/keys/get-provider-public-keys-for-avatar-by-id`
  - By username:
    - `GET /api/keys/get-provider-public-keys-for-avatar-by-username`
  - By email:
    - `GET /api/keys/get-provider-public-keys-for-avatar-by-email`

- **Get all provider public keys for avatar**
  - By ID:
    - `GET /api/keys/get-all-provider-public-keys-for-avatar-by-id/{id}`
  - By username:
    - `GET /api/keys/get-all-provider-public-keys-for-avatar-by-username/{username}`
  - By email:
    - `GET /api/keys/get-all-provider-public-keys-for-avatar-by-email/{email}`

- **Get all provider private keys for avatar**
  - By ID:
    - `GET /api/keys/get-all-provider-private-keys-for-avatar-by-id/{id}`
  - By username:
    - `GET /api/keys/get-all-provider-private-keys-for-avatar-by-username/{username}`

- **Get all provider unique storage keys for avatar**
  - By ID:
    - `GET /api/keys/get-all-provider-unique-storage-keys-for-avatar-by-id/{id}`
  - By username:
    - `GET /api/keys/get-all-provider-unique-storage-keys-for-avatar-by-username/{username}`
  - By email:
    - `GET /api/keys/get-all-provider-unique-storage-keys-for-avatar-by-email/{email}`

- **Reverse lookup from unique storage key** (Wizard only; others get 403)
  - `GET /api/keys/get-avatar-id-for-provider-unique-storage-key/{providerKey}`
  - `GET /api/keys/get-avatar-username-for-provider-unique-storage-key/{providerKey}`
  - `GET /api/keys/get-avatar-email-for-provider-unique-storage-key/{providerKey}`
  - `GET /api/keys/get-avatar-for-provider-unique-storage-key/{providerKey}`

- **Reverse lookup from public key**
  - `GET /api/keys/get-avatar-id-for-provider-public-key/{providerKey}` (Wizard only; others get 403)
  - `GET /api/keys/get-avatar-username-for-provider-public-key/{providerKey}`
  - `GET /api/keys/get-avatar-email-for-provider-public-key/{providerKey}`
  - `GET /api/keys/get-avatar-for-provider-public-key/{providerKey}`

---

## WIF & Encoding Utilities

- **Get private WIF**
  - `POST /api/keys/get-private-wifi`
  - Body: `PrivateWifRequest` (`source`: the raw private key bytes, base64 in JSON)
  - The private key goes in the request body, never in the URL, so it is not written to access logs or proxies.

- **Get public WIF**
  - `POST /api/keys/get-public-wifi`
  - Body: `WifParams` (`publicKey`, `prefix`)

- **Decode private WIF**
  - `POST /api/keys/decode-private-wif`
  - Body: `DecodePrivateWifRequest` (`data`: the WIF string)
  - Returns `byte[]`

- **Base58 check decode**
  - `POST /api/keys/base58-check-decode`
  - Body: `Base58CheckDecodeRequest` (`data`: the Base58Check string, often a WIF private key)
  - Returns `byte[]`

The three private-key helpers above refuse a request that also carries a key in the query string (for example `?wif=`,
`?privateKey=`, or the body field name itself: `?source=` or `?data=`) with HTTP 400 and error code `PRIVATE_KEY_IN_URL`. The old forms that took the key as a path segment
(`get-private-wifi/{source}`, `decode-private-wif/{data}`, `base58-check-decode/{data}`) no longer exist.

- **Encode signature**
  - `POST /api/keys/encode-signature/{source}`
  - Returns `string`

---

## Key Records

Key records are labelled entries for the signed-in avatar (they hold no key material). A key record is one the avatar
created under itself; every route below works only on the signed-in avatar's own records. Updating or deleting any other
id, whether it does not exist or belongs to someone else, answers 404 "Key not found." and changes nothing; no role can
change another avatar's records. Holons other avatars parented to you are not listed or counted.

- **List key records**
  - `GET /api/keys/all`
- **Create a key record**
  - `POST /api/keys/create`
  - Body: `CreateKeyRequest`
- **Update a key record**
  - `PUT /api/keys/{keyId}`
  - Body: `UpdateKeyRequest`
- **Delete a key record**
  - `DELETE /api/keys/{keyId}`
- **Key statistics**
  - `GET /api/keys/stats`

> For DTOs see `NextGenSoftware.OASIS.API.ONODE.WebAPI.Models.Keys.*` and  
> `NextGenSoftware.OASIS.API.Core.Objects.KeyPair`.


