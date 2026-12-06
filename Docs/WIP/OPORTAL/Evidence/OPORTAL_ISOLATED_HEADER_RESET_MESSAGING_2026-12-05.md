# Isolated header, inline password reset and Messaging Notifications — 5 December 2026

Mike (GPT) reconciled five passing isolated GitHub Actions browser receipts. Each pinned OPORTAL dev `f16442ef7beb946dde970f78f2262e328b0afd6e` and WEB4 source `85d41ba799643d18dfaa9cf37343d6912069f531` with image digest `sha256:2b64988aade9e22b5ac981bf78c3d2527697a7f292f05a37242bf0fa4b28023e`. All five startup cleanup checks passed in each run.

- Header opened My Avatar, Wallet, NFT Wallet, Karma, Messages and Settings against the owned WEB4 fixture. [CI 47488823092](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47488823092).
- Beam Out revoked the test account’s refresh credential. WEB4 rejected its subsequent use. [CI 47488823205](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47488823205).
- Header Search rendered the exact owned directory record returned by WEB4. [CI 47488823333](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47488823333).
- The inline Reset popup opened and dismissed, accepted both inputs, submitted the replacement password and returned to sign-in. Native storage showed the consumed test token. The new password signed in and the old one was refused. [CI 47488822951](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47488822951).
- Messaging Notifications opened, loaded older records, refreshed after a further stored delivery and marked the inbox read. Independent native reads confirmed all 22 test notifications and the selected unread messages were persisted as read. [CI 47488823017](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47488823017).
