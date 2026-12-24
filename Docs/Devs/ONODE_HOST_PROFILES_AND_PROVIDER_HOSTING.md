# ONODE host profiles and provider hosting

Date: 26-27 November 2026. Direction set by David.

Running the current Railway setup: [Railway deployment guide](RAILWAY_DEPLOYMENT.md).

**Status: BUILT (29 November 2026).** `ONODE.HostProfile` and per-provider `ConnectionMode`/`LocalAddress` are read at provider registration; unavailable providers are left out of the HyperDrive lists. Defaults keep the previous behaviour. Railway live DNA carries only the host profile name (variable size limit).

## Why

Many ONODEs (WEB4 to WEB10) will run on different hosts: Railway, Holo, ThreeFold, Akash, Flux, Fly.io or the Oracle free tier, Raspberry Pis and home servers. Hosts differ in memory, processor type and what they allow a container to run. Each node must only start what its host supports, and providers should be hosted wherever it is cheapest (free tiers first) instead of all on Railway.

## Host profile and connection settings

`ONODE.HostProfile` describes the machine the node runs on:

| Key | Meaning |
|---|---|
| `Name` | Label, for example `Railway`, `Holo`, `RaspberryPi` |
| `CanRunSidecars` | Whether the host can run local helper processes |
| `AllowedSidecars` | Which sidecars may run on this host (list) |
| `MaxMemoryMB` | Descriptive host memory budget in MB |
| `Architecture` | Descriptive architecture, for example `x64` or `arm64` |
| `IdleSleep` | Idle sleep settings, below |

### Idle sleep (`ONODE.HostProfile.IdleSleep`)

| Key | Default | Meaning |
|---|---|---|
| `Enabled` | `false` | Pause background workers and close MongoDB connections when nobody is using the host, so a platform such as Railway can put it to sleep |
| `IdleMinutes` | `5` | Minutes without a request before going quiet (minimum 1) |

The next request wakes the host; its first database call reconnects, so it is slower. Health checks (`/api/health`, `/health`) do not count as activity. While asleep, scheduled work (billing expiry and settlement, WEB6 schedules, replication, clean-up) does not run until a request arrives, so leave it off where that work must run on time. Code: `IdleSleep`, `IdleSleepMiddleware` and `IdleAwareMongo` in Core `Services/Hosting`. A new background loop must call `IdleSleep.WaitUntilAwakeAsync`, and a new `MongoClient` must be made with `IdleAwareMongo.Create`. Railway itself sleeps a service only after about 10 minutes with no outbound traffic and with App Sleeping switched on.

Each provider section gets a connection mode:

| `ConnectionMode` | Meaning | Address key |
|---|---|---|
| `External` | A hosted service | `ConnectionString` |
| `Local` | A service on the same machine or private network, for example a Railway private-network address | `LocalAddress` |
| `Sidecar` | A helper process the node starts itself | none |
| `Disabled` | Not used on this node | none |

### The rule

A node activates a provider only if its mode works on this host. Unsupported providers are skipped with a clear log line. HyperDrive routes, replicates and fails over only to the providers the node really has. This is a stated configuration rule, not a fallback path: a provider that is configured and supported but fails must still report a real error.

## Setup examples

Merge one example into the node's existing DNA. Keep the existing credentials and provider-specific options in the host's secret store. Set your deployment's actual image architecture, memory limit and persistent volume on the host. The profile name describes the node, and registration uses the explicit connection mode and sidecar settings. An empty `AllowedSidecars` list places no per-provider restriction when `CanRunSidecars` is true. Use exact provider names for a nonempty allowlist. A provider still needs its own sidecar startup implementation.

### Railway

Stateless WEB4 connecting to a managed MongoDB service. Keep the existing connection string in the service secret store.

```json
{
  "OASIS": {
    "ONODE": {
      "HostProfile": {
        "Name": "Railway",
        "CanRunSidecars": false
      }
    },
    "StorageProviders": {
      "MongoDBOASIS": {
        "ConnectionMode": "External"
      }
    }
  }
}
```

### Holo

Portable ONODE profile for a host without an admitted local conductor. Keep HoloOASIS disabled until its own conductor and connection are qualified.

```json
{
  "OASIS": {
    "ONODE": {
      "HostProfile": {
        "Name": "Holo",
        "CanRunSidecars": false
      }
    },
    "StorageProviders": {
      "HoloOASIS": {
        "ConnectionMode": "Disabled"
      }
    }
  }
}
```

### ThreeFold

Node with an IPFS daemon already reachable on its private network. Replace the example address with the daemon's Kubo API address.

```json
{
  "OASIS": {
    "ONODE": {
      "HostProfile": {
        "Name": "ThreeFold",
        "CanRunSidecars": false
      }
    },
    "StorageProviders": {
      "IPFSOASIS": {
        "ConnectionMode": "Local",
        "LocalAddress": "http://10.0.0.2:5001"
      }
    }
  }
}
```

### Akash

Container profile using an existing external graph service. Leave its credential-bearing connection settings in protected configuration.

