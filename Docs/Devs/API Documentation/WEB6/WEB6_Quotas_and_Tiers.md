# WEB6 — Plans, Quotas & Metering

*Enforcement verified against source: 2026-12-24. Plan limits and karma multipliers: 2026-12-06. Other sections: 2026-09-28.*

**WEB4**, which holds the WEB6 plans, limits and billing, is the single subscription and usage authority for WEB5–WEB10. WEB6 does not keep its own counters. It reserves each billable operation with WEB4, runs the provider call, measures what was used, and settles that usage back to WEB4's transactional ledger.

For the full protocol see [WEB4 Subscription Usage Ledger](../../../WIP/Subscriptions/WEB4_SUBSCRIPTION_USAGE_LEDGER.md) and the [operations runbook](../../../WIP/Subscriptions/WEB4_SUBSCRIPTION_USAGE_OPERATIONS.md).

---

## 1. Plans

| Plan | Price | Monthly requests | Storage | Support | Intended for |
|---|---|---:|---|---|---|
| Free | £0 | 30,000 | — | Community | Evaluation |
| Bronze | £9/mo | 300,000 | 1 GB | Community | Developer entry tier |
| Silver | £29/mo | 3,000,000 | 10 GB (planned) | Email | Individual developers, small projects |
| Gold | £99/mo | 30,000,000 | 100 GB (planned) | Priority + SLA | Teams and production applications |
| Enterprise | Custom (contact sales) | Unlimited | Unlimited | Dedicated + SLA/SSO | Unlimited usage, custom contracts |

Plans are listed by `GET /api/subscription/plans` on WEB4 and purchased through Stripe checkout. Your plan is resolved by WEB4 from your authenticated avatar. Plan or karma values in a JWT are never trusted, and the request body cannot choose the billing identity.

---

## 2. Usage limits

Where subscription metering is enabled on a deployment, WEB6 reserves each metered call with WEB4 before any provider work starts. A call that would go over a limit below is refused and nothing is executed. Metered calls are the endpoint families in section 5, REST requests other than GET, HEAD and OPTIONS, and MCP tool calls, GraphQL, gRPC and WebSocket messages. A REST read that makes no provider call is not counted. The exemptions in section 5 apply.

| Plan | Monthly requests | Daily calls (before karma) | Daily tokens | Monthly AI budget (USD) |
|---|---:|---:|---:|---:|
| Free | 30,000 | 1,000 | 50,000 | $1 |
| Bronze | 300,000 | 10,000 | 250,000 | $4 |
| Silver | 3,000,000 | 100,000 | 1,000,000 | $14 |
| Gold | 30,000,000 | 1,000,000 | 5,000,000 | $50 |
| Enterprise | Unlimited | Unlimited | Unlimited | Unlimited |

- Daily counters reset at 00:00 UTC. Monthly counters follow the UTC calendar month.
- Amounts already reserved by in-flight calls count against your limits until they settle.

### Karma multiplier (daily calls only)

Karma raises the **daily call** limit within your plan. It does not change monthly requests, daily tokens, budget or model access. WEB4 reads your karma itself.

| Karma | Multiplier |
|---|---|
| 0 – 499 | 1× |
| 500 – 999 | 1.1× |
| 1,000 – 4,999 | 1.25× |
| 5,000 – 19,999 | 1.5× |
| 20,000 – 99,999 | 2× |
| 100,000+ | 3× |

| Plan | 0 karma | 1k karma | 20k karma | 100k karma |
|---|---:|---:|---:|---:|
| Free | 1,000 | 1,250 | 2,000 | 3,000 |
| Bronze | 10,000 | 12,500 | 20,000 | 30,000 |
| Silver | 100,000 | 125,000 | 200,000 | 300,000 |
| Gold | 1,000,000 | 1,250,000 | 2,000,000 | 3,000,000 |
| Enterprise | ∞ | ∞ | ∞ | ∞ |

### Limit errors

Exceeding a limit returns HTTP `429` with one of these codes:

`MONTHLY_REQUEST_LIMIT_EXCEEDED` · `DAILY_CALL_LIMIT_EXCEEDED` · `DAILY_TOKEN_LIMIT_EXCEEDED` · `MONTHLY_BUDGET_EXCEEDED`

Missing or inactive subscriptions return `SUBSCRIPTION_REQUIRED` or `INACTIVE_SUBSCRIPTION`.

---

## 3. Calling the API

Billable calls require:

- a valid bearer token, and
- an `Idempotency-Key` header. Reuse the same key when retrying so a retry is never charged twice. A key cannot be reused with a changed request. Use a new key for new work.

