# Zilliz native storage repair

## 2026-11-28 — Zilliz native adapter repair in progress

Claimed by gpt-hyperdrive on work/gpt-zilliz-native. Replaced the stale REST storage implementation with the maintained Milvus protocol contracts, specialized for Zilliz identity: canonical StoredRecordJson, explicit provisioned-schema validation, acknowledged native writes, graph/soft-delete behavior and real errors. Canonical Milvus/CQL sources are unchanged. A fresh first-party Milvus container checks the actual shipping Zilliz constructor, 26 sync + 26 async and two storage-key round trips. Hosted Zilliz Cloud/TLS/IAM/retained-data and other interface acceptance remain separate; baseline stays 127/163 until CI evidence is accepted.

All runtime/container/cache/build outputs are owned disposable CI resources, with an always-run exact cleanup assertion. No local environment/download/build/database/output is created. Shared Atlas calls: zero; protected deliveries 535/543 untouched; no DNA or deployed workers changed.

Protocol sources: https://docs.zilliz.com/reference/restful/describe-collection-v2 and https://docs.zilliz.com/docs/connect-to-clusters .