```json
{
  "OASIS": {
    "ONODE": {
      "HostProfile": {
        "Name": "Akash",
        "CanRunSidecars": false
      }
    },
    "StorageProviders": {
      "Neo4jOASIS": {
        "ConnectionMode": "External"
      }
    }
  }
}
```

### Raspberry Pi

ARM64 node with a writable persistent volume owned by the ONODE service account. Point SQLite at the mounted file.

```json
{
  "OASIS": {
    "ONODE": {
      "HostProfile": {
        "Name": "RaspberryPi",
        "CanRunSidecars": false,
        "Architecture": "arm64"
      }
    },
    "StorageProviders": {
      "SQLLiteDBOASIS": {
        "ConnectionMode": "Local",
        "LocalAddress": "Data Source=/var/lib/oasis/holons.db"
      }
    }
  }
}
```

### Verify a node

1. Confirm the host architecture, volume permissions and reachable provider address before starting the API.
2. Start the API and verify its loaded profile and provider admission in startup logs. Keep connection strings and tokens out of the operation log.
3. Check the public health endpoint and verify the expected deployed revision. Use an isolated fixture for one authenticated provider query, and verify that any disabled provider is absent from HyperDrive routing on that node.

These are configuration examples. Record native and hosted acceptance for each environment after verification, including ARM64 where applicable.

## Where to host providers cheaply

Free-tier limits change; check them before relying on one.

| Need | Option |
|---|---|
| Graph (Neo4j) | Neo4j AuraDB Free |
| Documents | MongoDB Atlas Flex (in use) |
| SQL and files | SQLite and LocalFile, local to the node |
| Redis-like | Upstash |
| IPFS | Public gateways plus a free pinning tier |
| Blockchains | Public or testnet RPC endpoints |
| Holochain | Holo |

Peer-to-peer networks that fit a decentralised ONODE network: IPFS, Holochain, Nostr, ThreeFold, Ceramic and OrbitDB.

The shared Atlas cluster is not a test backend (see `AGENTS.md`).

## On-demand sidecars (built, on Development)

WEB4's local helper processes, which serve the CQL sandbox sources, can start only when a query needs them and stop after an idle period. Development measured WEB4 memory falling from 1,481 MB to 974 MB.

DNA: `OASIS.Sandbox.Sidecars`: `OnDemand` (default `false`), `IdleMinutes` (default 10, minimum 2), `AlwaysOn` (comma-separated source providers, for example `SOLIDOASIS, GUNOASIS`).

- A running query holds its sidecar, so it is not stopped mid-request.
- Start-up launches no sidecars (except `AlwaysOn`); a source is activated by its first query.
- Log lines start with `SIDECAR`. Status, Wizard only: `GET /api/admin/cql/sidecars`.
- Linux x64 and ARM64 CI each built WEB4 and passed four supervisor tests and eleven hosting tests. The supervisor held a disposable child process while leased and stopped it after release. Hosted provider execution and per-host deployment remain separate checks. [Linux x64](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46517141306) · [Linux ARM64](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46517352743).

## Plan

1. On-demand sidecars: built on Development; rollout to be completed and verified.
2. `HostProfile` and `ConnectionMode` in the DNA, with typed C# defaults and every `OASIS_DNA` copy (and Railway `OASIS_DNA_JSON`) synced.
3. Move stateful services off Railway to free tiers, so Railway runs only the thin APIs.
4. Use the node-profile examples above for Railway, Holo, ThreeFold, Akash and Raspberry Pi. Qualify the selected provider and architecture on each host.

## Current state (26-27 November 2026)

- Railway runs WEB4 to WEB10 in production, development and staging.
- Neo4j's Railway deployments are stopped (volume kept). `Neo4jOASIS` stays in the HyperDrive lists, so fail-over routes around it.
- All WEB services have `DOTNET_gcServer=0` and `DOTNET_GCConserveMemory=5`, app sleeping on, Watch Paths `["**","!Docs/**","!**/*.md","!.github/**"]`, and memory limits: WEB4 3 GB, WEB5 and WEB6 1 GB, WEB7 to WEB10 0.5 GB.
- Production memory fell from about 4.6 GB to about 2.5 GB.

## Keeping the DNA under a host's variable limit

Railway refuses a variable above 32,768 characters. `Tools/OasisDnaTrim` drops the values that equal the typed C# defaults
and writes the result only if it loads to exactly the same settings (the dev values shrank by about 6,000 characters):

    dotnet run --project Tools/OasisDnaTrim < OASIS_DNA.json > OASIS_DNA.trimmed.json

Both files hold secrets: keep them out of the repository and delete them after use. Sections the C# classes do not know
are kept. A trimmed value then follows the code default if a later release changes it, so review the defaults before
relying on it, and check that nothing else reads the dropped keys straight from the raw JSON.

## Shared databases and RecordIdKey

Every ONODE (and every WEB4, WEB5 and WEB6 service) that shares or replicates a database must have the same `OASIS.Security.RecordIdKey`, or each keeps its own settings and allowances and cannot see the others'. A node with a different or missing key warns at boot. A new node on a database that already has keyed records does not generate a key: it warns until it is given the existing one. A new node with its own empty database that will replicate with others must be given the key before its first boot, or it generates a different one. See the OASIS DNA reference.
