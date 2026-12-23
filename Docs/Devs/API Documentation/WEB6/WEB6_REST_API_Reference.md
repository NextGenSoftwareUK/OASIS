# WEB6 REST API Reference

## Subscription protocol update (2026-09-22)

WEB5–WEB10 now share WEB4's operation-ID reserve → execute → settle protocol. Billable calls require a validated bearer and stable `Idempotency-Key`; consuming services use distinct service credentials and durable settlement outboxes. The old `authorize-request` counter is retired (410). See the [sequence, accounting and recovery contract](../../../WIP/Subscriptions/WEB4_SUBSCRIPTION_USAGE_LEDGER.md) and [configuration, historical migration, live tests and operational runbook](../../../WIP/Subscriptions/WEB4_SUBSCRIPTION_USAGE_OPERATIONS.md). Provider measurements and reviewed price catalogues must be configured before enabling paid execution.


**Base URL:** `https://api.web6.oasisomniverse.one`  
**Swagger UI:** `https://api.web6.oasisomniverse.one/swagger`  
**AsyncAPI spec:** `https://api.web6.oasisomniverse.one/asyncapi.json`  
**Version:** 2.0.0  
**Framework:** ASP.NET Core on .NET 10

> **Note — endpoints not shown in Swagger UI:**  
> Six endpoints are intentionally hidden from the Swagger API explorer because they use streaming transports (SSE / WebSocket) or are auto-discovered by MCP/A2A clients rather than called directly by users. They work exactly as documented below; they just don't appear in the interactive UI.  
>
> | Endpoint | Reason hidden |
> |---|---|
> | `POST /v1/complete/stream` | SSE — returns `text/event-stream`, not a JSON response body |
> | `GET /a2a/tasks/{id}/events` | SSE — real-time task state stream |
> | `GET /v1/telemetry/stream` | SSE — real-time telemetry event stream |
> | `GET /ws/session` | WebSocket upgrade — bidirectional agent session |
> | `GET /.well-known/mcp.json` | MCP discovery document — consumed by MCP clients automatically |
> | `GET /.well-known/agent.json` | A2A agent card — consumed by A2A peer agents automatically |
>
> All other endpoints are visible and testable at the Swagger UI link above.

---

## Authentication

All endpoints require a JWT bearer token. Obtain a token via the WEB4 avatar authentication endpoint or the DID auth endpoint.

```
Authorization: Bearer <jwt-token>
```

All endpoints (GET and write) return `401 Unauthorized` without a valid token. The only exceptions are the discovery documents (`/.well-known/mcp.json`, `/.well-known/agent.json`) and the Prometheus metrics endpoint (`/metrics`), which are intentionally public.

---

## Common response envelope

All endpoints return an `OASISResult<T>` envelope:

```json
{
  "result": { ... },
  "isError": false,
  "message": "",
  "detailedMessage": "",
  "warningCount": 0,
  "warnings": []
}
```

On error, `isError` is `true` and `message` describes the problem. HTTP status is `400 Bad Request` for client errors, `500 Internal Server Error` for unhandled exceptions.

---

## AI Completion

### POST `/v1/complete`

Unified AI completion. Routes to whichever provider/model best fits based on `provider` and `routing` settings.

**Request body:**
```json
{
  "provider": "auto",
  "model": "auto",
  "messages": [
    { "role": "system", "content": "You are a helpful assistant." },
    { "role": "user",   "content": "Explain quantum entanglement." }
  ],
  "maxTokens": 1024,
  "temperature": 0.7,
  "tools": [],
  "routing": {
    "priority": "quality",
    "fallbackProviders": ["anthropic", "openai"]
  },
  "avatarId": "00000000-0000-0000-0000-000000000000",
  "externalMemoryProviders": ["mem0", "zep"]
}
```

**`provider` values:** `auto`, `openai`, `anthropic`, `gemini`, `groq`, `mistral`, `cohere`, `xai`, `deepseek`, `ollama`, `openserv`, `azureopenai`, `awsbedrock`, `huggingface`, `stabilityai`, `cerebras`, `togetherai`, `fireworksai`, `moonshotai`, `perplexity`, `lmstudio`, `bittensor`, `gaianet`, `leelaai`, `replicate`

**`routing.priority` values:** `quality`, `latency`, `cost`, `balanced`

**Response:**
```json
{
  "result": {
    "content": "Quantum entanglement is...",
    "provider": "anthropic",
    "model": "claude-sonnet-5",
    "promptTokens": 42,
    "completionTokens": 318,
    "totalTokens": 360,
    "costUsd": 0.0012,
    "toolCalls": []
  }
}
```

---

### POST `/v1/chat/completions`

**OpenAI-compatible shim.** Accepts the standard OpenAI request envelope and returns a standard OpenAI response. Use this to point any OpenAI-compatible framework (LangChain, AutoGen, CrewAI, Semantic Kernel) at WEB6 by changing only the base URL and API key.

**Request body:**
```json
{
  "model": "claude-sonnet-4-6",
  "messages": [
    { "role": "user", "content": "Explain quantum entanglement." }
  ],
  "temperature": 0.7,
  "max_tokens": 1024,
  "stream": false,
  "tools": []
}
```

The `model` field drives provider routing: `claude-*` → Anthropic, `gpt-*` / `o1-*` / `o3-*` → OpenAI, `gemini-*` → Google, `mistral*` → Mistral, `llama*` → Llama, `deepseek*` → DeepSeek, `auto` → WEB6 picks.

**Response (non-streaming):**
```json
{
  "id": "chatcmpl-...",
  "object": "chat.completion",
  "created": 1754200000,
  "model": "claude-sonnet-4-6",
  "choices": [{
    "index": 0,
    "message": { "role": "assistant", "content": "Quantum entanglement is..." },
    "finish_reason": "stop"
  }],
  "usage": {
    "prompt_tokens": 42,
    "completion_tokens": 318,
    "total_tokens": 360
  }
}
```

**Streaming** — pass `"stream": true`. Returns `text/event-stream` with OpenAI-format chunks ending with `data: [DONE]`.

---

### Pinning a BRAID graph

Fetch `GET /v1/holonic-braid/graph/{taskType}` and pass the returned ID, version and task type in `requiredBraidGraph` when calling `/v1/complete`, `/v1/complete/stream` or `/v1/complete/tool-result`. A pinned request bypasses the semantic cache. WEB6 returns HTTP 409 with `BRAID_GRAPH_NOT_APPLIED` before dispatch when the selected graph has changed, is unavailable or cannot fit in full.

A successful provider completion returns `result.appliedBraidGraph` with `graphId`, `version` and `taskType`. In SSE it appears as `AppliedBraidGraph` on the terminal event. Compare the receipt to the fetched graph before treating the solve as verified. gRPC uses the same identity in `required_braid_graph` and `applied_braid_graph`. The GraphQL `complete` mutation uses `requiredBraidGraph` and `appliedBraidGraph`, and MCP `web6_complete` uses the same completion request and result models.

### POST `/v1/complete/stream`

Streaming SSE completion. Same request body as `/v1/complete`. Returns `text/event-stream`.

Each SSE event:
```
data: {"delta":"quantum ","provider":"openai","model":"gpt-4o"}
```

Final event:
```
data: {"done":true,"totalTokens":360,"costUsd":0.0012}
```

---

### POST `/v1/complete/tool-result`

Feed a tool call result back into an active agent loop.

