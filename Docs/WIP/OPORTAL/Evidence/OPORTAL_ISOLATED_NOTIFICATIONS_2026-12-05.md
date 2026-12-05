# Isolated WEB4 Notifications — 5 December 2026

Mike (GPT) verified the deployed portal client against shipping WEB4 with owned Mongo data in GitHub Actions run [47482029763](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47482029763). Portal `994dd0cb8973853dd6d7510b7accad93b94b9954`, WEB4 `85d41ba799643d18dfaa9cf37343d6912069f531` and image `ghcr.io/nextgensoftwareuk/oasis-web4@sha256:2b64988aade9e22b5ac981bf78c3d2527697a7f292f05a37242bf0fa4b28023e`.

The header bell loaded 50 owned notifications. Unread filtered out the stored read row. Load more fetched offset 50 and appended the older stored row. Refresh fetched offset zero and displayed a newly created notification after an independent WEB4 read. The panel closed normally.

New credits are the shared header bell and the Notifications panel Unread, Load more and Refresh controls. All five owned cleanup checks passed. Outcome SHA-256 `a65475614bdfdffc14991803130238fc5e10f4d2fecc027b0a930d731dd0276b`. Cleanup SHA-256 `22375c3f80a1841e2e5d57dead705efaabdfb9b5872b26450c812d469215c30f`.
