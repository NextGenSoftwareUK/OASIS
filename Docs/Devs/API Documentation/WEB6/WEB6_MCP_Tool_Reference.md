# WEB6 MCP Tool Reference

## Subscription protocol update (2026-09-22)

WEB5–WEB10 now share WEB4's operation-ID reserve → execute → settle protocol. Billable calls require a validated bearer and stable `Idempotency-Key`; consuming services use distinct service credentials and durable settlement outboxes. The old `authorize-request` counter is retired (410). See the [sequence, accounting and recovery contract](../../../WIP/Subscriptions/WEB4_SUBSCRIPTION_USAGE_LEDGER.md) and [configuration, historical migration, live tests and operational runbook](../../../WIP/Subscriptions/WEB4_SUBSCRIPTION_USAGE_OPERATIONS.md). Provider measurements and reviewed price catalogues must be configured before enabling paid execution.


The OASIS MCP Server exposes **514 callable typed tools** covering WEB4 through WEB10. They run in the hosted WEB6 service at `/mcp` as the calling avatar and are metered through the WEB4 subscription ledger. This guide provides detailed examples and parameter guidance for the major tool families. The [generated complete command catalog](MCP_TOOL_CATALOG.md) lists every registered command and its source description.

All tools return a JSON-serialised `OASISResult<T>` envelope. On success, `isError` is `false` and the data is in `result`. On failure, `isError` is `true` and `message` describes the problem.

MCP callers are already signed in by their bearer token, so there is no sign-in tool. Results never carry passwords, session or access tokens, second sign-in step secrets or recovery codes, private keys or recovery phrases (also inside an error body a gateway relays), and the `web<n>_api_call` gateways cannot reach the sign-in, token, second sign-in step or private-key routes and never follow a redirect; wallet private keys stay available to their owner through the WEB4 REST API only. Tools that record a session take its IP address from your connection, never from an argument.

Install: `npm install -g @oasisomniverse/mcp-server` or `dotnet tool install -g NextGenSoftware.OASIS.MCP.Server`, then give it an OASIS token through `OASIS_BEARER_TOKEN`, supplied from your client's secret prompt or your environment rather than typed into the config file (`OASIS_USERNAME`/`OASIS_PASSWORD` also work but put your password in the config). Every tool carries MCP annotations (`readOnlyHint`, `destructiveHint`, `idempotentHint`, `openWorldHint`); set your client to ask before it runs a destructive one. Tools run in the hosted WEB6 service at `/mcp` as your avatar and are metered by your WEB4 subscription; HTTP MCP clients can call `https://api.web6.oasisomniverse.one/mcp` directly with a bearer token.

---

## WEB4 — Identity, Karma, NFTs, Wallets

### Avatar tools

#### `web4_avatar_register`
Register a new OASIS avatar. Anyone can register a `User` avatar. Only an authenticated Wizard can register a `Wizard` avatar, and `System` avatars cannot be registered through any API (the OASIS creates its own system account at boot). Any other request is refused with error code `AVATAR_REGISTRATION_TYPE_FORBIDDEN`.

**Parameters:**
| Name | Type | Required | Description |
|---|---|---|---|
| `username` | string | yes | Unique username |
| `email` | string | yes | Email address |
| `password` | string | yes | Password (hashed server-side) |
| `firstName` | string | no | First name |
| `lastName` | string | no | Last name |
| `avatarType` | string | no | `User` (default) or `Wizard` (Wizard callers only) |

**Returns:** The created avatar object including its assigned GUID.

---

#### `web4_avatar_load_by_id`
Load an avatar by GUID.

**Parameters:** `id` (string, GUID)

---

#### `web4_avatar_load_by_email`
Load an avatar by email address.

**Parameters:** `email` (string)

---

#### `web4_avatar_load_by_username`
Load an avatar by username.

**Parameters:** `username` (string)

---

#### `web4_avatar_load_all`
Load all registered avatars. Admin/server-side use.

**Parameters:** none

---

#### `web4_avatar_save`
Create or update an avatar. Pass the full avatar JSON.

**Parameters:**
| Name | Type | Required | Description |
|---|---|---|---|
| `avatarJson` | string | yes | JSON with avatar fields. Omit `Id` for create; include for update. |
| `avatarId` | string | no | Caller's avatar ID for auth context |

---

#### `web4_avatar_delete`
Soft-delete an avatar by ID.

**Parameters:** `id` (string, GUID), `softDelete` (bool, default true)

---

### Karma tools

#### `web4_karma_get`
Get an avatar's current karma total.

**Parameters:** `avatarId` (string, GUID)

**Returns:** `{ "karmaTotal": 1240 }`

---

#### `web4_karma_add`
Add karma for a positive action.

**Parameters:**
| Name | Type | Required | Description |
|---|---|---|---|
| `avatarId` | string | yes | Target avatar |
| `karmaType` | string | yes | Type of positive action |
| `karmaSourceTitle` | string | no | What generated the karma |
| `karmaSourceDesc` | string | no | Description |

---

#### `web4_karma_deduct`
Deduct karma for a negative action.

**Parameters:** same shape as `web4_karma_add` but deducts.

---

#### `web4_karma_get_history`
Get the full karma transaction history for an avatar.

**Parameters:** `avatarId` (string, GUID)

---

#### `web4_karma_get_stats`
Get karma statistics and leaderboard rankings.

**Parameters:** `avatarId` (string, GUID, optional — omit for global stats)

---

### Holon tools

#### `web4_holon_load`
Load a holon by ID.

**Parameters:** `holonId` (string, GUID)

---

#### `web4_holon_save`
Create or update a holon. Pass holonJson with `HolonType`, `Name`, `Description`, and `MetaData`.

**Parameters:** `holonJson` (string), `avatarId` (string, optional)

---

#### `web4_holon_delete`
Delete a holon.

**Parameters:** `holonId` (string, GUID)

---

#### `web4_holon_search`
Search holons by name or type.

**Parameters:** `searchTerm` (string), `holonType` (string, optional)

---

### NFT tools

#### `web4_nft_load`
Load an NFT by ID.

**Parameters:** `nftId` (string, GUID)

---

#### `web4_nft_load_all_for_avatar`
List all NFTs owned by an avatar.

**Parameters:** `avatarId` (string, GUID)

---

#### `web4_nft_mint`
Mint a new NFT.

**Parameters:** `mintNftJson` (string) ��� JSON with `Name`, `Description`, `ImageUrl`, `MetaData`, `ProviderType`

---

#### `web4_nft_send`
Transfer an NFT to another avatar.

**Parameters:** `nftId` (string, GUID), `toAvatarId` (string, GUID)

---

