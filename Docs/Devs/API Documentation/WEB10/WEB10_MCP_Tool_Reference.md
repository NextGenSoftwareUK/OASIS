# WEB10 MCP Tool Reference

## Subscription protocol update (2026-09-22)

WEB5–WEB10 now share WEB4's operation-ID reserve → execute → settle protocol. Billable calls require a validated bearer and stable `Idempotency-Key`; consuming services use distinct service credentials and durable settlement outboxes. The old `authorize-request` counter is retired (410). See the [sequence, accounting and recovery contract](../../../WIP/Subscriptions/WEB4_SUBSCRIPTION_USAGE_LEDGER.md) and [configuration, historical migration, live tests and operational runbook](../../../WIP/Subscriptions/WEB4_SUBSCRIPTION_USAGE_OPERATIONS.md). Provider measurements and reviewed price catalogues must be configured before enabling paid execution.


The WEB10 Source Layer exposes **1 typed MCP tool** — the root identity and ontological foundation of the entire OASIS stack. WEB10 = WEB0: the beginning and the end, queryable as one real endpoint.

All tools return a JSON-serialised `OASISResult<T>` envelope. On success `isError` is `false` and data is in `result`. On failure `isError` is `true` and `message` describes the problem.

Install: `npm install -g @oasisomniverse/mcp-server` or `dotnet tool install -g NextGenSoftware.OASIS.MCP.Server`, then give it an OASIS token through `OASIS_BEARER_TOKEN`, supplied from your client's secret prompt or your environment rather than typed into the config file (`OASIS_USERNAME`/`OASIS_PASSWORD` also work but put your password in the config). Every tool carries MCP annotations (`readOnlyHint`, `destructiveHint`, `idempotentHint`, `openWorldHint`); set your client to ask before it runs a destructive one. Tools run in the hosted WEB6 service at `/mcp` as your avatar and are metered by your WEB4 subscription; HTTP MCP clients can call `https://api.web6.oasisomniverse.one/mcp` directly with a bearer token.

---

## Source tool

#### `web10_get_source`
Returns the foundational OASIS runtime/version identity (the Alpha) together with WEB9's live unified status across WEB4–WEB8 (the Omega). WEB10 = WEB0 as one real, queryable endpoint.

**Parameters:** None.

**Returns:** `SourceReport` object containing:
| Field | Description |
|---|---|
| `oasisRuntimeVersion` | Runtime version of the OASIS stack |
| `oasisApiVersion` | OASIS API version |
| `starApiVersion` | STAR API version |
| `unifiedStatus` | The WEB9 `UnifiedStatusReport` (layers WEB4–WEB8, without layer URLs; see the WEB9 reference) |
| `generatedUtc` | UTC time the report was produced |

**Example use:**
```
Use the web10_get_source tool to get the current OASIS stack version and full health status.
```

---

## See also

- WEB10 REST API Reference *(in development — MCP tool is the primary access method now)*
- [Full MCP Tool Reference (all layers)](../WEB6/WEB6_MCP_Tool_Reference.md)
- [WEB9 MCP Tool Reference](../WEB9/WEB9_MCP_Tool_Reference.md)
- [MCP Server README](../README.md)
