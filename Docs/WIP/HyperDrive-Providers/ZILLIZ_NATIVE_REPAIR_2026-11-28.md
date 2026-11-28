# Zilliz native storage repair

## 2026-11-28 — Zilliz native adapter repair in progress

Claimed by gpt-hyperdrive on work/gpt-zilliz-native. Replaced the stale REST storage implementation with the maintained Milvus protocol contracts, specialized for Zilliz identity: canonical StoredRecordJson, explicit provisioned-schema validation, acknowledged native writes, graph/soft-delete behavior and real errors. Canonical Milvus/CQL sources are unchanged. A fresh first-party Milvus container checks the actual shipping Zilliz constructor, 26 sync + 26 async and two storage-key round trips. Hosted Zilliz Cloud/TLS/IAM/retained-data and other interface acceptance remain separate; baseline stays 127/163 until CI evidence is accepted.

All runtime/container/cache/build outputs are owned disposable CI resources, with an always-run exact cleanup assertion. No local environment/download/build/database/output is created. Shared Atlas calls: zero; protected deliveries 535/543 untouched; no DNA or deployed workers changed.

Protocol sources: https://docs.zilliz.com/reference/restful/describe-collection-v2 and https://docs.zilliz.com/docs/connect-to-clusters .

## 2026-11-28 — Zilliz native storage accepted: 128/163

CI46203812436 on 06d09a8db363ab5fefb51f0087e5c992b7dc5e97 passed26async+26sync, plus2actual Zilliz provider-key round trips with no inner Milvus key. Independent native reads: oasis_avatars0, oasis_avatar_details0, oasis_holons0. Artifact15286738494 (2729bytes, SHA256 bb6ac6fedc70910b85341a45c73d969369d7be5fb43239ab14f56fdffe8d25c1). All5owned cleanup assertions true; no local runtime/build/download/output. Hosted Zilliz Cloud/TLS/IAM/retained data and other interfaces remain separate. Canonical Milvus/CQL code untouched. Hash-bound registry96/128; original reconciliation38/70,32missing; no accepted suite reruns. Seven deployment statuses for previous Developmenteef6961382fb were read back successful; that is metadata, not hosted or loaded-DNA acceptance. Shared Atlas calls0, deliveries535/543 untouched, workers/DNA unchanged; no new David action.
