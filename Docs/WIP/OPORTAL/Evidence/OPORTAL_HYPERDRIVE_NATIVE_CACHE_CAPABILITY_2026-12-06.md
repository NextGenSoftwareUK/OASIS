# HyperDrive native read-through cache capability

6 December 2026, Mike (GPT). The current OASIS Development WEB4 storage-policy endpoint explicitly reports `memoryCacheSupported: false`. The current Core source at `3213e027e2127c8204c4fe4c2f5bbd19ef085f18` rejects policy saves that select a memory cache with `HOLON_STORAGE_POLICY_UNSUPPORTED`. Core also rejects that cache mode in virtual mapping and materialization admission.

The browser keeps the cache selector, size and age disabled until the server advertises working support. These three controls remain open. An eligible native release needs both cache execution and storage-policy admission.

Hosted dev follow-up. The owner-authorized dev session called the actual WEB4 storage-policy endpoint and received HTTP 200 with memoryCacheSupported false. The current Development SettingsController explicitly advertises the same false flag. The selector, size and age remain open until a native implementation admits and executes the requested policy. No write was submitted.

Pinned Core follow-up. COSMIC’s existing second-level query cache has model- and authority-scoped read and invalidation contracts. WEB4’s native HolonStoragePolicy admission independently rejects non-None read caching, and the generic CacheManager contains no implementation. A release needs a supported native policy-to-execution binding with the configured size and age. The existing COSMIC cache cannot qualify the portal controls by changing only the advertised capability.

The current Development pin `e1997409d9252a66d881e3ad44578ce821b9d540` still returns `HOLON_STORAGE_POLICY_UNSUPPORTED` in both virtual mapping and materialization whenever the selected read cache is non-None. The current WEB4 controller continues to advertise `memoryCacheSupported: false`.

Both native query shapes must be covered by a cache-capable release. Predicate reads run through `VirtualHolonQuery.QueryMappedRecordsAsync`; projections run through `VirtualHolonProjectionRead.QueryProjectionAsync`. Both bind reads to the owning avatar, mapping and verified source connection. A browser pass requires native reads after a saved policy change, including proof that the persisted size and age settings affect the native cache.

13 December 2026, Mike (GPT). Development Core pin `364eda3aee39f7a8fc94c350522bc42d7c9a4406` still rejects memory mode when saving the policy and in both native placement admissions. WEB4’s policy endpoint still advertises `memoryCacheSupported: false`. The shared CQL entry point rechecks the caller, mapping definition and native connection before invoking typed projection, predicate reads or snapshot reads. A cache implementation needs to preserve that authorization and the admitted native execution limits across all three paths before WEB4 can enable the three portal controls.
