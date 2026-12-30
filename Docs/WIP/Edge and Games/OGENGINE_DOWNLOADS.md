# Choosing an OGEngineClient download

Choose **one ZIP per game and target platform**. For a new online game, start with **RemoteOnly Shared**. Our World needs Full. Existing downloads keep their original names and include Full. These names apply to releases built with the updated profiles workflow. Older releases may only offer Full.

## 1. Choose how the game connects

- **RemoteOnly** calls hosted WEB4 and WEB5 without bundling the optional Edge runtime.
- **Edge** includes the optional Edge integration. Choose this if your game uses those local services.

## 2. Choose which gameplay features to include

Both editions share avatar sign-in, inventory, quests, transfers to avatars and clans, NFT minting, leaderboards, tournaments, caching and batching. Cross-game gates and Rescue Cup remain shared because multiple games participate.

| Game needs | ZIP example for Windows x64 |
|---|---|
| Online multiplayer with shared inventory | OGEngineClient.RemoteOnly.Shared.v1.2.3.win-x64.zip |
| Online game with pet hatching and gardens | OGEngineClient.RemoteOnly.v1.2.3.win-x64.zip |
| Edge with shared features | OGEngineClient.Edge.Shared.v1.2.3.win-x64.zip |
| Edge with all Our World features | OGEngineClient.Edge.v1.2.3.win-x64.zip |

Replace the example version and platform with your release. Targets are win-x64, linux-x64, linux-arm64, osx-x64 and osx-arm64. These archives do not supply mobile binaries.

## 3. Install or switch editions

Extract into a clean directory. Check PROFILE.txt for the connection profile, gameplay edition, platform and source revision. Managed games reference the client and dependencies in Managed. Native integrations use the library and matching ogengine.h in Native. Follow your engine's platform import settings.

To add pets, gardens, location helpers, egg competitions, Harmony Arena or light journey features, replace Shared with Full for the same platform and version and rebuild the game. Keep one copy of the client. Both editions use the same library names and share the same account services. Installing a second copy can cause conflicting sessions or library resolution. Switching packages does not deploy backend endpoints.

Shared omits the corresponding managed helpers. Unsupported native turn kinds return OGENGINE_ERROR_INVALID_PARAM. Check the edition before enabling gameplay menus.

### Native offline storage

Keep the matching SQLite library beside the native Edge client. Use `e_sqlite3.dll` on Windows, `libe_sqlite3.so` on Linux and `libe_sqlite3.dylib` on macOS. Copy both libraries from the same architecture folder. On macOS, include SQLite in the signed app bundle alongside the client.

Linux players need the `secret-tool` utility and an unlocked Secret Service collection in their desktop session for protected sign-in. If offline sign-in fails, check the desktop keyring first. Keep the game’s saved data intact.

## Release and extension policy

The packaging workflow runs the native offline restart test on each Edge target for both Shared and Full. A missing library, a skipped test or a failed restart stops packaging for that target. The standalone desktop verification workflow checks Full without uploading packages. These checks exercise the client in a test host. Each game still needs its own launch and gameplay checks.

Global Release calls build-ogengine-profiles.yml. Each selected profile produces two editions for each of five platforms. Publication checks for all ten ZIPs per selected profile. Tags stay OGEngineClient-RemoteOnly-vX.Y.Z and OGEngineClient-Edge-vX.Y.Z. Test with publish disabled before publishing. Separate Unity bundles and NuGet packages retain their own packaging rules.

For source builds set OGEngineIncludeEdge and OGEngineIncludeOurWorld independently. Both default to true. Unity source consumers can define OGENGINE_NO_OURWORLD to omit the optional wrapper methods.

**Future add-ons** could ship as versioned packages that depend on the shared client and receive its existing authenticated session. Keep transport, retries, cache, batching and account switching in the client. Put game rules and UI in the game. Compile optional adapters into Unity or native builds and test compatibility with the supported base versions. A separate release workflow is only useful if an add-on needs an independent release schedule. There is no runtime plugin loader in these editions.

### Adding the first optional package

For now, a developer who wants eggs installs Full. A future developer could add an Eggs package to Shared and rebuild. Players would receive the game with the selected features already included.

1. Pick one feature, such as egg incubation. Keep ownership, hatch timing and rewards authoritative in WEB4 and WEB5. Keep the egg screen, animation and sound in the game.
2. Have the package take the game's existing client session. Sign in once. On an avatar change, discard pending responses for the previous avatar and refresh the new avatar's collection.
3. Declare the supported client versions and required API operations in the package. If the service lacks an operation, disable that action with an explanation. Never interpret a missing endpoint as an empty collection.
4. Keep Full working during migration. Test Shared alone, Shared with Eggs and Full against the same account. Verify a hatch appears once across devices, retries never award a second pet and a second avatar cannot see the first collection. Check native exports separately from managed methods.
5. Extend the existing build matrix when shipping an additional artifact. Run Global Release with publication disabled, inspect the archives and test a clean install before enabling publication. Preserve existing filenames for games that update automatically.

### Checking a managed download

Shared and Full support both campaign phone actions. Use PairRankedSeat for OQUAKE and PairLabSeat for supervised Delta Labs in ODOOM. Each game requires its own code. Keep codes out of logs.

To check an extracted archive, use the OASIS checkout and client submodule matching PROFILE.txt. From the OASIS root, pass the absolute path to its Managed directory and the gameplay edition recorded in the archive.

```sh
dotnet test Scripts/OGEngineProfileTests/OGEngineProfileTests.csproj -c Release -p:ManagedDir="/absolute/path/to/Managed" -p:Gameplay=Shared
```

Use `-p:Gameplay=Full` for the larger edition. The tests load the supplied DLL, check shared and optional methods, and exercise phone messages and request bodies offline. Live account access needs a separate check.

### Checking native game compatibility

Rebuild ODOOM and OQUAKE with the matching header, import library and runtime. Keep the executable and library together when upgrading. Older libraries can lack the weekly clan entry function and prevent startup.

The profile workflow loads each native library on a matching runner and checks its exports before packaging. To repeat this check on the target architecture, run `python Scripts/check_ogengine_exports.py <library-path> "OASIS Omniverse/OGEngineClient/ogengine.def"` from the OASIS root with the client submodule checked out. Only load trusted builds. This verifies symbol availability. In-game sign-in and weekly Cup entry still need a separate smoke test.