**Request body:**
```json
{
  "sessionId": "sess-abc123",
  "toolCallId": "call_xyz",
  "result": "{ \"temperature\": 22.5 }"
}
```

Returns the next completion response from the model after processing the tool result.

---

### POST `/v1/embed`

Generate float embeddings for one or more texts.

**Request body:**
```json
{
  "texts": ["The quick brown fox", "Another text to embed"],
  "provider": "auto",
  "model": "auto"
}
```

**`provider` values:** `auto`, `openai` (text-embedding-3-small), `cohere` (embed-english-v3.0), `huggingface` (all-MiniLM-L6-v2)

**Response:**
```json
{
  "result": {
    "provider": "openai",
    "model": "text-embedding-3-small",
    "embeddings": [[0.012, -0.034, ...], [0.056, 0.078, ...]],
    "totalTokens": 14
  }
}
```

---

### POST `/v1/images/generate` · GET `/v1/images/generate`

Generate an image.

**Request body (POST):**
```json
{
  "prompt": "A fractal holonic tree glowing with bioluminescence",
  "provider": "openai",
  "model": "gpt-image-1",
  "size": "1024x1024",
  "quality": "high"
}
```

**`provider` values:** `openai` (gpt-image-1 / dall-e-3), `stabilityai`

**Response:**
```json
{
  "result": {
    "url": "https://...",
    "base64": null,
    "provider": "openai",
    "revisedPrompt": "..."
  }
}
```

---

## FAHRN Multi-Agent Orchestration

### POST `/v1/fahrn/solve`

Hero endpoint. Runs the full FAHRN pipeline in a single call: auto-classifies the task, looks up the BRAID reasoning graph, dispatches to the best agents, scores and returns the result with a full reasoning trace.

**Request body:**
```json
{
  "problem": "Design a microservices architecture for a real-time trading platform.",
  "avatarId": "00000000-0000-0000-0000-000000000000",
  "mode": "auto",
  "maxTotalTokens": 8000,
  "maxCostUsd": 0.50,
  "budgetExceededBehaviour": "best_so_far",
  "externalMemoryProviders": ["mem0"]
}
```

**`mode` values:** `auto`, `serial`, `parallel`, `debate`, `voting`, `decomposed`

**Response:**
```json
{
  "result": {
    "answer": "Use an event-driven architecture with...",
    "taskType": "architecture",
    "dispatchMode": "debate",
    "agentsUsed": ["claude-sonnet-5", "gpt-4o", "gemini-2.0-flash"],
    "tokensUsedTotal": 4820,
    "costUsdTotal": 0.18,
    "budgetExceeded": false,
    "braidGraphReused": true,
    "reasoningTrace": "..."
  }
}
```

---

### GET `/v1/fahrn/budget-estimate`

Dry-run estimate of token count and USD cost for a given dispatch — no agent calls are made.

**Query params:** `taskType`, `mode`, `agentCount`

**Response:**
```json
{
  "result": {
    "estimatedTokens": 6000,
    "estimatedCostUsd": 0.22,
    "agentCount": 3,
    "mode": "debate"
  }
}
```

---

### GET `/v1/reasoning-network/agents`

List all registered FAHRN agents.

**Response:** array of agent objects with `id`, `name`, `provider`, `model`, `taskTypes`, `karmaScore`.

---

### POST `/v1/reasoning-network/agents`

Register a new FAHRN agent.

**Request body:**
```json
{
  "name": "CodeReviewer",
  "provider": "anthropic",
  "model": "claude-sonnet-5",
  "taskTypes": ["code"],
  "systemPrompt": "You are an expert code reviewer..."
}
```

---

### POST `/v1/reasoning-network/agents/seed-openserv`

Auto-populate the agent registry from the live OpenSERV SERV model catalogue. Idempotent.

---

### POST `/v1/reasoning-network/dispatch`

Dispatch a problem directly to the agent network with explicit control over mode and agents.

**Request body:**
```json
{
  "problem": "Write unit tests for this function: ...",
  "taskType": "code",
  "mode": "parallel",
  "eligibleAgentIds": ["agent-1", "agent-2"],
  "maxTotalTokens": 4000,
  "maxCostUsd": 0.20,
  "maxTokensPerAgent": 1500,
  "votingStrategy": "majority",
  "minVotingAgents": 3
}
```

---

### GET `/v1/reasoning-network/agents/{agentId}/skills/{category}`

Get the current SkillOpt skill document for an agent ��� the evolved natural-language procedure that guides its reasoning, produced by the SkillOpt self-improvement loop (Microsoft Research arXiv:2605.23904).

**`category` values:** `code`, `reasoning`, `writing`, `mathematics`, `legal`, `architecture`, `real-time`, `general`

**Response:**
```json
{
  "result": {
    "taskCategory": "code",
    "content": "When reviewing code: 1. Check for...",
    "selectionScore": 0.87,
    "epochsRun": 12,
    "rejectedEdits": 3
  }
}
```

---

### POST `/v1/reasoning-network/agents/{agentId}/skills/{category}/evolve`

Run a SkillOpt epoch — the optimiser model proposes bounded edits to the skill document, a validation gate evaluates them on held-out problems, and the edit is accepted only if the score improves.

---

### Publishing unit prices (audio, image, video, speech)

On HyperDrive v2, WEB6 publishes the active catalogue and its immutable version together. New metered operations capture the active document from the publication authority and retain that version through model selection, reservation and receipts. If the authority cannot be read, the catalogue GET and pricing admission return HTTP 503 with code `PRICING_UNAVAILABLE`. Recovery reads the version recorded by the operation.

Token prices come from each model entry. Every **unit-metered** call needs a contracted price in the catalogue's `unitPrices`, or WEB6 refuses it before anything is reserved: transcription (`audio_ms`), image generation (`image`), video (`video_generation`) and speech synthesis (`utf16_character`). Publish a new catalogue version with `POST /v1/admin/config/catalogue/publish` (admin):

```json
{
  "reason": "Enable metered voice notes",
  "catalogue": {
    "version": "2026-10-19-audio",
    "models": [ "...the current models array, unchanged..." ],
    "unitPrices": [
      { "provider": "AssemblyAI", "model": "nano",   "unit": "audio_ms", "usdPerUnit": 0.0000000333, "maxUnitsPerCall": 600000 },
      { "provider": "Deepgram",   "model": "nova-3", "unit": "audio_ms", "usdPerUnit": 0.0000000717, "maxUnitsPerCall": 600000 },
      { "provider": "E2B",        "model": "sandbox", "unit": "sandbox_ms", "usdPerUnit": 0.00000005, "maxUnitsPerCall": 300000 },
      { "provider": "Judge0",     "model": "sandbox", "unit": "sandbox_ms", "usdPerUnit": 0.00000001, "maxUnitsPerCall": 300000 }
    ]
  }
}
```

