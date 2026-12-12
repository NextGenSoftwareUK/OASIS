---
name: handovers-in-repo
description: Session handover notes must live in the repo at Docs/WIP/Handovers/, never only in the Claude app's side-session-notes folder
metadata:
  type: feedback
---

David (2026-12-02): handover notes belong in the repo, not in `AppData\Roaming\Claude\side-session-notes`. On that date the 14 existing notes were moved to `Docs/WIP/Handovers/` on Development and master. David was moving to a new PC that day.

**Why:** notes stored only on the old PC are lost when he changes machines, and other sessions and people can't find them.

**How to apply:** tell every session to write handover notes to `Docs/WIP/Handovers/` (docs go on both Development and master). Point new sessions there when they resume. See [[railway-direct-deploy]].
