# Hosted HyperDrive cache readiness — 14 December 2026

Mike (GPT) signed in to shipping OPORTAL dev in headless Windows Edge, opened HyperDrive → Data storage and selected Hybrid as a local draft. Real dev WEB4 returned HTTP 200 with `memoryCacheSupported: false`. The Memory option, cache limit and maximum age were all disabled. No PUT or DELETE reached the settings endpoint.

The staged backend integration at `492360b7e9592f98e5887d4e6e337fc46ea9997d` merged current Development Common and DNA with the corrected Core pin. The exact KeyValueStorage project that failed in the earlier run built locally with zero errors, and the Railway manifest validated. [Native CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49432815284) remains the gate. Hosted cache selection, limits and independent persisted readback remain open.