The figures above are placeholders: use the rates in your provider contracts. `maxUnitsPerCall` bounds the reservation (600000 ms = 10 minutes of audio; 300000 ms = the 5-minute sandbox ceiling). `provider` is the name receipts report: an AI provider, or a code sandbox (`E2B`, `Judge0`, `Daytona`). Code execution (`/v1/code/execute` and the agent's code tool) bills measured sandbox wall-clock time against the provider's execution id; Modal returns no execution id and is refused whenever usage is metered. Completions never reserve unit exposure. An agent run, including a voice note's agent run, reserves the worst unit call for each provider call in its budget.

## Agent Runtime

### POST `/v1/agent/run`

Runs a server-side agent loop inside one request, under one WEB4 reservation **sized for this request**: its call budget (`maxSteps`, plus one reflection call when it may curate memory or draft a skill; 10 at most), its output bound (`maxTokens`, default 1024 per call) and an input ceiling (the request plus bounded server context, room to grow and MCP tool schemas). Each model step and sandbox run settles from measured usage, so you pay only for what runs. Before every model call the loop measures the input exactly as the reservation does; if the next call would not fit, the run stops with `context_budget_exhausted` instead of exceeding what was reserved. A short chat (3 steps × 600 tokens) reserves well under a bronze plan's daily tokens.

```json
{
  "task": "Help me plan a calmer evening routine",
  "maxSteps": 8,
  "agentHolonId": "<FAHRN agent holon id — optional, injects its SkillOpt skill>",
  "taskCategory": "wellbeing",
  "memoryHolonId": "<your Holonic Memory holon — optional, enables memory tools and curation>",
  "curateMemory": true,
  "maxTokens": 600,
  "allowCodeExecution": true,
  "codeExecutionProvider": "auto",
  "mcpServers": [ { "name": "github", "url": "https://mcp.example.com/mcp", "bearerToken": "<sent only to that server, never stored>" } ],
  "draftSkill": true,
  "clientTools": [ { "type": "function", "function": { "name": "calendar_lookup", "description": "...", "parameters": { "type": "object" } } } ]
}
```

- `maxSteps` is 1–9 (one call is kept back for reflection). Model steps, sandbox runs and the reflection call all draw on the same budget; at most 4 tool calls run per step (extras get an explicit error result) and tool output is capped at 4,000 characters.
- `allowCodeExecution` adds `oasis_agent_code_execute` (python, javascript or bash in an isolated sandbox: E2B, Judge0 or Daytona via `codeExecutionProvider`). Each run is a metered provider call priced per `sandbox_ms`.
- `mcpServers` (up to 4) exposes each server's tools as `mcp__<name>__<tool>`. Servers must be public HTTPS; every connection is checked after DNS resolution, so private, loopback and link-local addresses are refused.
- `draftSkill` (default true): when the `agentHolonId` has no skill document for `taskCategory`, the run's reflection call drafts one (`skillDrafted: true`). Scoring the run ≥ 0.7 with `/v1/agent/feedback` promotes the draft to the agent's skill; SkillOpt epochs then refine it.
- `history` (optional, new runs only): earlier `user` / `assistant` messages of an ongoing conversation. These are placed between the system prompt and the task, up to 20 messages and 16,000 characters.
- With `memoryHolonId` (must be owned by the caller), the agent gets `oasis_agent_memory_search` and `oasis_agent_memory_record`, recalled memories are injected up front, and after a completed run one curation call stores durable facts tagged `agent-curated`.
- If the model calls one of your `clientTools`, the run returns `status: "awaiting_tool_results"` with `pendingToolCalls` and `messages`. Execute the tools, append `{ "role": "tool", "toolCallId": ..., "content": ... }` messages, and POST again with `messages` (instead of `task`).
- `status` is `completed`, `awaiting_tool_results`, `step_budget_exhausted` or `context_budget_exhausted`. The response also includes `runId`, `finalAnswer`, `steps` (per-step provider, model, tokens and tool calls, each marked `server`, `mcp`, `client` or `refused`), `availableTools`, `codeExecutions`, `curatedMemories`, `skillApplied`, `skillDrafted`, `providerCalls`, and token and cost totals.

### POST `/v1/agent/feedback`

```json
{ "agentHolonId": "...", "runId": "...", "score": 0.9 }
```

Scores a completed run started by the same avatar. The run becomes a SkillOpt rollout for its task category; scores ≥ 0.7 count as successes when `/evolve` runs the next epoch. If that run drafted a skill and the agent still has none for the category, a score ≥ 0.7 makes the draft its skill (the response message says so).

## Scheduled Agent Runs

Schedules run an agent task on a cron timetable, unattended. Each run uses the agent loop (`/v1/agent/run` semantics, server tools only) and is paid for by a WEB4 delegated usage grant, never by a stored bearer.

**Before creating a schedule**, issue a grant on WEB4:

```json
POST {WEB4}/api/subscription/usage/grants
{ "consumingService": "WEB6", "scope": "schedules", "endpoints": ["SCHEDULE /v1/schedules run"],
  "monthlyBudgetUsd": 5, "maxOperationCostUsd": 0.5, "expiresAtUtc": "2027-01-01T00:00:00Z" }
```

### POST `/v1/schedules`

```json
{
  "name": "Morning brief",
  "cronExpression": "0 8 * * 1-5",
  "timeZone": "Europe/London",
  "prompt": "Summarise what I should focus on today.",
  "instructions": "Be brief and practical.",
  "provider": "auto",
  "model": "auto",
  "maxSteps": 4,
  "taskCategory": "planning",
  "agentHolonId": "<optional FAHRN agent holon: applies its SkillOpt skill>",
  "memoryHolonId": "<optional Holonic Memory holon you own: recall and curation>",
  "grantId": "<WEB4 delegated grant id>",
  "delivery": { "kind": "webhook", "webhookUrl": "https://example.com/hooks/oasis" }
}
```

- `cronExpression` is standard five-field cron (minute hour day-of-month month day-of-week). `timeZone` is an IANA id (default `UTC`); daylight-saving changes follow it, and a local time skipped by spring-forward runs at the end of the gap.
- `delivery.kind` is `webhook` (public HTTPS only; loopback, private and link-local targets are refused, redirects are not followed) `channel` (posts the result into one of the owner's linked chats; `delivery.channelBindingId` comes from `GET /v1/channels/bindings`, and another avatar's binding is refused when the schedule is saved and again at delivery), or `none` (run history only).
- At most 50 schedules per avatar. Returns `201` with the schedule, including `status` and `nextRunAtUtc`.

### GET `/v1/schedules` · GET `/v1/schedules/{id}`

List your schedules or read one. `status` is `active`, `paused`, `disabled-grant-revoked`, `disabled-grant-expired` or `disabled-grant-invalid`; `statusReason` explains a disabled schedule.

### PUT `/v1/schedules/{id}`

Same body as create; omitted fields keep their value. A schedule disabled by its grant is re-activated only by supplying a **new** `grantId`. Returns `409 SCHEDULE_RUN_IN_PROGRESS` while a run holds the schedule's lease.

### POST `/v1/schedules/{id}/pause` · POST `/v1/schedules/{id}/resume` · DELETE `/v1/schedules/{id}`

Pause, resume from the next occurrence, or delete (run history is kept).

### GET `/v1/schedules/{id}/runs?limit=50`

Run history, newest first. Each run has `status` (`succeeded`, `incomplete` when the step budget ran out, `failed`, `denied` when WEB4 refused the grant, `recovery-required`), `code`, `operationId` (the WEB4 usage operation), `settlement`, `agentRunId`, `providerCalls`, token counts, `output` and `deliveryStatus`.

**How runs are billed and kept exactly-once:** a worker claims each due run under a durable lease, so only one WEB6 instance runs it. The run's idempotency key is the schedule id plus the due time: if a lease is lost and the run is claimed again, WEB4 and the outbox refuse to execute it a second time. Each run reserves the same budget as `POST /v1/agent/run` and settles from measured usage. When WEB4 refuses the grant as revoked, expired or invalid, the schedule is disabled with that status; a spent monthly grant budget fails only that run. Occurrences missed while WEB6 was down run once, not once each. Without `SUBSCRIPTION_USAGE_ENABLED=true`, these routes answer `503 SCHEDULER_UNAVAILABLE`.

## Messaging Channels

Chat users on Telegram, WhatsApp, Slack, Discord, Signal and Email link their chat identity to an OASIS avatar, then talk to their agent from that app.

- **Signal** has no bot webhooks: run signal-cli-rest-api, and have a relay POST each received envelope to `/v1/channels/webhooks/signal` with `X-Signal-Signature: sha256=<HMAC-SHA256(SIGNAL_WEBHOOK_SECRET, body)>`. Replies and voice attachments go through `SIGNAL_API_URL` as `SIGNAL_NUMBER`.
- **Email** uses a Mailgun inbound route forwarding to `/v1/channels/webhooks/email`. Each POST is verified with Mailgun's signature (`MAILGUN_SIGNING_KEY`, 5-minute replay window), and mail is accepted only when Mailgun reports a passing DKIM or SPF check, because the From header alone is trivially forged. Replies are sent through `MAILGUN_DOMAIN` as `MAILGUN_FROM`, threaded with `In-Reply-To`.

### GET/POST `/v1/channels/webhooks/{channel}`

Set this URL as the webhook in each platform's console. These routes accept no OASIS credentials. Every request is verified with the platform's own scheme before anything is parsed: the Telegram secret token, WhatsApp `X-Hub-Signature-256` (plus the GET `hub.verify_token` handshake), the Slack v0 signature with a 5-minute replay window (plus `url_verification`), and Discord Ed25519 (`PING` is answered, and commands get a deferred response followed by a follow-up). They make no AI-provider calls and are not metered. An unconfigured channel answers `503` and names the environment variables it is missing.

### POST `/v1/channels/link-codes`

```json
{ "channel": "telegram", "grantId": "<WEB4 delegated usage grant id>" }
```

Returns an 8-character code valid for 15 minutes. Send `link CODE` (or `/link CODE`) from the chat app to bind that identity to your avatar. Codes are single-use and stored only as hashes. The grant (create it with `POST /api/subscription/usage/grants` on WEB4) is what will pay for agent replies on that chat.

### PUT `/v1/channels/bindings/{bindingId}/memory`

```json
{ "memoryHolonId": "<a Holonic Memory holon you own, or null to detach>" }
```

Gives a linked chat long-term memory. The chat's agent recalls from the holon and curates durable facts into it after each answered message. A holon you don't own is refused with `403`.

### GET `/v1/channels/bindings` · DELETE `/v1/channels/bindings/{bindingId}`

List or remove your linked chat identities.

**Agent replies.** When the WEB4 usage protocol is enabled (`SUBSCRIPTION_USAGE_ENABLED=true`), each text message from a linked chat runs the avatar's agent unattended under the binding's delegated grant, reserved and settled exactly like `POST /v1/agent/run`. The grant must allow-list the endpoint `CHANNEL /v1/channels message`. A platform redelivering the same message maps to the same WEB4 operation, so it never runs or bills twice. A revoked, expired or exhausted grant is explained in the chat. Each binding keeps its last 6 exchanges and sends them to the agent as `history`, so follow-up messages keep the thread. **Voice notes** (Telegram and WhatsApp) are downloaded, measured and transcribed, then answered, all under the same single WEB4 operation as the agent loop. The reply starts with what was heard (`You said: "..."`). WEB6 bills transcription by measured audio length: PCM WAV, or Ogg Opus (what chat apps send), verified page by page with CRC checks. A voice note therefore needs an `audio_ms` unit price in the active catalogue (see *Publishing unit prices*). Until one is published, voice notes get an explicit "not priced on this server yet" reply and nothing is reserved. Slack and Discord don't deliver voice audio to bots. Without the usage protocol, linked chats get an explicit "agent replies are not enabled" reply, never a fabricated answer.

## Holonic BRAID Reasoning Graphs

### GET `/v1/holonic-braid/graph/{taskType}`

Read the shared Mermaid reasoning graph for a task type. Inspection does not increment `timesReused`. The same read-only behavior applies to the gRPC graph query, the GraphQL `holonicBraidGraph` field and the `web6_braid_find_graph` MCP tool. A missing graph returns HTTP 404.

**Response:**
```json
{
  "result": {
    "id": "57c0a592-70cb-4404-af3d-58f66615b84e",
    "taskType": "architecture",
    "mermaidDiagram": "graph TD\n  A[Understand requirements]...",
    "generatedByModel": "gpt-4o",
    "avgSolverAccuracy": 0.91,
    "version": 4,
    "timesReused": 23
  }
}
```

---

### POST `/v1/holonic-braid/graph/{taskType}`

Store a new reasoning graph for a task type.

**Request body:**
```json
{
  "mermaidDiagram": "graph TD\n  A[...]...",
  "generatedByModel": "claude-sonnet-5",
  "version": 1
}
```

---

### POST `/v1/holonic-braid/graph/{id}/outcome`

Record a solver outcome after using a graph. Updates the EMA accuracy score.

**Request body:**
```json
{
  "solverModel": "gpt-4o",
  "succeeded": true,
  "qualityScore": 0.88,
  "tokensUsed": 1240
}
```

---

## Holonic Memory

The fractal memory hierarchy runs from Session → Agent → User → Group → Neighbourhood → District → City → County → Country → Continent → Earth. Every level is a holon. Membrane rules control what propagates upward — the default is private.

### GET `/v1/holonic-memory/earth`

Get (or create on first call) the planetary Earth holon.

---

### POST `/v1/holonic-memory/holons`

Get or create a holon at a given level.

**Query params:** `level` (Session/Agent/User/Group/Neighbourhood/District/City/County/Country/Continent), `name`, `parentHolonId`

---

### PUT `/v1/holonic-memory/holons/{holonId}/membrane-rule`

Set the membrane propagation rule for a holon.

**Request body:**
```json
{
  "fieldsAllowedToPropagate": ["topic", "outcome"],
  "anonymisedAggregateOnly": false,
  "triggerCondition": "topic:professional"
}
```

---

### POST `/v1/holonic-memory/holons/{holonId}/memory`

Record a memory item at a holon.

**Request body:**
```json
{
  "fieldName": "topic",
  "value": "The user is learning about quantum computing.",
  "tags": ["topic:science", "topic:professional"],
  "retentionPolicy": "Persistent",
  "embedding": null
}
```

**`retentionPolicy` values:** `Ephemeral`, `Session`, `Persistent`, `TimeLimited`

For `TimeLimited`, also pass `"expiresUtc": "2026-12-31T00:00:00Z"`.

---

### POST `/v1/holonic-memory/holons/{holonId}/documents`

Bulk document ingestion with semantic deduplication. Chunks the document, embeds each chunk, compares against existing holon items (cosine similarity ≥ 0.98 = duplicate), and stores only genuinely new chunks in child shard holons of the target holon (at most 64 chunks each, so a corpus never outgrows a storage record). Ingesting an existing `documentName` replaces that document. One request may make two embedding calls on metered WEB6, so send documents larger than about 100 KB in parts. Every chunk is embedded, so ingestion is billed as metered embedding calls; if any chunk cannot be embedded the request fails and nothing is stored. Use this instead of looping `POST /memory` yourself.

**Request body:**
```json
{
  "content": "Full document text here...",
  "documentName": "cbt-protocol-v3",
  "chunkTokens": 400,
  "overlapTokens": 50,
  "tags": ["protocol", "CBT"],
  "retentionPolicy": "Persistent",
  "expiresUtc": null
}
```

| Field | Type | Default | Description |
|---|---|---|---|
| `content` | string | required | Full raw document text |
| `documentName` | string | random 8-char id | Prefix for chunk fieldNames |
| `chunkTokens` | int | 400 | Approximate tokens per chunk (4 chars ≈ 1 token) |
| `overlapTokens` | int | 50 | Overlap tokens between consecutive chunks |
| `tags` | string[] | [] | Applied to every chunk; documentName is auto-added |
| `retentionPolicy` | enum | `Persistent` | `Ephemeral` / `Session` / `Persistent` / `TimeLimited` |
| `expiresUtc` | datetime? | null | Required for `TimeLimited` policy |
| `embeddingProvider` | string | `auto` | Embedding provider for the chunks. Search with the same one. `openai` (`text-embedding-3-small`, Bronze and above) is the priced option on metered WEB6 |

**Response:**
```json
{
  "result": {
    "documentName": "cbt-protocol-v3",
    "totalChunks": 12,
    "storedChunks": 10,
    "deduplicatedChunks": 2,
    "chunkFieldNames": ["doc-cbt-protocol-v3-chunk-001", "..."],
    "errors": null
  }
}
```

`deduplicatedChunks` is the count of chunks skipped because a near-identical item already existed in the holon. `chunkFieldNames` includes the existing fieldName for those chunks (not a new entry).

---

### GET `/v1/holonic-memory/holons/{holonId}/documents`

Lists the documents ingested into a holon.

**Response:** array of `{ "documentName", "totalChunks", "shards" }`.

---

### DELETE `/v1/holonic-memory/holons/{holonId}/documents/{documentName}`

Deletes one document and its shard holons. Chunks that other documents were deduplicated against are kept and handed to one of those documents.

**Response:** boolean, `false` when there is no document of that name.

Also available as GraphQL `holonMemoryDocuments` / `deleteHolonMemoryDocument`, gRPC `MemoryService.ListDocuments` / `DeleteDocument`, and the MCP tools `web6_memory_list_documents` / `web6_memory_delete_document`.

**Access:** every holonic memory operation, on every protocol, only works on holons the signed-in avatar created (the Earth holon is readable by all). Another avatar's holon is reported as not found.

---

### POST `/v1/holonic-memory/holons/{childHolonId}/propagate`

Propagate permitted items from a child holon to its parent (single hop).

**Response:** integer — count of items propagated.

---

### POST `/v1/holonic-memory/holons/{childHolonId}/propagate-up`

Multi-hop upward propagation.

**Query params:** `levels` (integer, default 1; pass `2147483647` to propagate all the way to Earth)

**Response:** integer — total items propagated across all hops.

---

### GET `/v1/holonic-memory/holons/{holonId}/memory/search`

Keyword search over all memory items in a holon, ranked by word overlap with the query. Makes no AI provider call and is billed as one API request.

| Param | Type | Default | Description |
|---|---|---|---|
| `q` | string | required | Search query |
| `topK` | int | 5 | Max results to return |

### GET `/v1/holonic-memory/holons/{holonId}/memory/semantic-search`

Semantic search over all memory items in a holon. The query is embedded once with `provider` and items are ranked by cosine similarity to their stored embeddings (items stored without an embedding are ranked by keyword overlap). Billed as one metered embedding call; if the query cannot be embedded the request fails rather than falling back to keyword search.

| Param | Type | Default | Description |
|---|---|---|---|
| `q` | string | required | Search query |
| `topK` | int | 5 | Max results to return |
| `provider` | string | `auto` | Embedding provider (`auto`/`openai`/`cohere`/`huggingface`) |

Both endpoints return the same shape.

**Response:**
```json
{
  "result": [
    {
      "item": {
        "fieldName": "topic",
        "value": "The user is learning about quantum computing.",
        "tags": ["topic:science"],
        "createdUtc": "2026-07-10T14:22:00Z",
        "retentionPolicy": "Persistent"
      },
      "score": 0.943
    }
  ]
}
```

---

## External Memory Providers

Integrates with Mem0, Zep, Letta, LangMem, Graphiti, Qdrant, and Weaviate. Providers are auto-registered on startup when their env vars are present (e.g. `MEM0_API_KEY`, `ZEP_API_KEY`, `QDRANT_URL`, `WEAVIATE_URL`).

Search, add and delete call the provider with the platform's keys, so they are metered provider operations on every
transport (REST, GraphQL `searchMemory`/`storeMemory`/`deleteMemory`, gRPC `SearchExternalMemory`/`AddExternalMemory`/
`DeleteExternalMemory`, MCP `web6_memory_external_search`/`_add`). While usage metering is on, a provider with no measured
receipt adapter is refused before anything is sent: REST answers `503` with the reason. Memory is always the calling
avatar's; an `avatarId` in the body is ignored.

### GET `/v1/memory/external/providers`

List all configured and active external memory providers.

**Response:**
```json
{
  "result": ["mem0", "zep", "letta"]
}
```

---

### POST `/v1/memory/external/search`

Semantic search across all (or selected) external providers. Results are merged and ranked by score.

**Request body:**
```json
{
  "avatarId": "00000000-0000-0000-0000-000000000000",
  "query": "quantum computing discussions",
  "providers": ["mem0", "zep"],
  "topK": 10
}
```

**Response:**
```json
{
  "result": [
    {
      "provider": "mem0",
      "id": "mem-123",
      "content": "Discussion about quantum entanglement...",
      "score": 0.91,
      "metadata": {}
    }
  ]
}
```

---

### POST `/v1/memory/external/add`

Add a memory to a specific external provider.

**Request body:**
```json
{
  "avatarId": "00000000-0000-0000-0000-000000000000",
  "provider": "mem0",
  "content": "User prefers concise code examples.",
  "metadata": { "source": "conversation" }
}
```

---

### DELETE `/v1/memory/external/{provider}/{id}`

Delete one of your own memories from an external provider.

---

## Orchestrators

### GET `/v1/orchestrators`

List your own registered orchestrator adapters. Secrets (`authToken`, a Nostr `privateKey`) are never returned.

---

### POST `/v1/orchestrators`

Register an orchestrator adapter, owned by you.

**Request body:**
```json
{
  "name": "MyLangChainAgent",
  "protocol": "A2A",
  "endpointUrl": "https://my-langchain-agent.example.com",
  "agentId": "agent-langchain-01"
}
```

**`protocol` values:** `MCP`, `A2A`, `ACP`, `ANP`, `LangGraph`, `OpenAIAgents`, `Nostr`, `GRPC`, `GraphQL`, `Kafka`, `AMQP`, `MQTT`, `LangChain`, `AutoGen`, `CrewAI`, `SemanticKernel`, `Webhook`

Rules (checked when the adapter is registered and again before every call; a refusal returns `ORCHESTRATOR_ADAPTER_INVALID`):

- HTTP protocols need a public `https` URL. Kafka needs `host:port` brokers (at most 10); AMQP needs `amqps://`, MQTT
  `mqtts://`, without user info in the URL. ANP takes a `did:` (resolved through the configured DID resolver only) or a
  public `https` URL. A host that is, or resolves to, a private, loopback, link-local or special-purpose address is
  refused, and the connection is pinned to the checked address.
- `name` at most 200 characters, `endpointUrl` at most 2048, secrets at most 8000, `extraConfig` at most 32 entries.
- `authToken` and a Nostr `extraConfig.privateKey` are stored sealed with the deployment's vault key and never returned.

---

### POST `/v1/orchestrators/invoke`

Invoke one of your own registered orchestrator adapters. Any other id is refused before a request is made. When the
downstream service fails, the reply says only what happened (for example `the endpoint answered HTTP 502` or a timeout);
the downstream body is never returned.

**Request body:**
```json
{
  "adapterId": "adapter-001",
  "problem": "Summarise this document: ...",
  "avatarId": "00000000-0000-0000-0000-000000000000"
}
```

---

## A2A (Agent-to-Agent Protocol)

### POST `/a2a/tasks/send`

Receive an A2A task from a peer agent. The task is processed asynchronously.

**Request body:**
```json
{
  "id": "task-xyz-001",
  "message": {
    "role": "user",
    "parts": [{ "type": "text", "text": "Solve this problem: ..." }]
  }
}
```

**Response:** task object with `id`, `status` (`working`), `sessionId`.

---

### GET `/a2a/tasks/{id}`

Poll the status of a task.

**`status` values:** `working`, `completed`, `failed`, `cancelled`

---

### GET `/a2a/tasks/{id}/events`

SSE stream of task state changes. Returns `text/event-stream`.

Each event:
```
data: {"id":"task-xyz-001","status":"completed","artifacts":[{"type":"text","content":"..."}]}
```

---

### POST `/a2a/tasks/{id}/cancel`

Cancel a running task.

---

## Identity & Auth (DID / Verifiable Credentials)

### POST `/v1/auth/did`

Authenticate using a W3C Decentralised Identifier.

**Request body:**
```json
{
  "avatarId": "00000000-0000-0000-0000-000000000000"
}
```

---

## gRPC API

WEB6 exposes a full gRPC surface alongside the REST API. The Protobuf definitions live in `WEB6/NextGenSoftware.OASIS.Web6.WebAPI/Protos/`. Default gRPC port is `5001` (HTTP/2). All services live under package `oasis.web6`.

### Services & RPCs

| Service | Package/file | Key RPCs |
|---|---|---|
| `AiService` | `ai.proto` | `Complete`, `Embed`, `GenerateImage`, `ClassifyTask`, `AnalyseSentiment`, `TrainTaskClassifier`, `ListOpenServModels`, `ListMLModels` |
| `AgentsService` | `agents.proto` | `SendA2ATask`, `GetA2ATask`, `CancelA2ATask`, `RegisterOrchestrator`, `InvokeOrchestrator`, `RegisterReasoningAgent`, `Dispatch`, `GetSkill`, `EvolveSkill`, `GetBraidGraph`, `SaveBraidGraph` |
| `MemoryService` | `memory.proto` | `GetEarthHolon`, `GetOrCreateHolon`, `SetMembraneRule`, `RecordMemory`, `PropagateUp`, `Propagate`, `SearchMemory`, `SemanticSearchMemory`, `SearchExternalMemory`, `AddExternalMemory`, `DeleteExternalMemory`, `GetAvatarContext` |
| `NetworkService` | `network.proto` | `FahrnSolve`, `FahrnBudgetEstimate`, `GetProviderStatus`, `GetMcpDiscovery`, `GetA2AAgentCard` |
| `TelemetryService` | `telemetry.proto` | `GetTelemetryHistory`, `GetUsage` |
| `IdentityService` | `identity.proto` | `CreateDid`, `ResolveDid`, `IssueVc`, `VerifyVc`, `UpsertKey`, `ListKeyProviders`, `DeleteKey` |

Every RPC that reads or changes an avatar's data acts for the avatar in the bearer token. `GetAvatarContext` returns the
caller's own context (another avatar's only for an administrator) and its `bearer_token` field is deprecated and
ignored; `DeleteExternalMemory` deletes only the caller's own memory. Failures report a fixed message with an error id
unless the request itself was invalid.

