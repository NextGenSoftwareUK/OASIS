# WEB8 MCP Tool Reference

## Subscription protocol update (2026-09-22)

WEB5–WEB10 now share WEB4's operation-ID reserve → execute → settle protocol. Billable calls require a validated bearer and stable `Idempotency-Key`; consuming services use distinct service credentials and durable settlement outboxes. The old `authorize-request` counter is retired (410). See the [sequence, accounting and recovery contract](../../../WIP/Subscriptions/WEB4_SUBSCRIPTION_USAGE_LEDGER.md) and [configuration, historical migration, live tests and operational runbook](../../../WIP/Subscriptions/WEB4_SUBSCRIPTION_USAGE_OPERATIONS.md). Provider measurements and reviewed price catalogues must be configured before enabling paid execution.


The WEB8 Galactic Mesh Layer exposes **8 typed MCP tools** covering distributed mesh node registration, routing, message relay, and protocol translation. The tools call the WEB8 managers directly inside the hosted WEB6 MCP service, so each call is one metered request with no extra HTTP hop.

All tools return a JSON-serialised `OASISResult<T>` envelope (or a raw JSON string for translation tools). On success `isError` is `false` and data is in `result`. On failure `isError` is `true` and `message` describes the problem.

Install: `npm install -g @oasisomniverse/mcp-server` or `dotnet tool install -g NextGenSoftware.OASIS.MCP.Server`, then give it an OASIS token through `OASIS_BEARER_TOKEN`, supplied from your client's secret prompt or your environment rather than typed into the config file (`OASIS_USERNAME`/`OASIS_PASSWORD` also work but put your password in the config). Every tool carries MCP annotations (`readOnlyHint`, `destructiveHint`, `idempotentHint`, `openWorldHint`); set your client to ask before it runs a destructive one. Tools run in the hosted WEB6 service at `/mcp` as your avatar and are metered by your WEB4 subscription; HTTP MCP clients can call `https://api.web6.oasisomniverse.one/mcp` directly with a bearer token.

---

## Galactic Mesh tools

Every tool acts as the signed-in MCP caller: there is no avatar id parameter. A node belongs to the avatar that registered it; only that avatar can send heartbeats for it, add links from it or send messages from it. A node stored without an owner belongs to nobody.

#### `web8_register_node`
Registers a node in the galactic mesh — any externally reachable system that can accept a relayed message at an HTTP endpoint.

**Parameters:**
| Name | Type | Required | Description |
|---|---|---|---|
| `node` | object | yes | JSON `GalacticNode` object (fields: `name` up to 100 characters, `type`, `endpointUrl` an absolute https URL up to 2048 characters, `isSovereign`); any `ownerAvatarId` sent is replaced by the caller |

**Returns:** Registered `GalacticNode` with assigned `nodeId`.

---

#### `web8_get_nodes`
Lists every node currently registered in the mesh.

**Parameters:** none.

**Returns:** Array of `GalacticNode` objects. Other owners' nodes come without `endpointUrl` and `ownerAvatarId`.

---

#### `web8_add_link`
Declares a weighted link from one of the caller's nodes (A) to node B, carrying its measured latency for shortest-path routing. The reverse link is added too when the caller also owns node B.

**Parameters:**
| Name | Type | Required | Description |
|---|---|---|---|
| `nodeAId` | string (GUID) | yes | The caller's node the link starts from |
| `nodeBId` | string (GUID) | yes | Second node |
| `latencyMs` | double | no | Link latency in ms, greater than 0 and at most 60000 (default 50) |

**Returns:** Created mesh link object.

---

#### `web8_heartbeat`
Records a heartbeat for one of the caller's nodes, keeping it inside the liveness window so routing continues to consider it healthy.

**Parameters:**
| Name | Type | Required | Description |
|---|---|---|---|
| `nodeId` | string (GUID) | yes | Node sending the heartbeat |

**Returns:** Updated node liveness timestamp.

---

#### `web8_compute_route`
Computes the shortest (lowest cumulative latency) path between two nodes via Dijkstra's algorithm. Automatically excludes any node outside its liveness window (self-healing routing).

**Parameters:**
| Name | Type | Required | Description |
|---|---|---|---|
| `sourceNodeId` | string (GUID) | yes | Starting node |
| `destinationNodeId` | string (GUID) | yes | Destination node |

**Returns:** Ordered array of `GalacticNode` objects forming the optimal route, plus total latency.

---

#### `web8_send_message`
Routes and relays a message from one of the caller's nodes hop-by-hop to its destination via real HTTPS forwarding (no redirects, 10 second timeout). Self-heals around failed/stale nodes by excluding them and recomputing the route.

**Parameters:**
| Name | Type | Required | Description |
|---|---|---|---|
| `message` | object | yes | JSON `MeshMessage` object (fields: `sourceNodeId`, `destinationNodeId`, `payload` up to 65536 characters, `ttl` 1 to 32) |

**Returns:** Delivery confirmation with route taken and any nodes that were bypassed.

---

## Protocol Bridge tools

#### `web8_translate_inbound`
Translates an external system's raw payload into the unified `MeshMessage` envelope. Supports Json, FormUrlEncoded, and PlainText formats.

**Parameters:**
| Name | Type | Required | Description |
|---|---|---|---|
| `rawPayload` | string | yes | Raw inbound payload string |
| `format` | string | yes | `Json`, `FormUrlEncoded`, or `PlainText` |
| `sourceNodeId` | string (GUID) | yes | Node the payload arrived from |
| `destinationNodeId` | string (GUID) | yes | Intended destination node |

**Returns:** JSON `MeshMessage` object ready for mesh routing.

---

#### `web8_translate_outbound`
Translates a `MeshMessage`'s payload back into a target external wire format.

**Parameters:**
| Name | Type | Required | Description |
|---|---|---|---|
| `message` | object | yes | JSON `MeshMessage` to translate |
| `targetFormat` | string | yes | `Json`, `FormUrlEncoded`, or `PlainText` |

**Returns:** String in the requested target format.

---

## See also

- WEB8 REST API Reference *(in development — MCP tools are the primary access method now)*
- [Full MCP Tool Reference (all layers)](../WEB6/WEB6_MCP_Tool_Reference.md)
- [MCP Server README](../README.md)
