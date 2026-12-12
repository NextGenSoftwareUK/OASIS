# Isolated Login Escape dismissal — 5 December 2026

The shipping dev portal `0998c45c174a2a2713dd0d0a42dbd109d1f160a5` loaded `/beamin` in the isolated CI browser. Escape hid the Login form, cleared its selected modal block and caused no authentication request. A later normal browser login contacted native WEB4 and read back the exact owned profile. [CI 47508728173](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47508728173).

Verifier `b158119f14ad10c4afec2a1edd33021514776e54`. The browser run and runner cleanup passed.
