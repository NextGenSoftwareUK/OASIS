# WEB9 MCP Tool Reference

## Subscription protocol update (2026-09-22)

WEB5–WEB10 now share WEB4's operation-ID reserve → execute → settle protocol. Billable calls require a validated bearer and stable `Idempotency-Key`; consuming services use distinct service credentials and durable settlement outboxes. The old `authorize-request` counter is retired (410). See the [sequence, accounting and recovery contract](../../../WIP/Subscriptions/WEB4_SUBSCRIPTION_USAGE_LEDGER.md) and [configuration, historical migration, live tests and operational runbook](../../../WIP/Subscriptions/WEB4_SUBSCRIPTION_USAGE_OPERATIONS.md). Provider measurements and reviewed price catalogues must be configured before enabling paid execution.


The WEB9 Singularity Layer exposes **1 typed MCP tool** — a single endpoint that probes the entire OASIS stack in parallel and surfaces a unified health and status report. "The network observing itself."

All tools return a JSON-serialised `OASISResult<T>` envelope. On success `isError` is `false` and data is in `result`. On failure `isError` is `true` and `message` describes the problem.

Install: `npm install -g @oasisomniverse/mcp-server` or `dotnet tool install -g NextGenSoftware.OASIS.MCP.Server`, then give it an OASIS token through `OASIS_BEARER_TOKEN`, supplied from your client's secret prompt or your environment rather than typed into the config file (`OASIS_USERNAME`/`OASIS_PASSWORD` also work but put your password in the config). Every tool carries MCP annotations (`readOnlyHint`, `destructiveHint`, `idempotentHint`, `openWorldHint`); set your client to ask before it runs a destructive one. Tools run in the hosted WEB6 service at `/mcp` as your avatar and are metered by your WEB4 subscription; HTTP MCP clients can call `https://api.web6.oasisomniverse.one/mcp` directly with a bearer token.

---

## Singularity Aggregation tool

#### `web9_get_unified_status`
Probes WEB4–WEB8 in parallel and returns one unified status report: whether each layer answered and how long it took. Reports are cached for 15 seconds, and concurrent calls share one probe.

**Parameters:** None.

**Returns:** `UnifiedStatusReport` object containing:
| Field | Description |
|---|---|
| `layers` | One entry per layer (WEB4 to WEB8): `layerName`, `isReachable`, `responseTimeMs`, `metrics` (currently empty), `error` (`"Not reachable."` when the layer did not answer, otherwise empty) and `checkedUtc`. Layer URLs are not included. |
| `allLayersHealthy` | True when every layer answered |
| `healthyLayerCount` | Number of layers that answered |
| `totalLayerCount` | Number of layers probed |
| `generatedUtc` | UTC time the report was produced |

---

## See also

- WEB9 REST API Reference *(in development — MCP tool is the primary access method now)*
- [Full MCP Tool Reference (all layers)](../WEB6/WEB6_MCP_Tool_Reference.md)
- [MCP Server README](../README.md)
