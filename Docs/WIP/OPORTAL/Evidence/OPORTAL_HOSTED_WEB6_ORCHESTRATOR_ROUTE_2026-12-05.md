# Hosted WEB6 Orchestrator route readback — 5 December 2026

At 07:51 UTC, after OASIS Development `cae5b8bdb875ff37c1b43dfb334907bd2e86f2ae` pinned WEB6 `9ffe16eb893a24584232deabbd4252b062d4966b`, Mike (GPT) checked the shipping WEB6 development hostname without an avatar session. `GET /v1/health` and `GET /swagger/v2/swagger.json` returned HTTP 200. The generated OpenAPI document omitted both Orchestrator routes, and `GET /v1/orchestrators` returned HTTP 404. The dev endpoint had not exposed the newly qualified implementation at observation time.

The isolated browser qualification remains accepted. Hosted route and authenticated acceptance are open. [Isolated evidence](OPORTAL_ISOLATED_WEB6_ORCHESTRATOR_2026-12-05.md).

## 09:40 UTC follow-up

The development OpenAPI document now registers both `GET /v1/orchestrators` and `POST /v1/orchestrators/invoke`. A signed-out GET to the deployed list returned HTTP 401. This verifies the rollout and the signed-out boundary. Authenticated hosted list and invocation remain open.
