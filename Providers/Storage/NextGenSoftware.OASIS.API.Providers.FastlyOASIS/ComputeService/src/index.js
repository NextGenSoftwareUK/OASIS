/// <reference types="@fastly/js-compute" />
// OASIS KV Compute service for FastlyOASIS. Fastly KV Store data is read and written from inside Compute through the
// official KV Store API; this service exposes it to the .NET provider over HTTP. The same Wasm package runs on
// Fastly (KV store and secret store linked to the service) and on Fastly's official local runtime Viceroy
// ([local_server.kv_stores] / [local_server.secret_stores] in fastly.toml).
// Every request carries "Authorization: Bearer <token>", compared with secret "service_token" in secret store "oasis_secrets".
// Routes: GET /health -> {"kvStore":"oasis_kv"}; GET /kv?key=K -> 200 value | 404; PUT /kv?key=K (body = value) -> 204;
//         DELETE /kv?key=K -> 204 | 404 (absent); GET /keys?prefix=P[&cursor=C] -> {"keys":[...],"cursor":C|null} (Fastly list paging).
import { KVStore } from "fastly:kv-store";
import { SecretStore } from "fastly:secret-store";

const KV_STORE = "oasis_kv";
const SECRET_STORE = "oasis_secrets";
const LIST_LIMIT = 1000;

const json = (status, value) =>
  new Response(JSON.stringify(value), { status, headers: { "Content-Type": "application/json", "Cache-Control": "no-store" } });

// Constant-time comparison of two strings of known length.
function sameSecret(a, b) {
  if (a.length !== b.length) return false;
  let diff = 0;
  for (let i = 0; i < a.length; i++) diff |= a.charCodeAt(i) ^ b.charCodeAt(i);
  return diff === 0;
}

async function expectedAuthorization() {
  const entry = await new SecretStore(SECRET_STORE).get("service_token");
  if (entry === null) throw new Error(`Secret store ${SECRET_STORE} has no service_token.`);
  const token = entry.plaintext();
  if (token.length < 32) throw new Error("service_token must be at least 32 characters.");
  return `Bearer ${token}`;
}

async function handle(request) {
  if (!sameSecret(request.headers.get("Authorization") ?? "", await expectedAuthorization()))
    return json(401, { error: "unauthorized" });
  const url = new URL(request.url);
  const store = new KVStore(KV_STORE);

  if (url.pathname === "/health" && request.method === "GET")
    return json(200, { kvStore: KV_STORE });

  if (url.pathname === "/keys" && request.method === "GET") {
    const prefix = url.searchParams.get("prefix");
    if (prefix === null) return json(400, { error: "prefix is required" });
    // The KV list hostcall rejects an empty prefix; an empty prefix means every key, i.e. an unfiltered listing.
    const options = prefix === "" ? { limit: LIST_LIMIT } : { prefix, limit: LIST_LIMIT };
    const cursor = url.searchParams.get("cursor");
    if (cursor !== null) options.cursor = cursor;
    const page = await store.list(options);
    return json(200, { keys: page.list, cursor: page.cursor ?? null });
  }

  if (url.pathname !== "/kv") return json(404, { error: "not found" });
  const key = url.searchParams.get("key");
  if (!key || [...url.searchParams.keys()].length !== 1) return json(400, { error: "exactly one key is required" });

  switch (request.method) {
    case "GET": {
      const entry = await store.get(key);
      if (entry === null) return json(404, { error: "not found" });
      return new Response(await entry.text(), { status: 200, headers: { "Content-Type": "text/plain; charset=utf-8", "Cache-Control": "no-store" } });
    }
    case "PUT":
      await store.put(key, await request.text());
      return new Response(null, { status: 204 });
    case "DELETE":
      try {
        await store.delete(key);
      } catch (error) {
        // The KV delete hostcall reports NotFound for an absent key (as the KV REST API answers 404). Report 404 only when
        // a read confirms the key is absent; any other failure propagates as a 5xx.
        if (await store.get(key) === null) return json(404, { error: "not found" });
        throw error;
      }
      return new Response(null, { status: 204 });
    default:
      return json(405, { error: "method not allowed" });
  }
}

addEventListener("fetch", event => event.respondWith(handle(event.request).catch(error => {
  // Surface the real failure to the caller as a 5xx; nothing is reported as success.
  console.error(error && error.stack ? error.stack : String(error));
  return json(error instanceof TypeError ? 400 : 500, { error: String(error && error.message ? error.message : error) });
})));
