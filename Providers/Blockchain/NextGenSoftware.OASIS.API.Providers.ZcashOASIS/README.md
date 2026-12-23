# Zcash OASIS Provider

Zcash blockchain provider for OASIS with support for shielded transactions, viewing keys, and partial notes. Built for the Zypherpunk Hackathon.

## Features

- ✅ Shielded transaction support
- ✅ Viewing key generation (for auditability)
- ✅ Partial notes (for enhanced privacy)
- ❌ Cross-chain bridge operations and token sends: refused, see "What is refused" below
- ✅ Zcash RPC integration
- ✅ Testnet and mainnet support

## Configuration

Add to `OASIS_DNA.json`:

```json
{
  "StorageProviders": {
    "ZcashOASIS": {
      "ProviderType": "ZcashOASIS",
      "IsEnabled": true,
      "IsDefault": false,
      "ConnectionString": "http://localhost:8232",
      "RPCUser": "user",
      "RPCPassword": "password",
      "Network": "testnet"
    }
  }
}
```

## Environment Variables

- `ZCASH_RPC_URL` - Zcash RPC endpoint (default: http://localhost:8232)
- `ZCASH_RPC_USER` - RPC username
- `ZCASH_RPC_PASSWORD` - RPC password

## Usage

### Create Shielded Transaction

```csharp
var provider = new ZcashOASIS();
await provider.ActivateProviderAsync();

var result = await provider.CreateShieldedTransactionAsync(
    "zt1...", // from address
    "zt1...", // to address
    1.0m,     // amount
    "Memo"    // optional memo
);
```

### Generate Viewing Key

```csharp
var viewingKey = await provider.GenerateViewingKeyAsync("zt1...");
```

### Create Partial Note

```csharp
var partialNote = await provider.CreatePartialNoteAsync(1.0m, 3); // Split into 3 parts
```

## What is refused

Sending, minting, burning, locking and unlocking tokens, and bridge withdrawals and deposits, return an error with code
`PROVIDER_OPERATION_NOT_SUPPORTED` and send nothing. The Zcash node signs with its own wallet, so it cannot sign with the
caller's key, and Zcash has no bridge escrow. `LockZECForBridgeAsync` is refused the same way.

`GetTransactionStatusAsync` reports what the node knows: `Completed` from 10 confirmations, `Pending` below that,
`Canceled` when the transaction conflicts with the chain, and an error when the node does not know the transaction.

## Zypherpunk Hackathon

This provider is built for the Zypherpunk Hackathon tracks:
- Aztec Labs - Private Bridge
- Aztec Labs - Unified Wallet
- Aztec Labs - Zcash Stablecoin
- Miden - Private Bridge
- Solana ↔ Zcash Solutions

## License

MIT

