# WEB9 MCP Tool Reference

## Subscription protocol update (2026-09-22)

WEB5–WEB10 now share WEB4's operation-ID reserve → execute → settle protocol. Billable calls require a validated bearer and stable `Idempotency-Key`; consuming services use distinct service credentials and durable settlement outboxes. The old `authorize-request` counter is retired (410). See the [sequence, accounting and recovery contract](../../../WIP/Subscriptions/WEB4_SUBSCRIPTION_USAGE_LEDGER.md) and [configuration, historical migration, live tests and operational runbook](../../../WIP/Subscriptions/WEB4_SUBSCRIPTION_USAGE_OPERATIONS.md). Provider measurements and reviewed price catalogues must be configured before enabling paid execution.


The WEB9 Singularity Layer exposes **1 typed MCP tool** — a single endpoint that probes the entire OASIS stack in parallel and surfaces a unified health and status report. "The network observing itself."

All tools return a JSON-serialised `OASISResult<T>` envelope. On success `isError` is `false` and data is in `result`. On failure `isError` is `true` and `message` describes the problem.

Install: `npm install -g @oasisomniverse/mcp-server` or `dotnet tool install -g NextGenSoftware.OASIS.MCP.Server`, then give it an OASIS token through `OASIS_BEARER_TOKEN`, supplied from your client's secret prompt or your environment rather than typed into the config file (`OASIS_USERNAME`/`OASIS_PASSWORD` also work but put your password in the config). Every tool carries MCP annotations (`readOnlyHint`, `destructiveHint`, `idempotentHint`, `openWorldHint`); set your client to ask before it runs a destructive one. Tools run in the hosted WEB6 service at `/mcp` as your avatar and are metered by your WEB4 subscription; HTTP MCP clients can call `https://api.web6.oasisomniverse.one/mcp` directly with a bearer token.

---

## Singularity Aggregation tool

#### `web9_get_unified_status`
Probes WEB4–WEB8 in parallel and returns one unified status report. This is the Singularity Layer made literal: real cross-service health aggregation and live metric collection in a single call.

**Parameters:** None.

**Returns:** `UnifiedStatus` object containing:
| Field | Description |
|---|---|
| `web4Status` | ONODE/OASIS API health (latency, error rate, avatar count) |
| `web5Status` | STAR ODK/STARNET health (holons, missions, quests online) |
| `web6Status` | AI API health (providers live, FAHRN agents registered, memory holons) |
| `web7Status` | Symbiosis layer health (active sessions, spaces) |
| `web8Status` | Galactic mesh health (nodes online, liveness window, routing status) |
| `overallHealth` | Composite wellness score 0–100 |
| `timestamp` | UTC timestamp of the aggregation |

---

## See also

- WEB9 REST API Reference *(in development — MCP tool is the primary access method now)*
- [Full MCP Tool Reference (all layers)](../WEB6/WEB6_MCP_Tool_Reference.md)
- [MCP Server README](../README.md)
