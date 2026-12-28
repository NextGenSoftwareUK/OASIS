# Parks work log

## 28 December 2026 (batch 8 builder (Claude))

- Found: park create and update answered 500 (the body was an interface), and lists were always empty (loaded holons
  were filtered by type, never mapped).
- Built: `Park` holon type (ONODE Core), create, read, update, nearby, by type and own parks (STAR API). Calls with no
  implementation now answer 501. Delete is unchanged.
- Docs: Parks API page rewritten.
- Added an integration test (real SQLite round trip).
- Added a harness (`STAR ODK/NextGenSoftware.OASIS.STAR.Parks.TestHarness`), in the solution.
- Open: not compiled or run; no CI job runs the harness.
- Follow-up: the own-parks list now passes `includePublic: true` (required by the list-read test); Postman park bodies updated. The npm `web5-api` SDK needs no change (routes unchanged, arguments pass through).