### Quick example — gRPC completion (grpcurl)

```bash
grpcurl -d '{
  "avatar_id": "00000000-0000-0000-0000-000000000000",
  "provider": "auto",
  "messages": [{ "role": "user", "content": "Explain holons in one sentence." }]
}' -plaintext localhost:5001 oasis.web6.AiService/Complete
```

### Auth

Pass your JWT as gRPC metadata:

```
Authorization: Bearer <token>
```

For avatar-scoped operations without a JWT, pass `avatarid: <guid>` as a metadata header (e.g. gRPC Telemetry usage endpoint).

---

## GraphQL API

WEB6 exposes a HotChocolate GraphQL endpoint at `POST /graphql`. The schema covers all major WEB6 operations as typed queries and mutations — useful for exploratory clients and dashboards that want to fetch exactly the fields they need.

**Endpoint:** `POST /graphql`
**Playground:** `GET /graphql` (HotChocolate Banana Cake Pop UI)

**Authentication:** send `Authorization: Bearer <JWT>` as for REST. Every field needs a signed-in avatar except
the generated REST carriers that are public over REST (for example `healthGet`, which runs the REST operation with the
same rules) and the discovery documents (`mcpDiscovery`, `a2aAgentCard`); the schema itself stays readable. The avatar
always comes from the token: an `avatarId` argument marked deprecated may be left out, and any value other than your own
id is refused. `avatarContext` takes another avatar's id only for an administrator. Fields that change
shared data (`saveHolonicBraidGraph` with the Shared scope, `registerReasoningAgent`, `seedOpenServAgents`,
`trainTaskClassifier`) need an administrator.

