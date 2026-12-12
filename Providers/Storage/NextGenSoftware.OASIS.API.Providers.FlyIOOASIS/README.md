# FlyIOOASIS

Fly.io - globally distributed app hosting close to users.

Part of the [OASIS HOT-Swappable Provider Architecture](https://oasisomniverse.one).

## Usage

Register in your `OASIS_DNA.json`:

```json
{
  "DefaultProviders": ["FlyIOOASIS"]
}
```

## Links

- [OASIS Website](https://oasisomniverse.one)
- [GitHub](https://github.com/NextGenSoftwareUK/OASIS)
- [NuGet](https://www.nuget.org/packages/NextGenSoftware.OASIS.API.Providers.FlyIOOASIS/)

## Native PostgreSQL adapter acceptance

The actual FlyIOOASIS subclass passed26sync+26async core-storage-v2 checks and provider-key identity/round trips in both modes on official PostgreSQL17.6 in [CI46196363775](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46196363775). Independent checks confirm empty native tables and exact owned container/volume/cache/build cleanup. The provider uses Npgsql and inherits the canonical PostgreSQL record implementation; it does not implement a blockchain interface. Supply a protected Npgsql keyword/value connection string to the constructor.

This local native adapter result does not certify a Fly Managed Postgres account, private networking, TLS, PgBouncer, managed backups/failover, other provider interfaces or global HyperDrive routing. [Fly connection guidance](https://fly.io/docs/mpg/client-configuration/) and [Npgsql parameters](https://www.npgsql.org/doc/connection-string-parameters) describe the deployed connection settings. Keep the existing hosted-account action separate.
