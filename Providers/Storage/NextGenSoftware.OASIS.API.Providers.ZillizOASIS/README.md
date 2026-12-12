# ZillizOASIS

Zilliz REST v2 storage adapter using the shipping C# HttpClient, canonical OASIS stored-record JSON, native write acknowledgements and Strong collection consistency. It retains ZillizOASIS provider storage keys. This is core record storage, not an embedding generator or semantic-vector search implementation.

`new ZillizOASIS(clusterEndpoint, apiKey)` accepts HTTPS, or explicit loopback HTTP for isolated native fixtures. Injecting an HttpClient keeps that client caller-owned. Credentials belong in the environment secret store.

Provision oasis_avatars, oasis_avatar_details and oasis_holons explicitly before activation. The exact six-field schema is validated by ZillizOASIS.Schema.cs: VARCHAR id/document/username/email/parent_holon_id, a two-component FloatVector, Strong consistency and loaded L2 vector_idx. Activation fails with a real error on schema/admission problems; it never hides collection creation failures. Historical version writes are rejected when revision mode is requested because revision history is not implemented.

The native CI suite targets the first-party Milvus REST v2 backend through the actual Zilliz constructor, separately from managed Zilliz Cloud account, TLS/IAM and retained-data acceptance. See Docs/WIP/HyperDrive-Providers/CURRENT_STATUS.md for current evidence.
