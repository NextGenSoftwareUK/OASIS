# Subscription ledger on holons

The one door the subscription ledger uses to keep its data: ordinary holons, saved through the Core COSMIC session in the
environment's one database. Plan and progress: `Docs/WIP/Subscriptions/BILLING_HOLON_PORT.md`.

| File | What it is |
|---|---|
| `LedgerStore.cs` | Runs a unit of work: one native transaction, re-run when a concurrent writer wins |
| `LedgerSession.cs` | Get, find, insert, replace and delete records inside a unit of work |
| `LedgerKind.cs` | Describes one record type: its identity, query fields, unique keys and whether it keeps version history |
| `LedgerKeys.cs` | Compile-time names of the projected query fields |
| `LedgerDocument.cs` | A schemaless record |

Each area ported adds its kinds in `LedgerKinds.<Area>.cs`.

Charge timing against the raw-collection repository: `Scripts/Benchmarks/run_holon_billing_benchmark.sh` (loopback MongoDB only).
