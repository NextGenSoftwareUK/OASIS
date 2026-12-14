# Keys API

## 📋 **Table of Contents**

- [Overview](#overview)
- [Cache & Provider Key Linking](#cache--provider-key-linking)
- [Keypair & Wallet Address Generation](#keypair--wallet-address-generation)
- [Lookup by Keys](#lookup-by-keys)
- [WIF & Encoding Utilities](#wif--encoding-utilities)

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
  - `POST /api/keys/clear_cache`
  - Calls `KeyManager.ClearCache`

- **Link provider public key to avatar (by ID)**
  - `POST /api/keys/link_provider_public_key_to_avatar_by_id`
  - Body: `LinkProviderKeyToAvatarParams`
  - Calls `KeyManager.LinkProviderPublicKeyToAvatarById`

- **Link provider public key to avatar (by username)**
  - `POST /api/keys/link_provider_public_key_to_avatar_by_username`

- **Link provider public key to avatar (by email)**
  - `POST /api/keys/link_provider_public_key_to_avatar_by_email`

> A wallet linked by public key alone holds no private key, so it is address-only (watch-only) and is never made the avatar's default wallet, even when the avatar has no default for that provider.

- **Link provider private key to avatar (by ID)**
  - `POST /api/keys/link_provider_private_key_to_avatar_by_id`

- **Link provider private key to avatar (by username)**
  - `POST /api/keys/link_provider_private_key_to_avatar_by_username`

> The new wallet is proven (OASIS holds its key), so it becomes the avatar's default wallet for the provider when the avatar has no proven default for it, and then replaces a watch-only default. A key that a Wizard links for an avatar other than itself is never made that avatar's default (REST, GraphQL `linkProviderPrivateKey`, gRPC `LinkProviderPrivateKey` and the WEB6 MCP tools `web4_key_link_private_key_by_id` and `_by_username`; `KeyManager.LinkProviderPrivateKeyToAvatar*` take `linkedOnBehalfOfAnotherAvatar`). The same holds for a key a Wizard imports for another avatar (WEB6 MCP tool `web4_wallet_import_key`; `WalletManager.ImportWalletUsingPrivateKey*` take `linkedOnBehalfOfAnotherAvatar`).

> Linking the private key for an address the avatar itself linked watch-only (by address or public key) upgrades that wallet in place: it keeps its `WalletId`, gets the derived public key and the encrypted key, and is then proven, so the default rule above applies to it (a Wizard linking it for another avatar still never makes it the default). Proof is per avatar: another avatar's watch-only link of the same address stays separate and unproven. A key whose public key or address is already on another wallet of the avatar for the provider is still refused, including a watch-only wallet with the same public key but a different address.

> The email-based private key endpoint is intentionally commented out for security reasons in the controller.

- **Link provider wallet address to avatar (by ID, username or email)**
  - `POST /api/keys/link-provider-wallet-address-to-avatar-by-id`
  - `POST /api/keys/link-provider-wallet-address-to-avatar-by-username`
  - `POST /api/keys/link-provider-wallet-address-to-avatar-by-email`
  - Body: `LinkProviderKeyToAvatarParams` (`WalletId` empty to create a new wallet, the avatar selector, `ProviderType`, `WalletAddress`)
  - Calls `KeyManager.LinkProviderWalletAddressToAvatar`
  - Only the avatar's owner or a Wizard may link.
  - **Idempotent for the same avatar:** linking an address that is already linked to that avatar succeeds and returns the existing wallet; nothing is saved.
  - **A linked address never becomes the default wallet**, even when the avatar has no wallet or no default for that provider, whether the owner or a Wizard links it. The link proves no control of the address, and a mint or send to the avatar with no explicit address goes to the default, so an address linked for an unverified email (as the Founders site does for a paid order) must not receive those. To send to a linked address, name it explicitly (for example as `SendToAddressAfterMinting`). A link never replaces an existing default wallet, and a link naming the default wallet's `WalletId` is refused.
  - For `SolanaOASIS` the address must be a base58 encoded 32 byte public key, with no whitespace (it is stored and compared exactly as sent, case-sensitive, never trimmed).
  - Within one avatar an address can be on only one wallet per provider. It is not checked against other avatars: the same address can be linked to more than one avatar. This is deliberate. A link by address proves no ownership of the address, so a first-come rule across avatars would let anyone block another person's address by linking it first. The link gives no signing power (see below), and the NFT mint recipient rule only accepts an address linked to the recipient avatar itself.
  - A wallet linked by address holds no private key or recovery phrase. It can receive (for example as an NFT mint recipient) but cannot sign. Sends from it without explicit credentials are refused with an `OASISResult` error: error code `WALLET_ADDRESS_ONLY_CANNOT_SIGN` for NFT sends and bound sends, and `WALLET_OWNERSHIP_NOT_PROVEN` for burns. Token sends accept only a sender wallet that OASIS holds the private key for, and refuse any other with a message and no error code.

---

## Keypair & Wallet Address Generation

> A generated wallet is proven, so it becomes the avatar's default wallet for the provider when the avatar has no proven default for it, also when watch-only wallets are already linked. A key pair a Wizard generates for an avatar other than itself is linked but never made that avatar's default (REST `generate-keypair-and-link-provider-keys-to-avatar-by-id|username|email` and `generate-keypair-with-wallet-address-and-link-provider-keys-to-avatar-by-id|username|email`, GraphQL `generateKeyPairAndLink`, gRPC `GenerateKeyPairAndLink` and the WEB6 MCP tools `web4_key_generate_and_link_by_id`, `_by_username` and `_by_email`; `KeyManager.GenerateKeyPairWithWalletAddressAndLinkProviderKeysToAvatar*` take `linkedOnBehalfOfAnotherAvatar`).

- **Generate keypair and link provider keys to avatar (by ID)**
  - `POST /api/keys/generate_keypair_and_link_provider_keys_to_avatar_by_id`
  - Body: `LinkProviderKeyToAvatarParams`
  - Calls `KeyManager.GenerateKeyPairAndLinkProviderKeysToAvatarById`

- **Generate keypair and link provider keys to avatar (by username)**
  - `POST /api/keys/generate_keypair_and_link_provider_keys_to_avatar_by_username`

- **Generate keypair and link provider keys to avatar (by email)**
  - `POST /api/keys/generate_keypair_and_link_provider_keys_to_avatar_by_email`

- **Generate keypair with wallet address & link to avatar (by ID)**
  - `POST /api/keys/generate_keypair_with_wallet_address_and_link_provider_keys_to_avatar_by_id`

- **Generate keypair with wallet address & link to avatar (by username)**
  - `POST /api/keys/generate_keypair_with_wallet_address_and_link_provider_keys_to_avatar_by_username`

- **Generate keypair with wallet address & link to avatar (by email)**
  - `POST /api/keys/generate_keypair_with_wallet_address_and_link_provider_keys_to_avatar_by_email`

- **Generate keypair for provider (no avatar linkage)**
  - `POST /api/keys/generate_keypair_for_provider/{providerType}`
  - Returns `KeyPair`

- **Generate raw keypair**
  - `POST /api/keys/generate_keypair/{keyPrefix}`
  - Returns `KeyPair`

- **Generate keypair with wallet address (no avatar linkage)**
  - `POST /api/keys/generate_keypair_with_wallet_address_for_provider/{providerType}`
  - Returns `IKeyPairAndWallet`

- **Link provider wallet address to avatar (by ID)**
  - `POST /api/keys/link_provider_wallet_address_to_avatar_by_id`
  - Calls `KeyManager.LinkProviderWalletAddressToAvatarById`

- **Link provider wallet address to avatar (by username)**
  - `POST /api/keys/link_provider_wallet_address_to_avatar_by_username`

- **Link provider wallet address to avatar (by email)**
  - `POST /api/keys/link_provider_wallet_address_to_avatar_by_email`

---

## Lookup by Keys

These endpoints resolve avatars or keys from provider-specific storage/public/private keys.

- **Get provider unique storage key for avatar**
  - By ID:
    - `GET /api/keys/get_provider_unique_storage_key_for_avatar_by_id`
  - By username:
    - `GET /api/keys/get_provider_unique_storage_key_for_avatar_by_username`
  - By email:
    - `GET /api/keys/get_provider_unique_storage_key_for_avatar_by_email`

- **Get provider private key(s) for avatar**
  - By ID:
    - `GET /api/keys/get_provider_private_key_for_avatar_by_id`
  - By username:
    - `GET /api/keys/get_provider_private_key_for_avatar_by_username`
  - (Email variant is intentionally commented out)

- **Get provider public keys for avatar**
  - By ID:
    - `GET /api/keys/get_provider_public_keys_for_avatar_by_id`
  - By username:
    - `GET /api/keys/get_provider_public_keys_for_avatar_by_username`
  - By email:
    - `GET /api/keys/get_provider_public_keys_for_avatar_by_email`

- **Get all provider public keys for avatar**
  - By ID:
    - `GET /api/keys/get_all_provider_public_keys_for_avatar_by_id/{id}`
  - By username:
    - `GET /api/keys/get_all_provider_public_keys_for_avatar_by_username/{username}`
  - By email:
    - `GET /api/keys/get_all_provider_public_keys_for_avatar_by_email/{email}`

- **Get all provider private keys for avatar**
  - By ID:
    - `GET /api/keys/get_all_provider_private_keys_for_avatar_by_id/{id}`
  - By username:
    - `GET /api/keys/get_all_provider_private_keys_for_avatar_by_username/{username}`

- **Get all provider unique storage keys for avatar**
  - By ID:
    - `GET /api/keys/get_all_provider_unique_storage_keys_for_avatar_by_id/{id}`
  - By username:
    - `GET /api/keys/get_all_provider_unique_storage_keys_for_avatar_by_username/{username}`
  - By email:
    - `GET /api/keys/get_all_provider_unique_storage_keys_for_avatar_by_email/{email}`

- **Reverse lookup from unique storage key**
  - `GET /api/keys/get_avatar_id_for_provider_unique_storage_key/{providerKey}`
  - `GET /api/keys/get_avatar_username_for_provider_unique_storage_key/{providerKey}`
  - `GET /api/keys/get_avatar_email_for_provider_unique_storage_key/{providerKey}`
  - `GET /api/keys/get_avatar_for_provider_unique_storage_key/{providerKey}`

- **Reverse lookup from public key**
  - `GET /api/keys/get_avatar_id_for_provider_public_key/{providerKey}`
  - `GET /api/keys/get_avatar_username_for_provider_public_key/{providerKey}`
  - `GET /api/keys/get_avatar_email_for_provider_public_key/{providerKey}`
  - `GET /api/keys/get_avatar_for_provider_public_key/{providerKey}`

---

## WIF & Encoding Utilities

- **Get private WIF**
  - `POST /api/keys/get_private_wifi/{source}`
  - Body: `byte[] source` (raw private key bytes)

- **Get public WIF**
  - `POST /api/keys/get_public_wifi`
  - Body: `WifParams` (`publicKey`, `prefix`)

- **Decode private WIF**
  - `POST /api/keys/decode_private_wif/{data}`
  - Returns `byte[]`

- **Base58 check decode**
  - `POST /api/keys/base58_check_decode/{data}`
  - Returns `byte[]`

- **Encode signature**
  - `POST /api/keys/encode_signature/{source}`
  - Returns `string`

> For DTOs see `NextGenSoftware.OASIS.API.ONODE.WebAPI.Models.Keys.*` and  
> `NextGenSoftware.OASIS.API.Core.Objects.KeyPair`.


