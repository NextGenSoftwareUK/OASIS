# Post-release checks, 2026-11-24 (prod = cfea33eae2c)
Full detail: OASIS Docs/WIP/Release and Status/ACTIONS-FOR-DAVID.md, section POST-RELEASE-2026-11-24.

- Health: WEB4/6/7/8 and STARNET pass with real authenticated calls. WEB9 refused every bearer. The boot bug is fixed on Development in e9b0c22fd18; it still needs a release.
- Prod SQLite route ...AB2C2 seq 2: re-armed once (success). The retry failed with STORAGE_BINDING_MISMATCH, which is not re-armable. Do NOT re-arm again. The request is in rearm-prod-seq2-request.json here and at /data/COSMIC/ReplicaRearm/prod-seq2.json.
- CQL: query-cql and scalar return OK on Mongo, SQLite and Neo4j.
- Test records: the sandbox sweep fails ("Mongo holon collection read failed"), so 7 prod holons, 1 dev holon and 6+2 sandbox avatars remain. The IDs are in ACTIONS-FOR-DAVID.

## Handover (usage limit hit)
Sweep root cause: production Mongo Holon has 18 legacy duplicate-HolonId groups (259 extra docs, from June/July 2026). The V2 HolonManager.LoadAllHolons dropped avatarId (it sent Guid.Empty), so the sweep read the whole collection, and the ambiguity check failed every owner's listing. The sweep's delete step does filter by CreatedByAvatarId, so it was never at risk of deleting other owners' data.
Fix on branch fix/sandbox-sweep-owner-scope (NOT built or tested; no unit test yet):
- Core 1aa5cb4b: HolonManager-LoadAll passes avatarId/includePublic (async and sync).
- OASIS 1cb3c3a9d3b: MongoDBOASIS.OwnedHolonRead.cs re-implements IOASISStorageProvider owner overloads with a native CreatedByAvatarId filter (ReadHolonCollectionGraphAsync gains an owner parameter).
Left to do:
- Add a unit test.
- Bump the Core gitlink and Docker/oasis-dependency-versions.env OASIS_API_CORE_COMMIT.
- Get CI green, then merge to Development.
- The legacy duplicates themselves need a reviewed data repair (David).
BINDING_MISMATCH: not investigated yet. Next step: compare the enrolled target fingerprint from the route digest (HolonReplicationRouteBinding: sha of "hyperdrive-native-route-v2"|srcFP|tgtFP|policy) with SqliteStorageIdentity.Read on /data.
Production release: not started. It needs David's own go-ahead, which a peer message can't give.
Worktrees /c/Source/OASIS2-sweepfix and /c/Source/OASIS2-corefix are left in place for the next session. Scratch venv/vars are in the scratchpad.