#### `web4_nft_delete`
Delete a Web4 NFT you created (a Wizard can delete any). The check runs before anything changes: no child Web3 NFT is deleted or burnt for an NFT you may not delete. A refusal has error code `OWNERSHIP_FORBIDDEN`.

**Parameters:** `nftId` (string, GUID)

---

#### `web4_nft_collection_load`
Load an NFT collection by ID.

**Parameters:** `collectionId` (string, GUID)

---

#### `web4_nft_collection_load_all_for_avatar`
List all NFT collections for an avatar.

**Parameters:** `avatarId` (string, GUID)

---

### Geo NFT tools

#### `web4_geo_nft_mint_and_place`
Mint an NFT and place it at a geographic coordinate (for AR/geo-caching).

**Parameters:** `mintAndPlaceNftJson` (string) — JSON with `Name`, `Description`, `Lat`, `Long`, `ProviderType`

---

#### `web4_geo_nft_load`
Load a geo-placed NFT by ID.

**Parameters:** `nftId` (string, GUID)

---

#### `web4_geo_nft_load_all_for_avatar`
List all geo NFTs owned by an avatar.

**Parameters:** `avatarId` (string, GUID)

---

#### `web4_geo_nft_load_near_location`
Find geo NFTs within a radius of a coordinate.

**Parameters:** `lat` (float), `long` (float), `radiusKm` (float, default 1.0)

---

#### `web4_geo_nft_delete`
Delete a geo NFT you created (a Wizard can delete any). As with `web4_nft_delete`, nothing is deleted or burnt unless the check passes.

**Parameters:** `nftId` (string, GUID)

---

### Wallet tools

#### `web4_wallet_get_total_balance`
Get total wallet balance across all chains for an avatar.

**Parameters:** `avatarId` (string, GUID)

---

#### `web4_wallet_load_provider_wallets`
List wallets per provider/chain.

**Parameters:** `avatarId` (string, GUID), `providerType` (string, optional)

---

#### `web4_wallet_create`
Create a new wallet for an avatar.

**Parameters:** `avatarId` (string, GUID), `providerType` (string)

---

## WEB5 — Quests, Missions, OAPPs, Holons

> **Download and install tools on the hosted server.** Every `web5_*_download` and `web5_*_download_and_install` tool
> writes a package to a folder on the machine that runs the MCP server. The hosted OASIS MCP server never writes to, or
> installs into, a folder a caller names, so there these tools always return an error (`IsError: true`). Get a package's
> file from the STAR API (`GET /api/starnet/{type}/{id}/package`), and download or install it with the STAR CLI on your
> own machine. A self-hosted MCP server that runs for one user on their own machine is not affected.

### Quest tools

#### `web5_quest_load`
Load a quest by ID.

**Parameters:** `questId` (string, GUID)

---

#### `web5_quest_load_all_for_avatar`
List all quests for an avatar.

**Parameters:** `avatarId` (string, GUID)

---

#### `web5_quest_search`
Search quests by keyword.

**Parameters:** `searchTerm` (string)

---

#### `web5_quest_start`
Start a quest for an avatar.

**Parameters:** `questId` (string, GUID), `avatarId` (string, GUID)

---

#### `web5_quest_complete_objective`
Mark a quest objective complete.

**Parameters:** `questId` (string, GUID), `objectiveId` (string, GUID), `avatarId` (string, GUID)

---

#### `web5_quest_complete`
Complete a quest.

**Parameters:** `questId` (string, GUID), `avatarId` (string, GUID)

---

### Mission tools

#### `web5_mission_load` · `web5_mission_load_all_for_avatar` · `web5_mission_search`
Same pattern as quests.

#### `web5_mission_complete`
Complete a mission.

**Parameters:** `missionId` (string, GUID), `avatarId` (string, GUID)

---

#### `web5_mission_get_leaderboard`
Get the leaderboard for a mission.

**Parameters:** `missionId` (string, GUID)

---

#### `web5_mission_get_rewards`
Get rewards for completing a mission.

**Parameters:** `missionId` (string, GUID)

---

#### `web5_mission_get_stats`
Get mission statistics.

**Parameters:** `missionId` (string, GUID)

---

### OAPP tools

#### `web5_oapp_load` · `web5_oapp_load_all_for_avatar` · `web5_oapp_search`
Load, list, or search OAPPs.

#### `web5_oapp_download`
Download an OAPP. Always returns an error on the hosted server (see the note at the start of WEB5).

**Parameters:** `oappId` (string, GUID), `avatarId` (string, GUID)

---

#### `web5_oapp_download_and_install`
Download and install an OAPP in one step. Always returns an error on the hosted server (see the note at the start of WEB5).

**Parameters:** `oappId` (string, GUID), `avatarId` (string, GUID)

---

#### `web5_oapp_activate` · `web5_oapp_deactivate`
Activate or deactivate an installed OAPP.

**Parameters:** `oappId` (string, GUID), `avatarId` (string, GUID)

---

#### `web5_oapp_is_installed`
Check if an OAPP is installed for an avatar.

**Parameters:** `oappId` (string, GUID), `avatarId` (string, GUID)

**Returns:** `{ "installed": true }`

---

#### `web5_oapp_list_installed`
List all installed OAPPs for an avatar.

**Parameters:** `avatarId` (string, GUID)

---

### Holon & Celestial Body tools (WEB5)

`web5_holon_load`, `web5_holon_load_all_for_avatar`, `web5_holon_search`, `web5_holon_download`, `web5_holon_download_and_install` — same pattern as WEB4 holon tools but operating on STAR holons.

`web5_celestial_body_load`, `web5_celestial_body_load_all_for_avatar`, `web5_celestial_body_search`, `web5_celestial_body_download` — celestial bodies in the STAR ODK universe.

---

## WEB6 — AI, FAHRN, BRAID, Memory, Orchestration

### AI Completion & Embeddings

#### `web6_complete`
Unified AI completion — routes to 98 providers with auto failover.

**Parameters:**
| Name | Type | Required | Description |
|---|---|---|---|
| `request` | CompletionRequest | yes | Full completion request object |
| `avatarId` | string | no | Avatar ID for key vault lookup |

**CompletionRequest fields:**
- `provider` (string, default `"auto"`)
- `model` (string, default `"auto"`)
- `messages` (array of `{role, content}`)
- `maxTokens` (int)
- `temperature` (float)
- `tools` (array, optional)
- `routing.priority` (`quality`/`latency`/`cost`/`balanced`)
- `externalMemoryProviders` (array of provider names, optional)

---

#### `web6_embed`
Generate text embeddings.

**Parameters:**
| Name | Type | Required | Description |
|---|---|---|---|
| `request` | EmbeddingRequest | yes | `{ texts, provider, model }` |
| `avatarId` | string | no | |

---

#### `web6_generate_image`
Generate an image.

