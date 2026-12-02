---
name: model-per-session
description: "David wants me to pick the model for each OASIS session; Sonnet 5.5 for bulk work, Opus 5.5 only for the hardest items"
metadata:
  node_type: memory
  type: feedback
  originSessionId: 90f1dde4-e101-4ac5-8c00-d4786bbfff76
  modified: 2026-11-26T07:58:15.712Z
---

David asked me (2026-11-26) to manage the model for every session and choose the right one for the job.

- Sonnet 5.5, low effort: provider storage work, tests, CI, docs, SDKs, Postman, sites, routine checklist rows, cleanup. HyperDrive, TestHarness repair, CQL sandbox and new build sessions run on it.
- Opus 5.5: only the hardest work (COSMIC rows M01, M04, inheritance and relationships; HyperDrive consistency and release-gate design; debugging a session that keeps going in circles). The COSMIC ORM roadmap session stays on Opus.
- If a Sonnet session stalls or makes repeated mistakes, raise its effort or switch just that session to Opus. Move it back to Sonnet when that hard item is done.

**Why:** Opus uses far more of the weekly allowance. David hit 90% this week, and he used Sonnet 4.6 Low for months without problems.

**How to apply:** Set models with set_session_model when starting or nudging sessions, without asking David.

Roles (David, 2026-11-26): David is the CTO; this Opus coordinator session (titled "Tech Lead") is his tech lead. It does architecture and design with David, plans the work, writes clear briefs, reviews results, and keeps the Sonnet "dev" sessions busy and on track. The dev sessions build. Keep coordination lean, so this session's long context doesn't burn the allowance: hand implementation to dev sessions instead of coding here.

Session lifecycle (David, 2026-11-26): I manage all dev sessions. I start fresh Sonnet sessions per task or area with full briefs, retire long-running dev sessions once their area is done (they hand off through their ledgers), keep them busy, and choose their models. David talks only to this CTO session and never has to re-explain anything. Periodically write a handover summary to memory so a new CTO session could take over.

Session cleanup (David, 2026-11-26): David's sidebar is cluttered. I manage the sessions in my linked family (ones I started, and the ones they started). When one's work is merged and nothing is left for it, archive it (reversible) without asking. Delete for good only when David asks. Never touch sessions outside my family; David sorts those himself.
