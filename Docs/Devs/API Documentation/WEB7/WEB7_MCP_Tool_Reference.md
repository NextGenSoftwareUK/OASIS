# WEB7 MCP Tool Reference

## Subscription protocol update (2026-09-22)

WEB5–WEB10 now share WEB4's operation-ID reserve → execute → settle protocol. Billable calls require a validated bearer and stable `Idempotency-Key`; consuming services use distinct service credentials and durable settlement outboxes. The old `authorize-request` counter is retired (410). See the [sequence, accounting and recovery contract](../../../WIP/Subscriptions/WEB4_SUBSCRIPTION_USAGE_LEDGER.md) and [configuration, historical migration, live tests and operational runbook](../../../WIP/Subscriptions/WEB4_SUBSCRIPTION_USAGE_OPERATIONS.md). Provider measurements and reviewed price catalogues must be configured before enabling paid execution.


The WEB7 Symbiosis Layer exposes **7 typed MCP tools** covering non-invasive bio-signal session management and collective consciousness spaces. The tools call the WEB7 managers directly inside the hosted WEB6 MCP service, so each call is one metered request with no extra HTTP hop.

Every tool acts as the signed-in MCP caller: there is no avatar id parameter. Sessions belong to the avatar that started them and spaces to their creator and members; another avatar's session or space is reported as not found, and a space's participant session ids are shown to its creator only.

All tools return a JSON-serialised `OASISResult<T>` envelope. On success `isError` is `false` and the data is in `result`. On failure `isError` is `true` and `message` describes the problem.

Install: `npm install -g @oasisomniverse/mcp-server` or `dotnet tool install -g NextGenSoftware.OASIS.MCP.Server`, then give it an OASIS token through `OASIS_BEARER_TOKEN`, supplied from your client's secret prompt or your environment rather than typed into the config file (`OASIS_USERNAME`/`OASIS_PASSWORD` also work but put your password in the config). Every tool carries MCP annotations (`readOnlyHint`, `destructiveHint`, `idempotentHint`, `openWorldHint`); set your client to ask before it runs a destructive one. Tools run in the hosted WEB6 service at `/mcp` as your avatar and are metered by your WEB4 subscription; HTTP MCP clients can call `https://api.web6.oasisomniverse.one/mcp` directly with a bearer token.

---

## Symbiosis Session tools

#### `web7_start_session`
Starts a new WEB7 symbiosis session. The connection is always voluntary — `consentGranted` must be explicitly `true` or the call is rejected.

**Parameters:**
| Name | Type | Required | Description |
|---|---|---|---|
| `consentGranted` | bool | yes | Must be `true` — enforces the Borg-Free pledge |
| `retention` | string | no | `Ephemeral` (default), `SessionScoped` or `Permanent`. Ephemeral never stores signal-derived data: the latest state is held in memory while the session is active |

**Returns:** Session object with `sessionId`, `state`, and `consentGranted`.

---

#### `web7_submit_signals`
Submits a batch of raw bio-signal samples for an active consenting session. Accepts EEG, HRV, GSR, EyeTracking, and VocalHarmonics channels. Rejects any channel name implying an invasive/implanted source.

**Parameters:**
| Name | Type | Required | Description |
|---|---|---|---|
| `sessionId` | string (GUID) | yes | Active session id returned by `web7_start_session` |
| `samples` | array | yes | JSON array of at most 32 `BioSignalSample` objects (fields: `signalType`, `channel`, `sampleRateHz`, `values` with at most 8192 finite numbers, `capturedUtc`) |

**Returns:** Freshly computed `IntentionState` (focus, arousal, emotional valence, cognitive load) derived via real FFT/HRV/GSR DSP.

---

#### `web7_end_session`
Ends a symbiosis session. With Ephemeral retention (the default) no signal-derived data was ever stored, and the state held in memory is dropped. That state is also dropped after an hour without a signal or when the service restarts, and each service instance holds its own.

**Parameters:**
| Name | Type | Required | Description |
|---|---|---|---|
| `sessionId` | string (GUID) | yes | Session to end |

**Returns:** Confirmation with final session state.

---

#### `web7_get_session`
Gets a symbiosis session's current state including its last computed intention state.

**Parameters:**
| Name | Type | Required | Description |
|---|---|---|---|
| `sessionId` | string (GUID) | yes | Session to query |

**Returns:** Full session object including `intentionState`, `state`, and `retentionMode`.

---

## Collective Consciousness tools

#### `web7_create_space`
Creates a collective consciousness space — a shared intention field where multiple consenting sessions co-create.

**Parameters:**
| Name | Type | Required | Description |
|---|---|---|---|
| `name` | string | yes | Human-readable name for the space (1 to 200 characters) |

**Returns:** Space object with `spaceId` and `name`.

---

#### `web7_join_space`
Joins a consenting symbiosis session to a collective consciousness space. Only sessions with valid consent can join.

**Parameters:**
| Name | Type | Required | Description |
|---|---|---|---|
| `spaceId` | string (GUID) | yes | Target space |
| `sessionId` | string (GUID) | yes | Active consenting session to join |

**Returns:** Updated space membership list.

---

#### `web7_get_aggregate_field`
Recomputes and returns the aggregate (mean) intention field across every participating session in a collective consciousness space. Never returns any individual's raw signal — privacy is enforced at this boundary.

**Parameters:**
| Name | Type | Required | Description |
|---|---|---|---|
| `spaceId` | string (GUID) | yes | Space to aggregate |

**Returns:** `AggregateIntentionField` with mean focus, arousal, valence, and cognitive load across all participants.

---

## See also

- WEB7 REST API Reference *(in development — MCP tools are the primary access method now)*
- [Full MCP Tool Reference (all layers)](../WEB6/WEB6_MCP_Tool_Reference.md)
- [MCP Server README](../README.md)