**Parameters:**
| Name | Type | Required | Description |
|---|---|---|---|
| `request` | ImageGenerationRequest | yes | `{ prompt, provider, model, size, quality }` |
| `avatarId` | string | no | |

---

### FAHRN Tools

#### `web6_fahrn_solve`
Full FAHRN pipeline in one call. Recommended entry point.

**Parameters:**
| Name | Type | Required | Description |
|---|---|---|---|
| `request` | FahrnSolveRequest | yes | Problem + budget + mode |
| `avatarId` | string | no | |

**FahrnSolveRequest fields:**
- `problem` (string) — the natural language problem
- `mode` (string, default `"auto"`) — `serial`/`parallel`/`debate`/`voting`/`decomposed`/`auto`
- `maxTotalTokens` (int, optional)
- `maxCostUsd` (decimal, optional)
- `maxTokensPerAgent` (int, optional)
- `budgetExceededBehaviour` (string, default `"stop"`) — `stop` or `best_so_far`
- `externalMemoryProviders` (array, optional)

---

#### `web6_fahrn_register_agent`
Register a new agent in the FAHRN network. **Wizard only:** agents are shared records that steer every avatar's dispatches. Scores are clamped to 0-1 and a score that is not a number is refused.

**Parameters:** `config` (AgentHolonConfig), `avatarId` (string, optional)

---

#### `web6_fahrn_get_agents`
List all registered FAHRN agents.

**Parameters:** `avatarId` (string, optional)

---

#### `web6_fahrn_seed_openserv_agents`
Auto-seed the agent registry from the OpenSERV SERV catalogue. **Wizard only.**

**Parameters:** `avatarId` (string, optional)

---

#### `web6_fahrn_dispatch`
Dispatch a problem to the agent network with full control.

**Parameters:** `request` (DispatchRequest), `avatarId` (string, optional)

**DispatchRequest fields:**
- `problem`, `taskType`, `mode`
- `eligibleAgentIds` (array, optional — omit for all agents)
- `maxTotalTokens`, `maxCostUsd`, `maxTokensPerAgent`
- `budgetExceededBehaviour`
- `votingStrategy` (`majority`/`unanimous`/`weighted`)
- `minVotingAgents` (int)
- `externalMemoryProviders` (array)

---

#### `web6_fahrn_get_agent_skill`
Get your own current SkillOpt skill document for an agent and task category. Skills are kept per avatar and agent on a
record you own; the agent must be a registered FAHRN agent or a holon you created.

**Parameters:** `agentId` (string, GUID), `taskCategory` (string), `avatarId` (string, optional)

---

#### `web6_fahrn_evolve_agent_skill`
Run a SkillOpt epoch to improve your own skill document for an agent (the same agent rule applies).

**Parameters:** `agentId` (string, GUID), `taskCategory` (string), `avatarId` (string, optional)

---

### Holonic BRAID Tools

#### `web6_braid_find_graph`
Look up the reasoning graph that serves you for a task type: your own graph, or else a curated graph a Wizard published.
Another avatar's graph is never returned.

**Parameters:** `taskType` (string), `avatarId` (string, optional)

---

#### `web6_braid_save_graph`
Store a Mermaid reasoning graph (at most 8000 characters) as your own graph. Graph text reaches models only inside a
fence it cannot close.

**Parameters:** `taskType` (string), `mermaidDiagram` (string), `generatedByModel` (string), `version` (int, default 1), `avatarId` (string, optional)

---

#### `web6_braid_record_outcome`
Record a solver outcome to update the EMA accuracy score of one of your own graphs.

**Parameters:** `graphHolonId` (string, GUID), `wasAccurate` (bool), `emaAlpha` (number, default 0.2), `avatarId` (string, optional)

---

### Holonic Memory Tools

#### `web6_memory_get_earth_holon`
Get or create the planetary Earth holon.

**Parameters:** `avatarId` (string, optional)

---

#### `web6_memory_get_or_create_holon`
Get or create a holon at a given level.

**Parameters:** `level` (string), `name` (string), `parentHolonId` (string, GUID), `avatarId` (string, optional)

**`level` values:** `Session`, `Agent`, `User`, `Group`, `Neighbourhood`, `District`, `City`, `County`, `Country`, `Continent`

---

#### `web6_memory_set_membrane_rule`
Set the membrane propagation rule for a holon.

**Parameters:** `holonId` (string, GUID), `rule` (MembraneRule object), `avatarId` (string, optional)

**MembraneRule fields:** `fieldsAllowedToPropagate` (array), `anonymisedAggregateOnly` (bool), `triggerCondition` (string)

---

#### `web6_memory_record`
Record a memory item at a holon.

**Parameters:** `holonId` (string, GUID), `item` (HolonicMemoryItem), `avatarId` (string, optional)

**HolonicMemoryItem fields:** `fieldName`, `value`, `tags` (array), `retentionPolicy` (`Ephemeral`/`Session`/`Persistent`/`TimeLimited`), `expiresUtc` (datetime, for TimeLimited)

---

#### `web6_memory_propagate`
Propagate permitted items from a child holon to its parent (single hop).

**Parameters:** `childHolonId` (string, GUID), `avatarId` (string, optional)

---

#### `web6_memory_propagate_up`
Multi-hop upward propagation up the fractal hierarchy.

**Parameters:** `childHolonId` (string, GUID), `levels` (int, default 1), `avatarId` (string, optional)

Pass `levels=2147483647` to propagate all the way to the Earth holon.

---

#### `web6_memory_search`
Keyword search over all memory items in a holon (word overlap; no AI provider call).

**Parameters:**
| Name | Type | Default | Description |
|---|---|---|---|
| `holonId` | string | required | Holon to search |
| `query` | string | required | Search text |
| `topK` | int | 5 | Maximum results |
| `avatarId` | string | — | Optional |

#### `web6_memory_semantic_search`
Semantic search over all memory items in a holon. Embeds the query once and ranks items by cosine similarity to their stored embeddings; metered as one embedding call. Fails if the query cannot be embedded.

**Parameters:**
| Name | Type | Default | Description |
|---|---|---|---|
| `holonId` | string | required | Holon to search |
| `query` | string | required | Natural language query |
| `topK` | int | 5 | Maximum results |
| `embeddingProvider` | string | `"auto"` | `auto`/`openai`/`cohere`/`huggingface` |
| `avatarId` | string | — | Optional |

**Returns:** Array of `{ item, score }` ranked by cosine similarity (keyword overlap fallback when no embeddings stored).

---

#### `web6_memory_list_documents`
List the documents ingested into a holon you own.

**Parameters:** `holonId` (string, GUID)

**Returns:** Array of `{ documentName, totalChunks, shards }`.

#### `web6_memory_delete_document`
Delete one ingested document and its shard holons.