### Queries

| Query | Description |
|---|---|
| `aiModels` | List all OpenServ AI models in the FAHRN catalogue |
| `mlModels` | List ML.NET in-process models and their status |
| `telemetry(limit)` / `telemetryHistory(limit)` | Recent telemetry events |
| `agents` | All registered FAHRN reasoning agents |
| `searchMemory(query, avatarId, limit)` | Search external memory providers |
| `avatarContext(avatarId)` | Rich context block for an avatar |
| `resolveDid(did)` | Resolve a W3C DID |
| `externalMemoryProviders` | List configured external memory providers |
| `fahrnBudgetEstimate(taskType, mode, agentCount)` | Cost/token estimate for a dispatch |
| `holonicBraidGraph(taskType)` | Read the cached graph without incrementing reuse |
| `earthHolon` | Get (or create) the root Earth holon |
| `searchHolonMemory(holonId, query, topK)` | Keyword search within a holon (no AI provider call) |
| `semanticSearchHolonMemory(holonId, query, topK, provider)` | Semantic search within a holon (one metered embedding call) |
| `storedKeyProviders` | List providers that have a stored key for you |
| `classifyTask(text)` | ML.NET in-process task classification |
| `analyseSentiment(text)` | ML.NET sentiment analysis |
| `orchestratorAdapters` | List your own registered orchestrator adapters |
| `agentSkill(agentId, category)` | Get a FAHRN agent's skill document |
| `providerStatus(refresh)` | Live health + latency for all AI providers |
| `usageSummary` | Your token and spend summary (read from WEB4 with your bearer) |
| `mcpDiscovery` / `a2aAgentCard` | Discovery documents |
| `a2aTask(id)` | Get an A2A task by ID |

