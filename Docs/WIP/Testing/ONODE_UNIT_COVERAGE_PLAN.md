# ONODE unit coverage plan (Tess (Claude), 14 December 2026)

Goal: bring the two ONODE unit projects into the sharded coverage run (`Scripts/CI/coverage-shards.json`) with a clean offline pass.
Status: plan only. Both are listed under "excluded" in the shard file ("Not yet in the coverage run").

## Projects (done/total: 0/2 measured)
- `ONODE/NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests`: 292 .cs files, MSTest, 89 files read env vars.
- `ONODE/TestProjects/NextGenSoftware.OASIS.API.ONODE.Core.UnitTests`: 37 .cs files (HyperDrive engines, NFT, Keccak).
- A second, older `ONODE/TestProjects/NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests` also exists (controller tests) and the
  `core` shard already lists it, plus `Core.UnitTests/.../Core.Tests.csproj`. Two WebAPI unit projects with overlapping
  names is the first thing to settle (merge into one or measure both by their real path).
  `onet-onode-tests.yml` runs the TestProjects path; the qualify-* workflows run the top-level one.

## What they need
- Offline default: nothing; most tests are in-process (controllers, CQL text engine via cql-text.js, HyperDrive engines).
  The CQL text tests need Node on the runner (already present on ubuntu runners).
- Mongo: `core` shard already has `mongo: true` (local replica set container). Tests keyed by
  `OASIS_MONGO_REPLICA_SET_CONNECTION`, `SUBSCRIPTION_TEST_MONGODB_URI`, `OURWORLD_PLACES_NATIVE_TEST_MONGO_URI` use it.
- 46 uses of `COSMIC_REPLICA_REPAIR_NATIVE` (opt-in native replica repair), Stripe sandbox (`OASIS_OVERAGE_STRIPE_TEST_KEY`,
  `OASIS_OVERAGE_FIXTURE_CUSTOMER`) and hosted accounting (`COSMIC_HOSTED_ACCOUNTING_URI/DATABASE`) are operator-only: never
  the shared Atlas cluster (AGENTS.md isolation rule).

## Categories to apply (same scheme as the provider fix)
- `NativeEngineFixture`: every test gated on the env vars above; replace silent skips with a loud failure, so the default
  filter `TestCategory!=NativeEngineFixture` excludes them explicitly.
- `LocalMongoSoak`: `HyperDriveLocalMongoSoakTests` (own workflow `hyperdrive-local-mongo-soak.yml`, filter by class, needs
  `-p:RunRequiresSetting=true`); exclude from the shard.
- `LiveNetwork` / operator-only: Stripe sandbox and hosted accounting tests.
- Run `git grep -n "Assert.Inconclusive\|Skip *=" -- ONODE/*UnitTests*` first; fix any silent skip before measuring.

## Shard and runtime
- Shard: `core` (already has Mongo and the WEB4 controller flag). Expected to dominate it: estimate 8-15 min for the
  WebAPI project offline (292 files, build ~3 min with `-m:2`), 1-2 min for Core.UnitTests. If `core` passes ~25 min, split
  WebAPI into its own shard (`onode`, mongo: true) rather than raising `max_projects_per_shard`.
- Runtime numbers above are estimates; measure with `dotnet test --filter "TestCategory!=NativeEngineFixture&TestCategory!=LocalMongoSoak"`
  on a CI runner (not Windows) before fixing the shard.

## Risks
- Build can fail from other in-flight work in the large WebAPI project; check `git log` for the failing file before assuming
  breakage is ours, then fix it.
- Submodules (Core, ONODE.Core, HoloNET-ORM) must be initialised before building.
- Coverage floor: new measured projects must not lower the floor; add them with their baseline and raise later.
- Env-var tests currently skipping silently would turn red once made loud; that is intended, tag them, do not delete.
- Tests that touch the shared Atlas cluster must be found and moved to local/CI Mongo.

## Steps
1. Settle the duplicate WebAPI project path. 2. Tag/loud-fail gated tests. 3. Offline pass on CI. 4. Add to `core` (or new
shard), remove from `excluded`. 5. Update `TEST_COVERAGE_INVENTORY.md`.