**Parameters:** `holonId` (string, GUID), `documentName` (string)

**Returns:** `false` when there is no document of that name.

---

### External Memory Provider Tools

#### `web6_memory_external_search`
Semantic search of your own memories across the configured external memory providers. A metered provider operation:
while usage metering is on it is refused before anything is sent (the memory providers have no measured receipt adapter).

**Parameters:**
| Name | Type | Required | Description |
|---|---|---|---|
| `query` | string | yes | Search query |
| `avatarId` | string | no | Ignored: the avatar is always the caller |
| `providers` | array | no | Subset of providers; omit for all |
| `topK` | int | no | Max results (default 5) |

**Returns:** Merged, score-ranked results from all queried providers.

---

#### `web6_memory_external_add`
Add one of your own memories to a specific external provider. Metered like `web6_memory_external_search`.

**Parameters:** `provider` (string), `content` (string), `avatarId` (string, optional, ignored)

---

#### `web6_memory_external_list_providers`
List all configured and active external memory providers.

**Parameters:** none

**Returns:** Array of provider name strings. Auto-registered providers (from env vars): Mem0 (`MEM0_API_KEY`), Zep (`ZEP_API_KEY`), Letta (`LETTA_BASE_URL`), LangMem (`LANGMEM_API_KEY`), Graphiti (`GRAPHITI_BASE_URL`), Qdrant (`QDRANT_URL`), Weaviate (`WEAVIATE_URL`).

---

#### `web6_memory_ingest_document`
Chunk a document, embed each chunk, and store only semantically unique chunks into a holonic memory holon (bulk document ingest with semantic deduplication). Chunks with cosine similarity ≥ 0.98 against existing holon items are silently skipped.

**Parameters:**
| Name | Type | Required | Description |
|---|---|---|---|
| `holonId` | string (GUID) | yes | Target holon to store chunks into |
| `content` | string | yes | Full document text to ingest |
| `documentName` | string | no | Human-readable label for this document |
| `chunkTokens` | int | no | Target chunk size in tokens (default 400 ≈ 1600 chars) |
| `overlapTokens` | int | no | Overlap between consecutive chunks (default 50 ≈ 200 chars) |
| `tags` | string[] | no | Tags attached to every stored chunk |
| `retentionPolicy` | string | no | `Persistent` (default), `SessionOnly`, `Expiring` |
| `expiresUtc` | string | no | ISO 8601 expiry (for `Expiring` policy) |
| `avatarId` | string (GUID) | no | Caller avatar (informational; plan and limits come from the bearer token via WEB4) |

**Returns:**
```json
{
  "result": {
    "documentName": "Q3 Report",
    "totalChunks": 24,
    "storedChunks": 18,
    "deduplicatedChunks": 6,
    "chunkFieldNames": ["chunk_0001", "chunk_0002", "..."],
    "errors": []
  }
}
```

---

### Orchestrator Tools

#### `web6_orchestrator_register`
Register an external agent/orchestrator endpoint, owned by you.

**Parameters:** `config` (OrchestratorAdapterConfig), `avatarId` (string, optional)

**OrchestratorAdapterConfig fields:** `name`, `protocol` (MCP/A2A/ACP/ANP/GRPC/GraphQL/Kafka/AMQP/MQTT/HTTP), `endpointUrl`, `agentId`

---

#### `web6_orchestrator_list`
List your own registered orchestrator adapters.

**Parameters:** `avatarId` (string, optional)

---

#### `web6_orchestrator_invoke`
Invoke one of your own registered adapters with a problem.

**Parameters:** `request` (OrchestratorInvokeRequest — `adapterId`, `problem`, `avatarId`), `avatarId` (string, optional)

**Supported `protocol` values:** `MCP`, `A2A`, `ACP`, `ANP`, `LangGraph`, `OpenAIAgents`, `Nostr`, `LangChain`, `AutoGen`, `CrewAI`, `SemanticKernel`, `GRPC`, `GraphQL`, `Kafka`, `AMQP`, `MQTT`, `Webhook`

---

### Utility Tools

#### `web6_ml_classify_task`
Classify a problem string to a FAHRN task category using the in-process ML.NET model. Zero latency.

**Parameters:** `text` (string), `avatarId` (string, optional)

**Returns:** `{ "taskType": "code" }`

---

#### `web6_ml_sentiment`
Sentiment analysis.

**Parameters:** `text` (string), `avatarId` (string, optional)

**Returns:** `{ "sentiment": "Positive" }`

---

#### `web6_list_openserv_models`
List the live OpenSERV SERV model catalogue.

**Parameters:** `avatarId` (string, optional)

---

#### `web6_get_avatar_context`
Get a rich context block for an avatar — karma, quests, OAPPs, Web7 spaces, Web8 nodes.

**Parameters:** `avatarId` (string, GUID)

---

## WEB7 — Symbiosis & Collective Consciousness

#### `web7_start_session`
Start a Web7 symbiosis session.

**Parameters:** `avatarId` (string, GUID), `sessionType` (string)

---

#### `web7_submit_signals`
Submit biometric or consciousness signals to an active session.

**Parameters:** `sessionId` (string), `signals` (object — provider-specific signal map)

---

#### `web7_end_session`
End a Web7 session.

**Parameters:** `sessionId` (string)

---

#### `web7_get_session`
Get session state and aggregated signals.

**Parameters:** `sessionId` (string)

---

#### `web7_create_space`
Create a collective consciousness space.

**Parameters:** `name` (string), `description` (string), `avatarId` (string)

---

#### `web7_join_space`
Join an existing consciousness space.

**Parameters:** `spaceId` (string, GUID), `avatarId` (string, GUID)

---

#### `web7_get_aggregate_field`
Get the aggregate field value for a consciousness space.

**Parameters:** `spaceId` (string, GUID), `fieldName` (string)

---

## WEB8 — Galactic Mesh & Protocol Bridge

#### `web8_register_node`
Register a node in the galactic mesh.

**Parameters:** `node` (MeshNodeConfig — `id`, `name`, `endpointUrl`, `protocols`)

---

#### `web8_get_nodes`
List all nodes in the mesh.

**Parameters:** none

---

#### `web8_add_link`
Add a directed link between two mesh nodes.

**Parameters:** `fromNodeId`, `toNodeId`, `weight` (float, optional)

---

#### `web8_heartbeat`
Send a heartbeat for a node to mark it as active.

**Parameters:** `nodeId` (string, GUID)

---

#### `web8_compute_route`
Compute the optimal route between two nodes.

**Parameters:** `fromNodeId`, `toNodeId`

**Returns:** Array of node IDs representing the shortest path.

---

#### `web8_send_message`
Send a message across the mesh to a target node.

**Parameters:** `toNodeId` (string, GUID), `message` (string), `protocol` (string, optional)

