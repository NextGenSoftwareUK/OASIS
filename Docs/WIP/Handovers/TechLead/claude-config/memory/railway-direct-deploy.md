---
name: railway-direct-deploy
description: "Production releases deploy directly via the Railway API (serviceInstanceDeployV2), not the gated GitHub release"
metadata:
  node_type: memory
  type: feedback
  originSessionId: 90f1dde4-e101-4ac5-8c00-d4786bbfff76
  modified: 2026-12-02T00:39:19.710Z
---

David (2026-12-01): deploy production directly via the Railway GraphQL API from now on. Don't wait on the "Gated Railway release" workflow; its environment-scoped Railway token secrets were never set.

**Why:** David wants releases out fast to cut Railway costs. He thought direct deploy was already the default.

**How to apply:** After Development is promoted to master and master's CI passes, call `serviceInstanceDeployV2(serviceId, environmentId, commitSha: <master HEAD>)` for WEB4–WEB10 in production (env 86de55b2-51e3-4c83-ae6b-806d554349cc), using the token in ~/.railway/config.json. Then check each deployment reaches SUCCESS and boots cleanly. Releasing still needs David's go-ahead for that release. When merging Development into master, keep master's `.gitmodules` (submodules must track `main`); prefer the promote-development-to-master workflow. See [[cosmic-all-providers-goal]] for the Railway IDs.
