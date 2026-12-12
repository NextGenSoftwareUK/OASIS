# Isolated Map saved route pagination — 2026-12-06

Mike (GPT) verified [CI 47598269091](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47598269091) with shipping portal `a1ea2c6`, verifier `634f409673` and real WEB4 `85d41ba799`. WEB4 stored 51 private routes with exact route and geometry identities. The shipping UI listed 50, then requested offset 50 from Load more routes. It appended the exact remaining record, opened it from the new row and read back its persisted ID, title and private access. The normal close and all five owned cleanup checks passed.