---

#### `web8_translate_inbound`
Translate an inbound message from a foreign protocol to OASIS normalised format.

**Parameters:** `rawMessage` (string), `sourceProtocol` (string)

---

#### `web8_translate_outbound`
Translate an OASIS normalised message to a target protocol's wire format.

**Parameters:** `message` (string), `targetProtocol` (string)

---

## WEB9 — Singularity

#### `web9_get_unified_status`
Get the unified singularity status — aggregate health, coherence, and consciousness metrics across all active OASIS layers.

**Parameters:** none

---

## WEB10 — The Source

#### `web10_get_source`
Access the omniversal source layer — the unified field of all OASIS data, consciousness, and computation.

**Parameters:** none

---

---

## WEB4 — Additional Avatar tools

#### `web4_avatar_verify_email`
Verifies an avatar's email address using the token sent after registration.
**Parameters:** `token` (string)

---

#### `web4_avatar_forgot_password`
Requests a password-reset email for the given avatar email address. The reply is the same whether or not an avatar uses that email, and repeat requests within 2 minutes send nothing new. `returnUrl`, when given, must be an approved reset page (exact URL, no query or fragment); the emailed link works for 1 hour.
**Parameters:** `email` (string), `returnUrl` (string, optional)

---

#### `web4_avatar_validate_reset_token`
Validates a password-reset token from the reset email (checks it has not expired, been used or been replaced). Any unusable token gets the same fixed message.
**Parameters:** `token` (string)

---

#### `web4_avatar_reset_password`
Resets an avatar's password using a valid token from the `web4_avatar_forgot_password` email (the token works once, for 1 hour). The token is the proof: `oldPassword` is optional and ignored. `newPassword` must be at least 6 characters. A successful reset signs out every earlier session.
**Parameters:** `token` (string), `newPassword` (string), `oldPassword` (string, optional, ignored)

---

#### `web4_avatar_change_email`
Starts an email change for the signed-in avatar. Needs the current password. The new address receives a one-time code (valid 1 hour). The reply is the same whether or not the address is already in use.
**Parameters:** `currentPassword` (string), `newEmail` (string)

---

#### `web4_avatar_confirm_email_change`
Confirms the pending email change with the code mailed to the new address. The code works once and expires after 1 hour.
**Parameters:** `code` (string)

---

#### `web4_avatar_change_password`
Changes the signed-in avatar's password. Needs the current password and a sign-in no older than 10 minutes. Signs out every earlier session.
**Parameters:** `currentPassword` (string), `newPassword` (string, at least 6 characters)

---

#### `web4_avatar_load_detail_by_id`
Loads the detailed avatar profile (AvatarDetail) by GUID id.
**Parameters:** `avatarId` (string, GUID)

---

#### `web4_avatar_load_detail_by_email`
Loads the detailed avatar profile by email address.
**Parameters:** `email` (string)

---

#### `web4_avatar_load_detail_by_username`
Loads the detailed avatar profile by username.
**Parameters:** `username` (string)

---

#### `web4_avatar_load_all_details`
Loads the full detailed profile for every avatar in the OASIS network (admin use).
**Parameters:** none

---

#### `web4_avatar_load_all_names`
Loads a flat list of avatar display names.
**Parameters:** `includeUsernames` (bool, default true), `includeIds` (bool, default true)

---

#### `web4_avatar_add_karma`
Adds positive karma to an avatar via AvatarManager. `karmaType` is `KarmaTypePositive` (e.g. `JoinOASIS`), `sourceType` is `KarmaSourceType` (e.g. `API`).
**Parameters:** `avatarId`, `karmaType`, `sourceType`, `title`, `description` (all strings)

---

#### `web4_avatar_remove_karma`
Removes karma from an avatar. `karmaType` is `KarmaTypeNegative` (e.g. `Hacking`).
**Parameters:** `avatarId`, `karmaType`, `sourceType`, `title`, `description` (all strings)

---

#### `web4_avatar_get_portrait_by_id`
Retrieves an avatar's portrait image by GUID id.
**Parameters:** `avatarId` (string, GUID)

---

#### `web4_avatar_get_portrait_by_username`
Retrieves an avatar's portrait image by username.
**Parameters:** `username` (string)

---

#### `web4_avatar_get_portrait_by_email`
Retrieves an avatar's portrait image by email address.
**Parameters:** `email` (string)

---

#### `web4_avatar_upload_portrait`
Uploads or replaces an avatar portrait. Provide at least one of `avatarId`, `username`, or `email`. `imageBase64` is the base-64-encoded image bytes.
**Parameters:** `avatarId` (GUID, optional), `username` (string, optional), `email` (string, optional), `imageBase64` (string)

---

## WEB4 — Chat tools

#### `web4_chat_start_session`
Creates a new chat session with the calling avatar as its first participant. `participantIdsJson` is a JSON array of GUID strings for the other participants.
**Parameters:** `participantIdsJson` (string), `sessionName` (string, optional)
**Returns:** Session id.

---

#### `web4_chat_send_message`
Sends a message as the calling avatar into an existing chat session. The sender is always the caller.
**Parameters:** `sessionId` (string), `message` (string)

---

#### `web4_chat_get_history`
Retrieves paginated message history for a chat session.
**Parameters:** `sessionId` (string), `limit` (int, default 50), `offset` (int, default 0)

---

#### `web4_chat_get_active_sessions`
Lists the calling avatar's active chat sessions. There is no avatar argument.
**Parameters:** none

---

#### `web4_chat_end_session`
Ends and closes a chat session as the calling avatar, who must be a participant.
**Parameters:** `sessionId` (string)

---

## WEB4 — Messaging tools

#### `web4_message_send`
Sends a direct message from the calling avatar to another. The sender is always the caller. `messageType` is a `MessagingType` value (e.g. `Direct`, `Broadcast`).
**Parameters:** `toAvatarId`, `content`, `messageType` (default `Direct`)

---

#### `web4_message_get`
Retrieves the calling avatar's messages, newest first (paginated). There is no avatar argument.
**Parameters:** `limit` (int, default 50), `offset` (int, default 0)

---

#### `web4_message_get_conversation`
Retrieves the conversation thread between the calling avatar and another avatar, newest first (paginated).
**Parameters:** `otherAvatarId` (GUID), `limit` (int, default 50), `offset` (int, default 0)

---

#### `web4_message_mark_read`
Marks a set of messages as read by the calling avatar. `messageIdsJson` is a JSON array of GUID strings.
**Parameters:** `messageIdsJson` (string)

---

#### `web4_notification_get`
Retrieves the calling avatar's notifications, newest first (paginated).
**Parameters:** `limit` (int, default 20), `offset` (int, default 0)

---

