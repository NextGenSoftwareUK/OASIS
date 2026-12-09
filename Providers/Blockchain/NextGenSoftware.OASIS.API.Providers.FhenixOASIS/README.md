# FhenixOASIS

OASIS provider for [Fhenix](https://www.fhenix.io/) — the first EVM-compatible Layer 2 powered by Fully Homomorphic Encryption (FHE), enabling privacy-preserving smart contracts without revealing private data on-chain.

Part of the [OASIS Omniverse](https://oasisomniverse.one) HOT-Swappable Provider Architecture.

## Public native CQL source

`FhenixPublicTaskManagerSource.FromJson` reads CoFHE Task Manager deployments by chain id:

```json
{"schema": 1, "chainIds": ["11155111", "84532"], "sourceOwner": "<guid>", "endpoints": {"84532": "https://rpc.example/"}}
```

- `chainIds`: one to three of `1`, `11155111`, `84532`.
- `sourceOwner`: the owner of the returned holons.
- `endpoints` (optional): an HTTPS RPC URL per chain id, without credentials or query, replacing the built-in public RPC.
