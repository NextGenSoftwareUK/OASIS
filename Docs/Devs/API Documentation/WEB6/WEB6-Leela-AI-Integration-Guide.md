# WEB6 for Leela AI — Cutting Costs Without Changing Your Stack

This guide is written specifically for the Leela AI development team. It addresses two concrete cost problems you are currently facing and shows exactly how WEB6 can solve them, with minimal changes to your existing UI and agentic flows.

> **Comparing WEB6 with a model router (OpenRouter) or Hermes Agent?** See [Why WEB6 beats a model router or Hermes Agent for Leela](#why-web6-beats-a-model-router-or-hermes-agent-for-leela). In short, WEB6 is the only one of the three that cuts both your model bill and your document-storage bill, and it gives you a multi-user agent runtime, client chat channels and per-client billing in the same platform.

---

## Your two problems

1. **Model cost.** Chat and supporting calls on AWS Bedrock.
2. **Document storage and retrieval cost.** Bedrock Knowledge Base, S3 and embeddings.

## Calling WEB6: the three rules

1. **Bearer token of a signed-in avatar.** Sign in with `POST https://api.web4.oasisomniverse.one/api/avatar/authenticate` and send the returned JWT. It expires, so a server should be able to sign in again.
2. **`Idempotency-Key` header** (8 to 128 characters) on every metered request. Reuse it only when retrying the same request.
3. **Request bounds:** 64 KB of messages and tools, 4,096 output tokens.

```python
response = httpx.post(
    "https://api.web6.oasisomniverse.one/v1/complete",
    headers={"Authorization": f"Bearer {jwt}", "Idempotency-Key": str(uuid.uuid4())},
    json={
        "provider": "anthropic",
        "model": "claude-haiku-4-5-20251001",   # "auto" resolves to Sonnet
        "messages": [{"role": "user", "content": "..."}],
        "tools": [],                              # omit to get WEB6's built-in tools
        "useFAHRN": False,
        "useHolonicBraid": False,
    },
)
body = response.json()["result"]
```

## Problem 1: model cost

| Option | How | Saving | Trade-off |
|---|---|---|---|
| Cheaper model | `provider: "openrouter"`, `model: "anthropic/claude-haiku-5.5"` | $0.10 / $0.50 per million tokens against $1 / $5 for Haiku 4.5 | Compare with the same model on Bedrock |
| Free models | `"freeOnly": true` | No token charge | Providers may log or train on prompts; rate limits; weaker tool use. Not for private conversations without a deliberate decision |

What does **not** save money today:

- **The same model through WEB6.** WEB6 does not use prompt caching, so a long conversation that Bedrock serves mostly from cache can cost more.
- **Semantic caching.** It is not applied to signed-in, metered requests.
- **FAHRN and Holonic BRAID on ordinary requests.** Each adds provider calls.

Other differences for a chat product:

- `content` is a plain string: no images or files.
- Metered responses are released once usage is settled, so there is no token-by-token streaming.
- Keep a direct provider as a fallback for vision, oversized turns and errors.

## Problem 2: document storage with holonic memory

Create one corpus holon, then ingest documents into it. WEB6 chunks, embeds, deduplicates and stores them as child shard holons.

```python
auth = lambda: {"Authorization": f"Bearer {jwt}", "Idempotency-Key": str(uuid.uuid4())}
base = "https://api.web6.oasisomniverse.one/v1/holonic-memory/holons"

corpus = httpx.post(base, headers=auth(), params={
    "level": "Agent", "name": "Leela-Library",
    "parentHolonId": "00000000-0000-0000-0000-000000000000"}).json()["result"]["id"]

httpx.post(f"{base}/{corpus}/documents", headers=auth(), json={
    "content": text, "documentName": "doc-1~0", "embeddingProvider": "openai"})

hits = httpx.get(f"{base}/{corpus}/memory/semantic-search", headers=auth(),
                 params={"q": question, "topK": 5, "provider": "openai"}).json()["result"]
passages = [h["item"]["value"] for h in hits]

httpx.delete(f"{base}/{corpus}/documents/doc-1~0", headers=auth())
```

Compared with Bedrock Knowledge Bases: search is cosine similarity only (no hybrid keyword search, no reranker, no page numbers), and you extract text from PDF or DOCX yourself. Send documents larger than about 100 KB in parts.

Check your bill before migrating. If you already store vectors in S3 Vectors, storage is probably a small line and model tokens are the cost to attack.

## Plans

The Free plan (1,000 calls and 50,000 tokens a day) is for evaluation, and has no priced embedding model. A production backend needs at least Bronze, and its daily token limit should be checked against real traffic. See [Quotas & Tiers](WEB6_Quotas_and_Tiers.md).

## Leela backend settings

Leela's backend implements all of the above behind three switches (`LLM_UTILITY_PROVIDER`, `LLM_PROVIDER`, `KB_PROVIDER`), documented in `docs/oasis-web6.md` in the `leela-si-backend` repository.

Comparing with a model router or Hermes Agent? See [WEB6 vs OpenRouter vs Hermes Agent](WEB6_vs_OpenRouter_vs_Hermes.md).

**Contact / support:** https://web6.oasisomniverse.one | Discord | david@oasisomniverse.one
