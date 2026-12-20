# Founders activation service (internal WEB4)

Founders uses this service-to-service REST protocol to retain activation eligibility after an emailed link expires. All pending records are private, service-owned holons and each transition uses the observed native revision. A link lasts 30 days. A replacement invalidates the previous link, and only one concurrent claim can be acknowledged. No plaintext activation key or buyer password is stored in the holon.

Configure `FoundersActivation__ServiceAvatarId` with the dedicated Founders service Wizard's avatar ID for that environment, and `FoundersActivation__Authority` with the existing DNA-authorized concrete write provider. Missing configuration fails closed. Calls authenticate with the service's WEB4 bearer token. The service ID must match even when another Wizard signs in. Never place a service credential or issued activation key in public browser code, logs, or general-purpose tools.

All operations are JSON `POST` requests under `/api/founders/activation`. A successful response contains the normal `OASISResult` result. An unauthorized service receives HTTP 403, unavailable authority receives HTTP 503, and a rejected transition receives HTTP 400.

| Operation | Request fields | Result |
| --- | --- | --- |
| `register` | `email`, `orderId`, `buyerAvatarId`, `username` | Immutable buyer and order binding, state `registered`. Register only after verifying the paid order and identifying the newly provisioned avatar. |
| `read` | `email` | Order ID, buyer avatar ID, username, state, optional expiry. |
| `issue` | `email`, `orderId`, `confirmMinted` | One plaintext key once, for delivery only to the paid order's email. The first issue requires the service to confirm the mint. Subsequent resend may use the durable issued or minted state without a Redis order pointer. |
| `claim` | `email`, `key`, `claimId` | Acknowledged single-use claim and buyer identity. Claim the link before verifying the email or setting the password. |
| `finish` | `email`, `claimId`, `activated` | State `consumed` after confirmed password activation, or `minted` after an explicit, definite pre-password failure. An uncertain password update must be reconciled before changing the claim. |

The full WEB4 Postman collection contains the five service operations. The API surface allowlist explicitly records their private REST-only scope, following the internal service allowance precedent. General-purpose browser SDK, MCP, GraphQL and gRPC tools do not expose the one-time activation credential. The public OPORTAL activation form continues to use the Founders server's public activation and resend routes.