### Mutations

| Mutation | Description |
|---|---|
| `complete(prompt, systemPrompt, provider, model, maxTokens, temperature, avatarId)` | AI completion |
| `generateEmbeddings(inputs, provider, model, avatarId)` | Embed text |
| `generateImage(prompt, provider, model, width, height, avatarId)` | Image generation |
| `dispatchAgent(problem, taskType, avatarId)` | FAHRN dispatch |
| `solveFahrn(problem, avatarId, returnReasoning)` | Full FAHRN solve pipeline |
| `storeMemory(content, provider, avatarId)` | Store to external memory |
| `deleteMemory(provider, id, avatarId)` | Delete from external memory |
| `saveHolonicBraidGraph(taskType, mermaidDiagram, generatedByModel)` | Save a BRAID graph |
| `getOrCreateHolon(level, name, parentHolonId)` | Create/retrieve a holon |
| `setMembraneRule(holonId, ruleJson)` | Set propagation filter |
| `recordHolonMemory(holonId, itemJson)` | Store a memory item |
| `propagateHolonMemoryUp(childHolonId, levels)` | Propagate memory upward |
| `propagateHolonMemory(childHolonId)` | One-hop propagation |
| `upsertKey(provider, apiKey)` | Store one of your provider API keys (sealed with the vault key) |
| `deleteKey(provider)` | Remove one of your stored keys |
| `trainTaskClassifier(problems, labels)` | Train ML.NET classifier |
| `registerOrchestratorAdapter(configJson)` | Register external agent |
| `invokeOrchestrator(requestJson)` | Invoke a registered adapter |
| `registerReasoningAgent(agentJson)` | Register a FAHRN agent |
| `seedOpenServAgents` | Seed default OpenServ agents |
| `evolveAgentSkill(agentId, category)` | Run SkillOpt evolution epoch |
| `createDid(avatarId)` | Create a W3C DID |
| `issueVc(subjectDid, issuerAvatarId, claimsJson)` | Issue a Verifiable Credential |
| `verifyVc(issuerAvatarId, credentialJson)` | Verify a VC |
| `sendA2ATask(problem, taskId)` | Submit an A2A task |
| `cancelA2ATask(id)` | Cancel an A2A task |

