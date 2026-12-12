# Security audit addendum, 6 December 2026 (Security Audit (Claude))

Closes the open items in AUDIT_2026-12-04.md "Where I stopped".

- arlocal run 47487981626 passed; merged earlier (d7a0f52972).
- Ceramic StorageService overrides merged (2c2655ccfb).
- Aztec SdkBridge overrides: CI run 47664934265 passed; merged to Development (d10d87e7ec), branch deleted.
- Same-major overrides (ws, undici, @fastify/busboy, adm-zip, serialize-javascript, tmp, decode-uri-component, axios) applied to the Sign Protocol, Tableland, Convex, near-local and arweave-local lockfiles (14da5e092b). Sign Protocol, Tableland and Convex audit clean at high level; npm ci --dry-run (npm 10.9.0) passes on all five.

## Still open
- near-local and arweave-local: 1 high each, fix needs a major bump (tar, axios 1.x).
- LanceDB SdkBridge (sharp <=0.35.5-rc.1, tar <=8.0.1) and OrbitDB StorageService (@libp2p/gossipsub <=17.0.0 prerelease): checked 6 Dec; npm offers only `--force` major/prerelease moves, no same-major patch, so left as is. Both are dev/provider sidecars, not on the client-facing API path. Revisit when upstream ships tar 8 / sharp 0.35 stable / gossipsub 17 stable.
- Apollo server: exposure already reduced (listens on 127.0.0.1 only, uploads disabled, so the DoS and dicer advisories are not reachable from the network); full fix still needs a real migration to @apollo/server 4 and graphql 16 plus NuGet republish (do not archive: it ships in the package).
- Fastly decompress critical and Scuttlebutt ssb highs: no patched upstream release.
- GitHub alert count (312) follows master, so it falls only after the next release promotion.

## Waiting on David
Nothing new. History-only keys (Pinata, Paystack, Google, CoinGecko) remain in ACTIONS-FOR-DAVID.md.
