# Netlify Blobs first-party development API blocker

29 November 2026. Shipping constructor / official @netlify/blobs 11.1.12 development BlobsServer, pinned source9aaef511171ed36ef22e802f51baec04b5f9e143. Native CI46213236778 on ad827aa3172823315730c17c774a45199f26d99c fails parent-query after13/26 checks in each mode. Provider-key round trips succeed; this is NOT52/52 acceptance and baseline remains unchanged. Previous first-run failure was an exact Accept-header serialization mismatch and was repaired before this run. No unchanged retry.

Root cause established in the official server source: packages/blobs/src/server.ts parseAPIRequest reconstructs an internal URL with only its signature and drops the incoming prefix query. Its GET/list path then passes that reconstructed URL to listBlobs. Official packages/blobs/src/client.ts sends no-key listing requests directly to the API URL with the prefix parameter, matching OASIS. Existing first-party server tests exercise prefix filtering primarily through the edge URL. Consequently the official development API route cannot currently establish the required prefix-isolation contract.

No client-side filtering, fabricated server, patched vendor package or failure-driven alternate endpoint is used to manufacture a pass. Engineering remains responsible for an upstream-compatible correction or an explicitly supported transport design; the managed-service credential action already exists separately. Do not rerun this frozen failure without a relevant change.

[Native failed run](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46213236778). Artifact15290663388,1752bytes,SHA256f3d0bb82430da7ed36b02af5fa956daa0baca43509a54424054b7f6f07729e17. [Official server](https://github.com/netlify/primitives/blob/9aaef511171ed36ef22e802f51baec04b5f9e143/packages/blobs/src/server.ts), [official client](https://github.com/netlify/primitives/blob/9aaef511171ed36ef22e802f51baec04b5f9e143/packages/blobs/src/client.ts). No local runtime/install/build/database/test result retained, shared Atlas calls or new David action.

## Later explicit runtime baseline

The supported explicit uncached runtime transport now passes52/52+2key modes on the same unmodified official server in CI46238679086/source6eb2976e, independently empty native files/all cleanup. Native baseline132/163. This does not repair, replay or relabel the API-constructor failure above. See [runtime scope](NETLIFY_RUNTIME_TRANSPORT_2026-11-29.md); managed/current deployed/global gates remain open.
