# HyperDrive native read-through cache capability

6 December 2026, Mike (GPT). The current OASIS Development WEB4 storage-policy endpoint explicitly reports `memoryCacheSupported: false`. The current Core source at `3213e027e2127c8204c4fe4c2f5bbd19ef085f18` rejects policy saves that select a memory cache with `HOLON_STORAGE_POLICY_UNSUPPORTED`. Core also rejects that cache mode in virtual mapping and materialization admission.

The browser keeps the cache selector, size and age disabled until the server advertises working support. These three controls remain open. An eligible native release needs both cache execution and storage-policy admission.

Hosted dev follow-up. The owner-authorized dev session called the actual WEB4 storage-policy endpoint and received HTTP 200 with memoryCacheSupported false. The current Development SettingsController explicitly advertises the same false flag. The selector, size and age remain open until a native implementation admits and executes the requested policy. No write was submitted.

Pinned Core follow-up. COSMIC’s existing second-level query cache has model- and authority-scoped read and invalidation contracts. WEB4’s native HolonStoragePolicy admission independently rejects non-None read caching, and the generic CacheManager contains no implementation. A release needs a supported native policy-to-execution binding with the configured size and age. The existing COSMIC cache cannot qualify the portal controls by changing only the advertised capability.
