# OPORTAL Social Graph, 2026-11-30

- OPORTAL dev 04b514b489da938d39111e33e80a062f5631d27f resumes the pending offset after normal session renewal, retains loaded contacts, and discards stale callbacks. Replacement sign-in clears prior graph state. The focused SDK-backed regression failed on the previous source and passed after the fix.
- Browser run 46509120749 qualifies the changed renewal behavior against real isolated WEB4 using one owned message. Verifier 6ed01fde6b0b2aa9933eb52c87672e7371a7a027. Earlier Social Graph or messaging cases are outside this run's acceptance scope.
- OPORTAL dev 5c0ef071b4e04b26fc30983fe58e3fd3149e1f04 resolves edge endpoints once before the layout loop. With 101 nodes, 100 edges and 120 iterations, the deterministic old and new layouts matched exactly. Median local Node time over 60 alternating samples after warmup was 19.515 ms before and 9.511 ms after. Focused behavior checks passed. Hosted browser timing remains open.

- Browser renewal accepted in 46511692106 on portal 9337c08057c035030f04b9dc581e1bc12916405f, including the optimized layout. An owned incoming message seeded the contact. The browser held a real HTTP 200, renewed the same avatar through WEB4, counted two reads, rendered the exact contact and closed normally. Artifact 15422653137 recorded exact WEB4 source and all owned cleanup checks. Hosted behavior remains open.
