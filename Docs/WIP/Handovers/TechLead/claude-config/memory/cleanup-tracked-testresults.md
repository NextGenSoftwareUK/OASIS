---
name: cleanup-tracked-testresults
description: Some repos commit TestResults/bin/obj files; disk sweeps must delete only untracked build output
metadata:
  node_type: memory
  type: feedback
  originSessionId: 90f1dde4-e101-4ac5-8c00-d4786bbfff76
  modified: 2026-11-25T20:53:13.129Z
---

OASIS (and OASIS-Security, ODOOM and others) commit evidence files under `TestResults/` (and a few under `bin/` or `obj/`). A blanket `rm -rf` of those folders deleted committed files across 16 checkouts on 2026-11-25. They were restored with `git checkout`, and nothing had been committed yet.

**Why:** It nearly corrupted test evidence that other sessions rely on.

**How to apply:** For disk cleanup in a git checkout, use `git clean -fdX -- '**/bin' '**/obj' '**/TestResults'`, which removes only ignored files, or delete only folders where `git ls-files <dir>` is empty. Afterwards run `git ls-files --deleted` and restore anything listed.