Each billable response includes an **operation ID** you can use to look up its usage record.

If WEB4 is briefly unavailable after your provider call has already run, you receive HTTP `503` `SETTLEMENT_PENDING` with the operation ID. The usage is stored durably and settled automatically. Do not resubmit the call with a new key.

Streaming (SSE) responses are currently delivered once settlement is acknowledged rather than incrementally over HTTP. WebSocket sessions (`/v1/ws/session`) reserve and settle per message, and each message needs its own idempotency key.

---

## 4. Model access by plan

Each model in the catalogue carries a minimum plan.

| Plan | Intended model access |
|---|---|
| Free | Local / self-hosted (Ollama, GPT4All, VLLM, Jan, Llamafile, GaiaNet, custom endpoints), plus selected free cloud models |
| Bronze | Cheap cloud: gpt-4o-mini, claude-haiku, gemini-flash, groq, mistral-small, deepseek-chat, cerebras, Venice, OrcaRouter |
| Silver | Mid-tier: gpt-4o, claude-sonnet, gemini-pro, mistral-large, command-r+, llama-3.1-70b, Bedrock, Azure OpenAI |
| Gold | Premium: gpt-5, o1, o3, claude-opus, gemini-ultra, grok-3 |
| Enterprise | All models; priority routing (planned) |

`GET /v1/models?plan=<Plan>` lists the models reachable on a plan, with each model's required plan and its input/output price per million tokens.

Where metering is enabled, each provider call is checked against the plan WEB4 authorises: a model whose minimum plan is higher is not called, and automatic model selection only picks models the plan includes. The catalogue is authoritative for each model's minimum plan; the table above is a guide.

Planned: automatic downgrade rules based on karma, and priority routing for Enterprise.

---

## 5. What is metered

Each billable endpoint is tagged with a meter category:

- **`ai.tokens`** — calls that reach an AI provider. WEB4 reserves a conservative upper bound of tokens and USD up front, then settles the measured tokens and cost. Unknown prices or unsupported measurement paths fail before any provider work happens.
- **`api.request`** — included requests (no provider cost), counted against monthly requests.

Failures and cancellations still settle any cost that was measured. An HTTP error does not mean the provider charged nothing.

### Metered endpoint families (24 controllers)

Completions (`/v1/complete`, `/v1/complete/stream`, `/v1/chat/completions`, `/v1/ws/session`), video, images, speech, batch, rerank, embeddings, moderation, FAHRN solve, reasoning network, GraphRAG, A2A, classification, extraction, search, documents, fine-tuning, guardrails, prompt, memory / holonic memory, code, translation, plus GraphQL, MCP and gRPC provider calls.

### Not metered

`/v1/usage`, health, discovery, swagger/openapi, `.well-known` and metrics endpoints. Anonymous endpoints are also exempt.

---

## 6. Pricing catalogue

Provider costs are calculated from the reviewed model catalogue, `web6-model-catalogue.json`; `GET /v1/models` lists the current models. The catalogue version is recorded on every operation, so historical usage can always be tied to the prices used.

Price lists for individual models are available at runtime from `GET /v1/models` (`inputPerMillionUSD`, `outputPerMillionUSD`, context window, required plan).

Amounts are stored as exact decimals and rounded once, at the invoice boundary.

Local / self-hosted models have zero marginal provider cost.

---

## 7. Checking your usage

- `GET /v1/usage` — WEB6 usage and quota summary for your avatar.
- `GET /api/subscription/usage` (WEB4) — authoritative plan, usage and billing-facing totals.

See the [WEB4 Subscription API](../WEB4%20OASIS%20API/Subscription-API.md) for the full contract.

---

## Retired behaviour

The following are no longer part of WEB6 and should not be relied on:

- WEB6-local quota counters, the `authorize-request` counter (returns `410`) and JWT plan/karma decisions
- Per-minute burst limits and the `X-RateLimit-*` / `X-Karma-Multiplier` response headers
- Quota alert webhooks (`WEB6_QUOTA_WEBHOOK_URL`)
- Learned rates as a billing input. The cost learner (`GET/DELETE /v1/admin/config/observed-costs`, admin only) still runs, but it only affects the advisory `estimatedCostUSD` shown on responses. Billed cost comes solely from the reviewed catalogue and measured provider receipts.

---

## Open items

1. Automatic karma-based downgrade rules and Enterprise priority routing are planned (see section 4).
2. Provider measurements and reviewed price catalogues must be configured before paid execution is enabled in each environment.
3. Enterprise pricing and limits are set per contract.
