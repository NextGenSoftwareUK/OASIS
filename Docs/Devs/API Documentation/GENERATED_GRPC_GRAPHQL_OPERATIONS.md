# Generated gRPC and GraphQL operations (WEB4, WEB5, WEB6)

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
- Excluded: operations listed with a reason in `Scripts/api_surface_allowlist.json`, and form or file uploads.

## Enabling

Off by default. Set `OASIS_REST_TRANSPORT=true` on a host to expose the generated operations. A host that meters
requests first needs to stop metering the outer gRPC/GraphQL request, or each call is counted twice.
