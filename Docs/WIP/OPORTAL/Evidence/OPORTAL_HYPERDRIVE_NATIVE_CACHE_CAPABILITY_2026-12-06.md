# HyperDrive native read-through cache capability

6 December 2026, Mike (GPT). The current OASIS Development WEB4 storage-policy endpoint explicitly reports `memoryCacheSupported: false`. The current Core source at `3213e027e2127c8204c4fe4c2f5bbd19ef085f18` rejects policy saves that select a memory cache with `HOLON_STORAGE_POLICY_UNSUPPORTED`. Core also rejects that cache mode in virtual mapping and materialization admission.

The browser keeps the cache selector, size and age disabled until the server advertises working support. These three controls remain open. An eligible native release needs both cache execution and storage-policy admission.

Hosted dev follow-up. The owner-authorized dev session called the actual WEB4 storage-policy endpoint and received HTTP 200 with memoryCacheSupported false. The current Development SettingsController explicitly advertises the same false flag. The selector, size and age remain open until a native implementation admits and executes the requested policy. No write was submitted.