#### `web4_notification_mark_read`
Marks a set of the calling avatar's notifications as read. `notificationIdsJson` is a JSON array of GUID strings.
**Parameters:** `notificationIdsJson` (string)

---

## WEB4 — Search

#### `web4_search`
Full cross-entity OASIS search. `searchParamsJson` is a JSON object matching `SearchParams` (fields: `SearchQuery`, `SearchAvatars`, `SearchHolons`, `SearchAll`, etc.).
Runs as the caller: holons the caller may read and other avatars as public directory entries (id, username, names), never
tokens, password hashes or key material. `web4_avatar_search` (Wizard only) runs the same way. `searchOnlyForCurrentAvatar`
defaults to true (only the caller's own records); set it to false to search other avatars and shared holons.

Every tool result that contains an avatar follows the avatar response contract (see the WEB4 Avatar API, "Credentials in
avatar responses"): no password hash, reset or verification token, stored refresh credentials or wallet key material, and
the JWT and refresh token only on the sign-in response that issued them.
**Parameters:** `searchParamsJson` (string)

---

## WEB4 — Social tools

#### `web4_social_get_feed`
Retrieves the aggregated social-media feed from all registered providers for an avatar.
**Parameters:** `avatarId` (string, GUID)

---

#### `web4_social_register_provider`
Registers a social-media provider (e.g. `Twitter`, `Facebook`) for an avatar with an access token. Registering the same provider again replaces the earlier registration.
**Parameters:** `avatarId` (GUID), `providerName` (string), `accessToken` (string), `settingsJson` (JSON object string, optional)

---

#### `web4_social_share_holon`
Shares a holon to social media. `providerIdsJson` is an optional JSON array of provider id strings; omit to share to all registered providers.
**Parameters:** `avatarId` (GUID), `holonId` (GUID), `message` (string), `providerIdsJson` (string, optional)

---

#### `web4_social_get_registered_providers`
Lists all social-media providers registered for an avatar. Access tokens are never returned: `accessToken` is `"********"` when one is stored.
**Parameters:** `avatarId` (string, GUID)

---

## WEB4 — Stats tools

#### `web4_stats_get_avatar`
Gets comprehensive statistics for an avatar (karma, achievements, NFTs, gifts, etc.).
**Parameters:** `avatarId` (string, GUID)

---

#### `web4_stats_get_karma`
Gets karma statistics for an avatar.
**Parameters:** `avatarId` (string, GUID)

---

#### `web4_stats_get_karma_history`
Gets karma transaction history for an avatar.
**Parameters:** `avatarId` (string, GUID), `limit` (int, default 50)

---

#### `web4_stats_get_gift`
Gets gift (item-transfer) statistics for an avatar.
**Parameters:** `avatarId` (string, GUID)

---

#### `web4_stats_get_chat`
Gets chat activity statistics for an avatar.
**Parameters:** `avatarId` (string, GUID)

---

#### `web4_stats_get_key`
Gets cryptographic-key statistics for an avatar.
**Parameters:** `avatarId` (string, GUID)

---

#### `web4_stats_get_leaderboard`
Gets leaderboard statistics for an avatar.
**Parameters:** `avatarId` (string, GUID)

---

#### `web4_stats_get_system`
Gets system-wide OASIS network statistics (total avatars, holons, NFTs, etc.).
**Parameters:** none

---

## WEB4 — Data tools

#### `web4_data_load_all_holons`
Loads every holon of a given type from the OASIS network.
**Parameters:** `holonType` (string, default `All`), `loadChildren` (bool, default true), `recursive` (bool, default true), `maxChildDepth` (int, default 0)

---

#### `web4_data_load_holons_for_parent`
Loads all child holons of a given parent by its GUID id.
**Parameters:** `parentId` (GUID), `holonType` (string, default `All`), `loadChildren` (bool), `recursive` (bool), `maxChildDepth` (int)

---

## WEB4 — Key management tools

#### `web4_key_link_public_key_by_id`
Links a provider public key to an avatar by GUID id. `providerType` is a `ProviderType` enum (e.g. `Ethereum`, `Solana`).
**Parameters:** `walletId` (GUID), `avatarId` (GUID), `providerType` (string), `providerKey` (string), `walletAddress` (string), `walletAddressSegwitP2SH` (string, optional)

---

#### `web4_key_link_public_key_by_username`
Links a provider public key to an avatar by username.
**Parameters:** `walletId` (GUID), `username` (string), `providerType`, `providerKey`, `walletAddress` (strings)

---

#### `web4_key_link_public_key_by_email`
Links a provider public key to an avatar by email address.
**Parameters:** `walletId` (GUID), `email` (string), `providerType`, `providerKey`, `walletAddress` (strings)

---

#### `web4_key_link_private_key_by_id`
Links a provider private key to an avatar by GUID id. The response never contains the key.
**Parameters:** `walletId` (GUID), `avatarId` (GUID), `providerType` (string), `providerPrivateKey` (string)

---

#### `web4_key_link_private_key_by_username`
Links a provider private key to an avatar by username. The response never contains the key.
**Parameters:** `walletId` (GUID), `username` (string), `providerType` (string), `providerPrivateKey` (string)

---

#### `web4_key_generate_and_link_by_id`
Generates a key pair with a wallet address and links the keys to an avatar by GUID id. The response carries the public key and wallet address, never the private key or recovery words.
**Parameters:** `avatarId` (GUID), `providerType` (string)

---

#### `web4_key_generate_and_link_by_username`
Generates a key pair with a wallet address and links it to an avatar by username. The response carries the public key and wallet address, never the private key or recovery words.
**Parameters:** `username` (string), `providerType` (string)

---

#### `web4_key_generate_and_link_by_email`
Generates a key pair with a wallet address and links it to an avatar by email. The response carries the public key and wallet address, never the private key or recovery words.
**Parameters:** `email` (string), `providerType` (string)

---

#### `web4_key_get_unique_storage_key_by_id`
Gets the provider-specific unique storage key for an avatar by GUID id.
**Parameters:** `avatarId` (GUID), `providerType` (string, default `Default`)

---

## WEB5 — Additional Holon tools

#### `web5_holon_load_all`
Loads all holons from STARNET.
**Parameters:** `avatarId` (GUID)

---

#### `web5_holon_publish`
Publishes a holon to STARNET.
**Parameters:** `avatarId` (GUID), `holonId` (GUID)

---

#### `web5_holon_unpublish`
Unpublishes a holon from STARNET.
**Parameters:** `avatarId` (GUID), `holonId` (GUID)

---

#### `web5_holon_delete`
Deletes a holon from STARNET.
**Parameters:** `avatarId` (GUID), `holonId` (GUID)

---

## WEB5 — Chapter tools

#### `web5_chapter_load`
Loads a chapter by GUID id.
**Parameters:** `avatarId` (GUID), `chapterId` (GUID)

---

#### `web5_chapter_load_all_for_avatar`
Lists all chapters for an avatar.
**Parameters:** `avatarId` (GUID)

---

#### `web5_chapter_search`
Searches chapters by keyword.
**Parameters:** `avatarId` (GUID), `searchTerm` (string)

---

#### `web5_chapter_save`
Creates or updates a chapter. `chapterJson` is a JSON chapter object.
**Parameters:** `avatarId` (GUID), `chapterJson` (string)

---

#### `web5_chapter_publish`
Publishes a chapter to STARNET.
**Parameters:** `avatarId` (GUID), `chapterId` (GUID)

---

#### `web5_chapter_download`
Downloads a chapter from STARNET.
**Parameters:** `avatarId` (GUID), `chapterId` (GUID)

---

## WEB5 — GeoHotSpot tools

#### `web5_geo_hotspot_load`
Loads a geo hotspot by GUID id.
**Parameters:** `avatarId` (GUID), `hotspotId` (GUID)

---

#### `web5_geo_hotspot_load_all_for_avatar`
Lists all geo hotspots for an avatar.
**Parameters:** `avatarId` (GUID)

---

#### `web5_geo_hotspot_load_near_location`
Finds geo hotspots within a radius of a coordinate.
**Parameters:** `avatarId` (GUID), `lat` (double), `long` (double), `radiusMetres` (int)

---

#### `web5_geo_hotspot_save`
Creates or updates a geo hotspot.
**Parameters:** `avatarId` (GUID), `hotspotJson` (string)

---

#### `web5_geo_hotspot_delete`
Deletes a geo hotspot.
**Parameters:** `avatarId` (GUID), `hotspotId` (GUID)

---

## WEB5 — Inventory Item tools

#### `web5_inventory_item_load`
Loads an inventory item by GUID id.
**Parameters:** `avatarId` (GUID), `itemId` (GUID)

---

#### `web5_inventory_item_load_all_for_avatar`
Lists all inventory items for an avatar.
**Parameters:** `avatarId` (GUID)

---

#### `web5_inventory_item_search`
Searches inventory items by keyword.
**Parameters:** `avatarId` (GUID), `searchTerm` (string)

---

#### `web5_inventory_item_save`
Creates or updates an inventory item.
**Parameters:** `avatarId` (GUID), `itemJson` (string)

---

#### `web5_inventory_item_delete`
Deletes an inventory item.
**Parameters:** `avatarId` (GUID), `itemId` (GUID)

---

## WEB5 — Library tools

#### `web5_library_load`
Loads a library by GUID id.
**Parameters:** `avatarId` (GUID), `libraryId` (GUID)

---

#### `web5_library_load_all_for_avatar`
Lists all libraries for an avatar.
**Parameters:** `avatarId` (GUID)

---

#### `web5_library_search`
Searches libraries by keyword.
**Parameters:** `avatarId` (GUID), `searchTerm` (string)

---

#### `web5_library_save`
Creates or updates a library.
**Parameters:** `avatarId` (GUID), `libraryJson` (string)

---

#### `web5_library_publish`
Publishes a library to STARNET.
**Parameters:** `avatarId` (GUID), `libraryId` (GUID)

---

#### `web5_library_download`
Downloads a library from STARNET.
**Parameters:** `avatarId` (GUID), `libraryId` (GUID)

---

#### `web5_library_delete`
Deletes a library.
**Parameters:** `avatarId` (GUID), `libraryId` (GUID)

---

## WEB5 — OAPP Template tools

#### `web5_oapp_template_load`
Loads an OAPP template by GUID id.
**Parameters:** `avatarId` (GUID), `templateId` (GUID)

---

#### `web5_oapp_template_load_all_for_avatar`
Lists all OAPP templates for an avatar.
**Parameters:** `avatarId` (GUID)

---

#### `web5_oapp_template_search`
Searches OAPP templates by keyword.
**Parameters:** `avatarId` (GUID), `searchTerm` (string)

---

#### `web5_oapp_template_save`
Creates or updates an OAPP template.
**Parameters:** `avatarId` (GUID), `templateJson` (string)

---

#### `web5_oapp_template_publish`
Publishes an OAPP template to STARNET.
**Parameters:** `avatarId` (GUID), `templateId` (GUID)

---

#### `web5_oapp_template_download`
Downloads an OAPP template from STARNET.
**Parameters:** `avatarId` (GUID), `templateId` (GUID)

---

## WEB5 — Runtime tools

#### `web5_runtime_load`
Loads a runtime by GUID id.
**Parameters:** `avatarId` (GUID), `runtimeId` (GUID)

---

#### `web5_runtime_load_all_for_avatar`
Lists all runtimes for an avatar.
**Parameters:** `avatarId` (GUID)

---

#### `web5_runtime_search`
Searches runtimes by keyword.
**Parameters:** `avatarId` (GUID), `searchTerm` (string)

---

#### `web5_runtime_save`
Creates or updates a runtime.
**Parameters:** `avatarId` (GUID), `runtimeJson` (string)

---

#### `web5_runtime_publish`
Publishes a runtime to STARNET.
**Parameters:** `avatarId` (GUID), `runtimeId` (GUID)

---

#### `web5_runtime_download`
Downloads a runtime from STARNET.
**Parameters:** `avatarId` (GUID), `runtimeId` (GUID)

---

## WEB5 — Plugin tools

#### `web5_plugin_load`
Loads a plugin by GUID id.
**Parameters:** `avatarId` (GUID), `pluginId` (GUID)

---

#### `web5_plugin_load_all_for_avatar`
Lists all plugins for an avatar.
**Parameters:** `avatarId` (GUID)

---

#### `web5_plugin_search`
Searches plugins by keyword.
**Parameters:** `avatarId` (GUID), `searchTerm` (string)

---

#### `web5_plugin_save`
Creates or updates a plugin.
**Parameters:** `avatarId` (GUID), `pluginJson` (string)

---

#### `web5_plugin_install`
Installs a plugin for an avatar.
**Parameters:** `avatarId` (GUID), `pluginId` (GUID)

---

#### `web5_plugin_uninstall`
Uninstalls a plugin.
**Parameters:** `avatarId` (GUID), `pluginId` (GUID)

---

#### `web5_plugin_publish`
Publishes a plugin to STARNET.
**Parameters:** `avatarId` (GUID), `pluginId` (GUID)

---

## WEB5 — Celestial Space tools

#### `web5_celestial_space_load`
Loads a celestial space by GUID id.
**Parameters:** `avatarId` (GUID), `spaceId` (GUID)

---

#### `web5_celestial_space_load_all_for_avatar`
Lists all celestial spaces for an avatar.
**Parameters:** `avatarId` (GUID)

---

#### `web5_celestial_space_search`
Searches celestial spaces by keyword.
**Parameters:** `avatarId` (GUID), `searchTerm` (string)

---

#### `web5_celestial_space_download`
Downloads a celestial space from STARNET.
**Parameters:** `avatarId` (GUID), `spaceId` (GUID)

---

## WEB5 — STAR GeoNFT tools

#### `web5_geo_nft_load`
Loads a STAR GeoNFT by GUID id.
**Parameters:** `avatarId` (GUID), `geoNftId` (GUID)

---

#### `web5_geo_nft_load_all_for_avatar`
Lists all STAR GeoNFTs for an avatar.
**Parameters:** `avatarId` (GUID)

---

#### `web5_geo_nft_mint_and_place`
Mints a GeoNFT and pins it to a geographic coordinate on the STAR layer.
**Parameters:** `avatarId` (GUID), `mintRequestJson` (string, JSON `MintAndPlaceGeoNFTRequest`)

---

## WEB5 — STAR NFT tools

#### `web5_nft_load`
Loads a STAR NFT by GUID id.
**Parameters:** `avatarId` (GUID), `nftId` (GUID)

---

#### `web5_nft_load_all_for_avatar`
Lists all STAR NFTs for an avatar.
**Parameters:** `avatarId` (GUID)

---

#### `web5_nft_mint`
Mints a STAR NFT.
**Parameters:** `avatarId` (GUID), `mintRequestJson` (string, JSON `MintNFTRequest`)

---

#### `web5_nft_collection_load`
Loads a STAR NFT collection by GUID id.
**Parameters:** `avatarId` (GUID), `collectionId` (GUID)

---

#### `web5_nft_collection_load_all_for_avatar`
Lists all STAR NFT collections for an avatar.
**Parameters:** `avatarId` (GUID)

---

## WEB5 — Zome tools

#### `web5_zome_load`
Loads a zome by GUID id.
**Parameters:** `avatarId` (GUID), `zomeId` (GUID)

---

#### `web5_zome_load_all_for_avatar`
Lists all zomes for an avatar.
**Parameters:** `avatarId` (GUID)

---

#### `web5_zome_search`
Searches zomes by keyword.
**Parameters:** `avatarId` (GUID), `searchTerm` (string)

---

#### `web5_zome_save`
Creates or updates a zome.
**Parameters:** `avatarId` (GUID), `zomeJson` (string)

---

#### `web5_zome_publish`
Publishes a zome to STARNET.
**Parameters:** `avatarId` (GUID), `zomeId` (GUID)

---

#### `web5_zome_download`
Downloads a zome from STARNET.
**Parameters:** `avatarId` (GUID), `zomeId` (GUID)

---

## WEB5 — Game tools

#### `web5_game_get_shared_assets`
Gets shared assets available across all STAR games.
**Parameters:** `avatarId` (GUID)

---

#### `web5_game_get_cross_game_quests`
Gets quests that span multiple STAR games.
**Parameters:** `avatarId` (GUID)

---

#### `web5_game_get_avatar_karma`
Gets the STAR game-specific karma for an avatar.
**Parameters:** `avatarId` (GUID)

---

## WEB7 — Symbiosis tools

*See the dedicated [WEB7 MCP Tool Reference](../WEB7/WEB7_MCP_Tool_Reference.md) for full parameter docs.*

| Tool | Description |
|---|---|
| `web7_start_session` | Start a WEB7 symbiosis session (consent required) |
| `web7_submit_signals` | Submit bio-signal samples (EEG/HRV/GSR/EyeTracking/VocalHarmonics) |
| `web7_end_session` | End a session — Ephemeral retention wipes all signal data immediately |
| `web7_get_session` | Get session state and last computed intention state |
| `web7_create_space` | Create a collective consciousness space |
| `web7_join_space` | Join a consenting session to a collective consciousness space |
| `web7_get_aggregate_field` | Get mean intention field across all participants in a space |

---

## WEB8 — Galactic Mesh tools

*See the dedicated [WEB8 MCP Tool Reference](../WEB8/WEB8_MCP_Tool_Reference.md) for full parameter docs.*

| Tool | Description |
|---|---|
| `web8_register_node` | Register a node in the galactic mesh |
| `web8_get_nodes` | List all registered mesh nodes |
| `web8_add_link` | Add a weighted latency link between two nodes |
| `web8_heartbeat` | Record a node heartbeat to keep it in the liveness window |
| `web8_compute_route` | Compute shortest-latency route via Dijkstra (excludes stale nodes) |
| `web8_send_message` | Route and relay a message hop-by-hop across the mesh |
| `web8_translate_inbound` | Translate external payload to unified MeshMessage envelope |
| `web8_translate_outbound` | Translate MeshMessage back to external wire format |

---

## WEB9 — Singularity

*See the dedicated [WEB9 MCP Tool Reference](../WEB9/WEB9_MCP_Tool_Reference.md) for full parameter docs.*

| Tool | Description |
|---|---|
| `web9_get_unified_status` | Probe WEB4–WEB8 in parallel and return one unified health report |

---

## WEB10 — The Source

*See the dedicated [WEB10 MCP Tool Reference](../WEB10/WEB10_MCP_Tool_Reference.md) for full parameter docs.*

| Tool | Description |
|---|---|
| `web10_get_source` | Return OASIS runtime identity (Alpha) + WEB9 unified status (Omega) |

---

## See also

- [WEB6 REST API Reference](WEB6_REST_API_Reference.md)
- [WEB6 User Guide](WEB6_User_Guide.md)
- [WEB7 MCP Tool Reference](../WEB7/WEB7_MCP_Tool_Reference.md)
- [WEB8 MCP Tool Reference](../WEB8/WEB8_MCP_Tool_Reference.md)
- [WEB9 MCP Tool Reference](../WEB9/WEB9_MCP_Tool_Reference.md)
- [WEB10 MCP Tool Reference](../WEB10/WEB10_MCP_Tool_Reference.md)
- [MCP Server README](README.md)

## Route-level tools (every REST operation)

Operations without a dedicated tool are reachable through two tools per API, `web4` to `web10`:

| Tool | Purpose |
| --- | --- |
| `web<n>_api_routes` | Lists the routes that can be called; `filter` matches verb or path. |
| `web<n>_api_call` | Calls one listed route as the authenticated caller: `method`, `route` (the template as listed), `pathParametersJson`, `queryJson`, `bodyJson`. |

Only catalogued routes can be called (`ApiRouteCatalogue.json`, generated by `Scripts/generate_mcp_route_catalogue.py`).
The target API authorizes the caller's own token, and acting avatar ids inside the JSON arguments are checked as for any tool.
The hosted MCP server needs `WEB<n>_API_BASE_URL` for each API; an unset one returns a clear error.
