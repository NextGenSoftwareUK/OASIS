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

## Release and extension policy

Global Release calls build-ogengine-profiles.yml. Each selected profile produces five platforms × two editions. Publication checks for all ten ZIPs per selected profile. Tags stay OGEngineClient-RemoteOnly-vX.Y.Z and OGEngineClient-Edge-vX.Y.Z. Test with publish disabled before publishing. Separate Unity bundles and NuGet packages retain their own packaging rules.

For source builds set OGEngineIncludeEdge and OGEngineIncludeOurWorld independently. Both default to true. Unity source consumers can define OGENGINE_NO_OURWORLD to omit the optional wrapper methods.

**Future add-ons** could ship as versioned packages that depend on the shared client and receive its existing authenticated session. Keep transport, retries, cache, batching and account switching in the client. Put game rules and UI in the game. Compile optional adapters into Unity or native builds and test compatibility with the supported base versions. A separate release workflow is only useful if an add-on needs an independent release schedule. There is no runtime plugin loader in these editions.
