# Map SDK source inventory reconciliation —29November2026

Source-only work on work/gpt-provider-evidence-reconcile; native baseline131/163 unchanged. No backend calls, SDK/runtime installs, local build outputs or new local worktrees.

Current Google Maps source constructs Routes v2, Places v1 and Geocoding HTTP clients. HERE constructs Routing v8 and Search/Geocoding v1 clients. MapLibre composes configurable real OSRM/Nominatim clients and scene output. Neo4jOASIS2 inherits the canonical maintained driver. Do not reimplement them because of stale October negative labels. Hosted credentials, actual service capability and renderer acceptance remain separate.

NianticLightship/WRLD3D currently return explicit unavailable errors; remove obsolete claims of46/47 successful placeholder returns without inventing working vendor APIs. Holo Desktop remains obsolete at the owner's request.

Offline inventory CI46237478922 verified238 tracked rows and found10 evidence hashes recorded from CRLF bytes although tracked receipts are LF. Each previous hash matches exactly the CRLF expansion of the tracked bytes; no receipt content or check outcome changed. Preserve both hashes in the migration receipt and keep exact tracked-byte hash enforcement. Earlier failed inventory46237116894 exposed this invariant; it was not a backend failure.

Retain the existing32 role/compatibility/accepted read-only capability classifications in structured source metadata so regeneration cannot reset them to Not run or introduce storage-suite credit. Four remaining eligibility/account explanations and two explicit unavailable map statuses are recorded separately. Native acceptance continues to come exclusively from CONFORMANCE_RESULTS.json.

Cleanup recheck:34.56GiB free; only two active registered worktrees remain. Five inactive worktrees were removed after scoped integration/preservation, with894 protected entries/29,245,391bytes retained privately. This offline job creates only owned ephemeral CI inventory files and removes them after artifact publication. No local downloads or output files were created for this reconciliation.
