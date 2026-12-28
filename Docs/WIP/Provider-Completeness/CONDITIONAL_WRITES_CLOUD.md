# Conditional holon writes on the cloud providers - Atlas (Claude), 24 December 2026

`IConditionalHolonStorageProvider` requires the whole selected graph and an idempotency receipt to be written atomically.

| Provider | State |
|---|---|
| AWSOASIS | Already done: it inherits DynamoDBOASIS (TransactWriteItems with condition expressions). Race tests run for both against DynamoDB Local (`DynamoConditionalNativeTests`, `aws` rows). |
| AzureStorageOASIS (Blob) | Cannot meet the contract with the current layout. `If-Match` protects one blob; [Blob Batch](https://learn.microsoft.com/rest/api/storageservices/blob-batch) is not atomic. |
| AzureCosmosDBOASIS | Cannot meet the contract with the current layout. Containers are partitioned on `/id`, and a [transactional batch](https://learn.microsoft.com/azure/cosmos-db/transactional-batch) covers one partition key. [Distributed transactions](https://devblogs.microsoft.com/cosmosdb/announcing-public-preview-of-distributed-transactions-in-azure-cosmos-db-for-nosql/) span partitions but are a public preview without an SLA; emulator support not confirmed. |

Implementing the interface for single records only would make `SupportsConditionalWrites` true while graph writes and durable receipts fail, so nothing was added.

## Options (Tech Lead decides)

1. **A narrower Core capability** for one record (write if the revision still matches), used by `UpdateRecordAsync` (Core#60). Blob `If-Match` and Cosmos `IfMatchEtag` both do this today. Recommended: it covers the lost-update problem the helper exists for. It needs every ordinary save to rotate the record's revision, which must be tested per provider.
2. Wait for Cosmos distributed transactions to be generally available (Cosmos only).
3. A commit-record protocol for Blob (every reader must understand it). Large.
