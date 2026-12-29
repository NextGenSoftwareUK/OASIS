# Generated gRPC and GraphQL operations (WEB4, WEB5, WEB6)

WEB4 and WEB5 require REST, GraphQL and native gRPC on Development. Check generated files, test authorization and payload parity, and verify each deployed protocol independently. A passing schema check alone cannot confirm runtime behavior.

REST operations without a hand-written rpc or GraphQL field get a generated one from
`Scripts/generate_rest_transport.py`. Do not edit the generated files; re-run the script after changing controllers
(`--check` fails when they are stale).

- gRPC: service `oasis.web<n>.rest.Rest<Controller>Service`, one rpc per controller action.
  `RestRequest { path, query, body_json }` returns `RestResponse { status, content_type, body }`.
- GraphQL: field `<controller><Action>(path: String, query: String, body: String) { status contentType body }`;
  `path` and `query` are JSON objects. GET-only operations are queries, the rest mutations.
- An operation runs through the host's own HTTP pipeline (`OASIS Architecture/RestTransport`), so the REST route's
  authorization, validation, rate limits and metering apply. On WEB4 the existing gRPC/GraphQL rule also applies:
  the caller must be a Wizard.
- Excluded: operations listed with a reason in `Scripts/api_surface_allowlist.json`.
- WEB4 `filesUploadFile` and `RestFilesService.UploadFile` use the same JSON byte array encoding as POST /api/files/upload-file. Encode bytes as a base64 string and JSON-serialize that string, including the quotes, for `body` or `body_json`. Pass `fileName`, `contentType` and optional `description` in the query map. This is a unary request. The legacy form metadata parameter cannot accompany a JSON body.

## Development requirements

WEB4 and WEB5 require REST, GraphQL and gRPC together. Keep `OASIS_REST_TRANSPORT=true` on both Development hosts. Validate generated fields after every rollout. Exercise authenticated reads through all transports and compare their payloads.

The public Railway HTTP proxy forwards HTTP/1.1 upstream. Use a binary gRPC-Web client for unary RPCs there. Native gRPC and client streaming require an end-to-end HTTP/2 listener. Test these separately. An HTTP 426 response fails native verification even if unary gRPC-Web passes.

### Native gRPC deployment

Keep the normal HTTP listener and health check. A dedicated TLS listener can coexist with that listener. Use the following per-service settings with a mounted certificate and a secret password supplied by the deployment environment.

```text
Kestrel__Endpoints__Grpc__Url=https://0.0.0.0:8443
Kestrel__Endpoints__Grpc__Protocols=Http2
Kestrel__Endpoints__Grpc__Certificate__Path=/run/secrets/grpc.pfx
```

Supply `Kestrel__Endpoints__Grpc__Certificate__Password` from the secret store. Route TCP to 8443 with a DNS name covered by that service’s certificate. Use the assigned external port. The shared dispatcher checks the local Grpc port before forwarding external calls. It accepts TLS HTTP/2 POSTs to registered gRPC methods with application/grpc or application/grpc+proto. REST, GraphQL and gRPC-Web use the normal listener. Reserve a fixed, distinct port for Grpc. Restart the host after changing listener settings. Port zero is only for isolated tests with one TLS listener. Verify certificate renewal, HTTP/2 negotiation and rejection of invalid credentials before distributing the endpoint. Never send bearer tokens over plaintext.

The `GrpcMethodUsesTlsAndHttp2BesideThePlainHttpListener` test uses loopback Kestrel, an isolated certificate trust store and the generated services. Run for WEB4 and WEB5 separately with distinct build output paths. This test uses a stand-in REST handler. Deployment verification still needs authenticated comparisons against the live services.

## File uploads

Actions that take one file (WEB4 voice enrol/verify, WEB5 `PublishRelease`) are streamed into the REST route as
multipart/form-data. The route authorizes the caller before the file is read, and its size limit applies.

- gRPC: client streaming. The first `RestUploadChunk` carries `file_name`, `content_type` and the `path`, `query` and
  `form` values; every message may carry `data` (keep each under the 4 MB message limit).
- GraphQL: a multipart request with `file: Upload!` and optional `path`, `query`, `form` JSON strings, sent with the
  `GraphQL-preflight: 1` header. The HTTP request limit of the host (30 MB by default) applies, so publish large
  releases over gRPC or REST.

A host missing the setting does not publish generated operations.

## Metering

A generated operation is metered once, exactly as its REST route (`RestOperationMetering`):

- A gRPC call to an `oasis.web<n>.rest.*` service, or a GraphQL JSON POST whose root fields are all generated ones, skips
  the host's metering for the outer request. The REST route it runs is admitted and settled as usual, including its
  free ordinary reads and its `Idempotency-Key` requirement.
- A GraphQL request that mixes in a hand-written field, uses a root fragment, batching or persisted queries, or is over
  1 MiB, is also metered as an ordinary `/graphql` request.
- Send one billable operation per `Idempotency-Key`: two billable fields in one request share the key and the second is refused.

Decision (2026-11-30, agent, under the standing "take the recommended option" rule): do not meter the outer request.