### Example query

```graphql
query {
  telemetry(limit: 5) {
    provider
    model
    latencyMs
    estimatedCostUsd
    braidGraphReused
  }
}
```

### Example mutation

```graphql
mutation {
  complete(
    prompt: "Explain holons in one sentence."
    provider: "auto"
    avatarId: "00000000-0000-0000-0000-000000000000"
  ) {
    content
    provider
    model
    estimatedCostUsd
  }
}
```

**Response:**
```json
{
  "result": {
    "did": "did:key:z6Mk...",
    "document": { "@context": [...], "id": "did:key:z6Mk...", "verificationMethod": [...] }
  }
}
```

---

### GET `/v1/auth/did/{*did}`

Resolve a W3C DID using the Universal Resolver.

---

### POST `/v1/auth/vc`

Issue a Verifiable Credential granting a capability to a subject.

**Request body:**
```json
{
  "subjectDid": "did:key:z6Mk...",
  "capability": "read:holonic-memory",
  "avatarId": "00000000-0000-0000-0000-000000000000"
}
```

---

### POST `/v1/auth/vc/verify`

Verify a Verifiable Credential.

**Request body:** the full VC object previously issued.

**Response:**
```json
{
  "result": { "valid": true }
}
```

---

## Keys & Usage

### GET `/v1/keys`

List the AI provider API keys stored for the authenticated avatar (key values are masked).

---

### POST `/v1/keys`

Encrypt and store a provider API key for the authenticated avatar.

**Request body:**
```json
{
  "provider": "openai",
  "apiKey": "sk-..."
}
```

---

### DELETE `/v1/keys/{provider}`

Delete the stored API key for a provider.

---

### GET `/v1/usage`

Read-only projection of the authoritative WEB4 usage ledger for the caller. Requires a bearer token; plan and karma cannot be supplied by the caller. Not itself metered.

**Response** (a limit of 0 means unlimited):
```json
{
  "userId": "...",
  "planId": "silver",
  "karma": 1200,
  "monthlyRequests": 4210,
  "dailyCalls": 37,
  "dailyTokens": 48000,
  "reservedTokens": 0,
  "monthlySpendUsd": 1.82,
  "dailyCallLimit": 125000,
  "dailyTokenLimit": 1000000,
  "monthlyBudgetUsd": 14,
  "dailyCallsRemaining": 124963,
  "dailyTokensRemaining": 952000,
  "monthlyBudgetRemainingUsd": 12.18,
  "updatedAtUtc": "2026-09-28T10:00:00Z"
}
```

---

## ML.NET In-Process Machine Learning

### GET `/v1/ml/models`

List in-process ML models and their current status (`trained` or `heuristic_fallback`).

---

### POST `/v1/ml/classify-task`

Classify a problem string to a FAHRN task category. Uses the in-process ML.NET SDCA model if trained, otherwise falls back to keyword heuristics. Zero latency — no API call.

**Request body:**
```json
{ "text": "Write a recursive algorithm to traverse a binary tree." }
```

**Response:**
```json
{ "result": { "taskType": "code" } }
```

**`taskType` values:** `code`, `reasoning`, `writing`, `mathematics`, `legal`, `architecture`, `real-time`, `general`

---

### POST `/v1/ml/sentiment`

Sentiment analysis.

**Request body:**
```json
{ "text": "This solution is excellent and well-designed." }
```

**Response:**
```json
{ "result": { "sentiment": "Positive" } }
```

---

### POST `/v1/ml/train`

Train the task classifier from labelled samples. Requires at least 10 samples. The trained model is saved to disk and used immediately.

**Request body:**
```json
{
  "samples": [
    { "problem": "Debug this null pointer exception", "taskType": "code" },
    { "problem": "Prove the Pythagorean theorem", "taskType": "mathematics" }
  ]
}
```

---

## Avatar Context

### GET `/v1/context/avatar/{avatarId}`

Get a rich context block for an avatar — karma score, active quests, installed OAPPs, Web7 consciousness spaces, Web8 mesh nodes. Used by FAHRN to provide background context to agents.

---

## Telemetry & Observability

### GET `/metrics`

Prometheus scrape endpoint. Returns metrics in the standard Prometheus text format. Scrape this with Prometheus, Grafana Agent, Datadog Agent, or any OpenMetrics-compatible collector.

Available metrics: `web6_completion_requests_total`, `web6_fahrn_dispatches_total`, `web6_braid_graph_reuses_total`, `web6_cache_hits_total`, `web6_prompt_tokens`, `web6_completion_tokens`, `web6_request_latency_milliseconds`, `web6_estimated_cost_usd`, `web6_errors_total`.

All metrics are labelled by `provider` and `model`. See the Getting Started Guide section 14 for the full metric table and PromQL examples.

---

### OpenTelemetry (OTLP)

WEB6 exports distributed traces via OTLP. Set `OTEL_EXPORTER_OTLP_ENDPOINT=http://your-collector:4317` to export to Jaeger, Grafana Tempo, Datadog, Honeycomb, or any OTLP-compatible backend. The service name in traces is `oasis-web6`. No other configuration required.

---

### GET `/v1/telemetry/stream`

Real-time SSE stream of your own per-request telemetry events (an admin sees every avatar's). Returns `text/event-stream`. Ring buffer of 500 events; new subscribers receive events as they arrive. The stream ends after 5 minutes, or when the access token it was opened with expires if that comes first, with a final `event: end`; reconnect with a current token.

Each event:
```
data: {"provider":"anthropic","model":"claude-sonnet-5","promptTokens":42,"completionTokens":318,"totalTokens":360,"costUsd":0.0012,"latencyMs":820,"timestampUtc":"2026-07-11T09:15:32Z"}
```

---

### GET `/v1/telemetry/history`

Historical telemetry replay from the in-process ring buffer: your own events, or every avatar's for an admin.

**Query params:** `limit` (default 50, max 500)

---

## WebSocket Sessions

### GET `/v1/ws/session`

Upgrade to a WebSocket connection for a bidirectional agent session.

The session ends after 1 hour, or when the access token it was opened with expires if that comes first; a session with no
client message for 10 minutes (a `ping` counts) is closed. The connection is then dropped and the client reconnects with
a current token. Each message is admitted by the usage ledger with the bearer. The model sees at most the latest 40
messages of earlier turns.

**Client → Server message types:**

| Type | Payload | Description |
|---|---|---|
| `message` | `{ "content": "..." }` | Send a user message, triggers a completion |
| `tool_result` | `{ "toolCallId": "...", "result": "..." }` | Feed a tool result back |
| `interrupt` | — | Interrupt the current generation |
| `ping` | — | Keepalive ping |

**Server → Client message types:**

| Type | Payload | Description |
|---|---|---|
| `session_started` | `{ "sessionId": "..." }` | Session initialised |
| `chunk` | `{ "delta": "...", "provider": "..." }` | Streaming token chunk |
| `tool_call` | `{ "toolCallId": "...", "name": "...", "arguments": {} }` | Model is calling a tool |
| `done` | `{ "totalTokens": N, "costUsd": N }` | Generation complete |
| `error` | `{ "message": "..." }` | Error occurred |
| `pong` | — | Keepalive response |

---

## Health & Providers

### GET `/v1/health`

API health check. No authentication required.

```json
{ "status": "ok", "version": "3.0", "timestamp": "2026-12-21T12:00:00.0000000Z",
  "workers": [ { "name": "schedules", "status": "running", "lastSuccessUtc": "2026-12-21T11:59:50Z", "consecutiveFailures": 0, "lastFailure": null } ] }
```

`workers` reports each background worker: `running`, `retrying` (failing polls are retried with backoff from the poll
interval up to 5 minutes; `lastFailure` names the exception type only), `stopped` or `shut-down`. A worker that stopped
while the service runs turns the answer into `503` with `"status": "degraded"`.

---

### GET `/v1/providers/status`

Live health and latency check for every configured AI provider. Makes a minimal test call to each.

**Response:**
```json
{
  "result": {
    "openai":    { "healthy": true,  "latencyMs": 210 },
    "anthropic": { "healthy": true,  "latencyMs": 340 },
    "groq":      { "healthy": true,  "latencyMs": 95  },
    "ollama":    { "healthy": false, "error": "Connection refused" }
  }
}
```

---

## MCP & Discovery

### POST `/mcp`

Hosted MCP endpoint (Streamable HTTP, stateless) serving all 514 OASIS MCP tools. Requires `Authorization: Bearer <OASIS JWT>`; send one JSON-RPC message per request (batches return `400 MCP_BATCH_UNSUPPORTED`).

- **Metering:** each `tools/call` is reserved and settled through the WEB4 subscription ledger: provider-calling AI tools as `ai.tokens`, all others as one `api.request`. `initialize`, `tools/list`, `ping` and notifications are free. Send an `Idempotency-Key` per `tools/call` and reuse it on retry; without one, a fresh key is assigned. Responses carry `X-OASIS-Operation-Id`.
- **Authorization:** the call runs as the bearer's avatar. Acting-identity arguments (`avatarId`, `fromAvatarId`, `ownerAvatarId`, `email`, `username`, and `AvatarId`/`MintedByAvatarId`/`CreatedBy…` inside JSON arguments) must be the caller's unless the caller is a Wizard; an omitted `avatarId` is filled with the caller's. Bulk and platform-administration tools are Wizard-only. A refused call returns a tool error with code `MCP_TOOL_FORBIDDEN` and settles as failed.

---

### GET `/.well-known/mcp.json`

MCP discovery document — lists the MCP server name, version, and capabilities so MCP clients can auto-configure.

---

### GET `/.well-known/agent.json`

A2A agent card — describes this OASIS instance as an A2A-compatible agent (name, capabilities, task input/output schema, authentication requirements).

---

## Subscription Plans & Model Tiers

Access is governed by the avatar's **WEB4 subscription plan** (Free, Bronze, Silver, Gold, Enterprise), resolved by WEB4 from the bearer token. `avatarId`, plan or karma values in a request body or JWT are ignored for billing and limits. Karma only multiplies the daily call limit within the plan.

Every model in the catalogue (`GET /v1/models`) carries a minimum plan; `GET /v1/models?plan=Bronze` lists what is reachable at a plan. Plan-based downgrade rules exist in `KarmaGateManager` (Free → local models, Bronze → cheap cloud, Silver → mid-tier, Gold/Enterprise → premium) but are **not currently enforced at call time**. The usage limits are.

See [WEB6 Quotas & Tiers](WEB6_Quotas_and_Tiers.md) for prices, per-plan limits and karma multipliers.

### Billable-call requirements

- `Authorization: Bearer <jwt>` and an `Idempotency-Key` header. Reuse the key on retries; use a new key for new work.
- The response carries an operation ID for the usage record.
- `503 SETTLEMENT_PENDING` means the provider call ran but WEB4 was unreachable; the usage is stored and settled automatically. Do not resubmit with a new key.

---

## AsyncAPI Specification

WEB6 exposes an AsyncAPI 2.6 specification describing all real-time streaming channels (SSE and WebSocket).

### GET `/asyncapi.json`

Returns the full AsyncAPI specification in JSON format.

**Response:** `Content-Type: application/json` — AsyncAPI 2.6 document.

### GET `/asyncapi.yaml`

Returns the same specification in YAML format.

**Response:** `Content-Type: text/yaml`

**Channels described:**

| Channel | Transport | Description |
|---|---|---|
| `/v1/complete/stream` | SSE | Streaming completion chunks; POST CompletionRequest with `stream: true` |
| `/v1/telemetry/stream` | SSE | Real-time provider telemetry events (latency, tokens, errors) |
| `/a2a/tasks/{taskId}/events` | SSE | A2A task lifecycle events (submitted → working → completed) |
| `/v1/ws/session` | WebSocket (WSS) | Bidirectional persistent session chat with holonic memory |

---

## Error Reference

| HTTP Status | Meaning |
|---|---|
| `400` | Bad request — missing or invalid parameters |
| `401` | Unauthenticated — JWT bearer token missing or expired |
| `403` | Forbidden — avatar does not have permission |
| `404` | Not found — holon, agent, or resource not found |
| `429` | Usage limit exceeded — `MONTHLY_REQUEST_LIMIT_EXCEEDED`, `DAILY_CALL_LIMIT_EXCEEDED`, `DAILY_TOKEN_LIMIT_EXCEEDED` or `MONTHLY_BUDGET_EXCEEDED` |
| `503` | `SETTLEMENT_PENDING` — call executed, usage settlement queued |
| `500` | Internal server error. The body carries a fixed message with an error id (`The request failed on the server. Error id: 1a2b3c4d5e6f.`); quote the id when reporting it. Exception text is never returned. |

Error messages from gRPC replies follow the same rule: a problem with the request keeps its message, anything else is a
fixed message with an error id.

---

## See also

- [WEB6 MCP Tool Reference](WEB6_MCP_Tool_Reference.md)
- [WEB6 User Guide](WEB6_User_Guide.md)
- [WEB4 API Reference](../WEB4_OASIS_API_Documentation.md)
