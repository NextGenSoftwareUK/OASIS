#!/usr/bin/env python3
"""Generate a Postman collection covering every WEB4 OASIS API route.

Reads the ONODE WebAPI controllers (partial classes merged, commented-out code
ignored), resolves [Route] prefixes, [controller] tokens and "~/" absolute
routes, and writes one folder per controller. No credentials are embedded:
requests use {{web4BaseUrl}} and {{bearerToken}} collection variables.

    python3 Scripts/generate_web4_full_postman.py            # write the file
    python3 Scripts/generate_web4_full_postman.py --check    # exit 1 if stale
"""
import json
import re
import sys
from collections import OrderedDict
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
CONTROLLERS = ROOT / "ONODE/NextGenSoftware.OASIS.API.ONODE.WebAPI/Controllers"
TARGET = ROOT / "Docs/Devs/API Documentation/WEB4 OASIS API/WEB4-Full-API.postman_collection.json"

HTTP = re.compile(r"[\[,]\s*Http(Get|Post|Put|Delete|Patch)\s*(?:\(\s*(?:template\s*:\s*)?@?\"([^\"]*)\"[^)]*\))?\s*(?=[\],])")
ROUTE = re.compile(r"[\[,]\s*Route\s*\(\s*@?\"([^\"]*)\"\s*\)\s*(?=[\],])")
CLASS = re.compile(r"\bclass\s+(\w+?)Controller\b")
METHOD_NAME = re.compile(r"\b(?:public|protected|internal)\s+(?:virtual\s+|override\s+|static\s+|async\s+)*[\w<>\[\],.? ]+?\s+(\w+)\s*\(")
ANON = re.compile(r"[\[,]\s*AllowAnonymous\s*(?=[\],])")
PARAM = re.compile(r"\{(\w+)(?::[^}]*)?\??\}")


def strip_comments(src: str) -> str:
    """Remove // and /* */ comments but keep string literals intact."""
    out, i, n = [], 0, len(src)
    while i < n:
        c = src[i]
        if c == '"' or (c == '@' and i + 1 < n and src[i + 1] == '"'):
            verbatim = c == '@'
            j = i + (2 if verbatim else 1)
            while j < n:
                if verbatim and src[j] == '"' and j + 1 < n and src[j + 1] == '"':
                    j += 2
                    continue
                if not verbatim and src[j] == '\\':
                    j += 2
                    continue
                if src[j] == '"':
                    break
                j += 1
            out.append(src[i:j + 1])
            i = j + 1
        elif src.startswith("//", i):
            j = src.find("\n", i)
            i = n if j < 0 else j
        elif src.startswith("/*", i):
            j = src.find("*/", i + 2)
            i = n if j < 0 else j + 2
        else:
            out.append(c)
            i += 1
    return "".join(out)


CONSTANT_ROOTS = ("ONODE/NextGenSoftware.OASIS.API.ONODE.WebAPI", "OASIS Architecture/NextGenSoftware.OASIS.API.Core/Services")
CONCAT = re.compile(r'"~"\s*\+\s*(\w+)\.(\w+)')


def resolve_constants(src: str) -> str:
    """Expand [HttpPost("~" + Routes.Name)] to the literal route; fail rather than emit "~".

    The constants live in the private API Core submodule, so their values are recorded in
    api_surface_route_constants.json. Wherever the source is checked out, the record must match it.
    """
    recorded = json.loads((ROOT / "Scripts/api_surface_route_constants.json").read_text(encoding="utf-8"))

    def literal(match):
        owner, member = match.groups()
        name = f"{owner}.{member}"
        value = recorded.get(name)
        for root in CONSTANT_ROOTS:
            for path in (ROOT / root).rglob("*.cs"):
                text = path.read_text(encoding="utf-8-sig", errors="replace")
                found = re.search(rf'class {owner}[^{{]*\{{[^}}]*?const string {member}\s*=\s*"([^"]*)"', text)
                if found and found.group(1) != value:
                    raise SystemExit(f"record {name} = {found.group(1)!r} in Scripts/api_surface_route_constants.json")
        if value is None:
            raise SystemExit(f"add route constant {name} to Scripts/api_surface_route_constants.json")
        return f'"~{value}"'
    return CONCAT.sub(literal, src)


def collect():
    controllers = OrderedDict()
    for path in sorted(CONTROLLERS.rglob("*.cs")):
        src = resolve_constants(strip_comments(path.read_text(encoding="utf-8-sig", errors="replace")))
        cls = CLASS.search(src)
        if not cls:
            continue
        name = cls.group(1)
        head = src[:cls.start()]
        prefixes = ROUTE.findall(head[-600:]) or [""]
        prefix = prefixes[-1].replace("[controller]", name)
        class_anon = bool(ANON.search(head[-600:]))
        body = src[cls.end():]
        entry = controllers.setdefault(name, {"prefix": prefix, "routes": []})
        if prefix and not entry["prefix"]:
            entry["prefix"] = prefix
        # Walk attribute blocks: each Http* attribute applies to the next method.
        for m in HTTP.finditer(body):
            verb, template = m.group(1).upper(), m.group(2)
            after = body[m.end():m.end() + 1500]
            method = METHOD_NAME.search(after)
            attrs_before = body[max(0, m.start() - 400):m.start()]
            attrs_after = after[:method.start()] if method else ""
            route_attr = ROUTE.search(attrs_after) or None
            if template is None and route_attr:
                template = route_attr.group(1)
            anon = class_anon or bool(ANON.search(attrs_after)) or bool(ANON.search(attrs_before.split("}")[-1]))
            entry["routes"].append((verb, template or "", method.group(1) if method else verb.title(), anon))
    return controllers


def full_path(prefix: str, template: str, name: str) -> str:
    template = template.replace("[controller]", name).replace("[action]", "")
    if template.startswith("~/"):
        path = template[1:]
    elif template.startswith("/"):
        path = template
    else:
        base = prefix.replace("[controller]", name).strip("/")
        path = "/" + "/".join(p for p in (base, template.strip("/")) if p)
    return re.sub(r"/{2,}", "/", path)


def pm_url(path: str):
    raw = "{{web4BaseUrl}}" + PARAM.sub(lambda m: "{{" + m.group(1) + "}}", path)
    return raw


# Example bodies for routes whose request is not obvious; every other body is left as {}.
EXAMPLE_BODIES = {
    "/api/settings/holon-storage-policy": {
        "schemaVersion": 1, "mode": "Hybrid", "readCache": "Memory",
        "maximumCacheBytes": 16777216, "maximumCacheAgeSeconds": 120, "materializeOnExplicitSave": False,
    },
    "/api/places/observe": {"id":"{{$guid}}","placeId":"{{placeId}}","latitude":0,"longitude":0,"observedUtc":"{{$isoTimestamp}}","sourceApp":"Our World"},
    "/api/Search": {"searchOnlyForCurrentAvatar": True,"recursive": False,"searchGroups":[{"kind":"text","searchQuery":"walk","holonType":"All","searchHolons": True,"searchAvatars": False,"holonSearchParams":{"searchAllFields": False,"name": True,"description": True,"metaData": False}}]},
    "/api/map/search": {"query": "cafe", "type": "Custom", "latitude": 46.98, "longitude": 8.25, "radiusKm": 5},
    "/api/data/query-cql": {"provider":"MongoDBOASIS","filters":[{"field":"Name","scalar":"String","operator":"Like","value":{"pattern":"%CAFE%","comparison":"OrdinalIgnoreCase"}}],"orderBy":"Name","skip":0,"take":5},
    "/api/data/query-cql/projection": {"provider":"MongoDBOASIS","orderBy":"Name","skip":0,"take":5,"columns":[{"expression":{"kind":"Case","condition":{"kind":"Filter","filter":{"field":"Version","scalar":"Integer","operator":"GreaterThanOrEqual","value":2}},"whenTrue":{"kind":"Coalesce","left":{"kind":"Path","field":"Description"},"right":{"kind":"Path","field":"Name"}},"whenFalse":{"kind":"Path","field":"Name"}},"alias":"Label"}]},
    '/api/data/query-cql/projection/mixed': {'provider': 'MongoDBOASIS', 'virtualMappingId': '{{virtualMappingId}}', 'orderBy': 'Id', 'take': 1, 'resultOperation': 'Group', 'columns': [{'field': 'Id', 'alias': 'Id'}, {'metadataPath': ['team'], 'valueType': 'String', 'alias': 'Team'}, {'metadataPath': ['amount'], 'valueType': 'Int32', 'nullable': True, 'function': 'Int32Coalesce', 'int32Replacement': 0, 'alias': 'Amount'}], 'grouping': {'keys': [{'metadataPath': ['team'], 'valueType': 'String', 'alias': 'Team'}], 'columns': [{'alias': 'Team', 'keyAlias': 'Team'}, {'alias': 'Total', 'operation': 'Sum', 'projectedInputAlias': 'Amount'}], 'maximumGroups': 25}},
    "/api/data/query-cql/sql": {"query": "SELECT * FROM MongoDBOASIS WHERE Name LIKE @pattern ESCAPE '!' LIMIT 5",
                                "parameters": {"pattern": "Book_%!%"}, "execute": False},
    "/api/data/query-cql/ask": {"question": "Show five records from MongoDB", "execute": False},
    "/api/avatar/register": {"title": "Mx", "firstName": "Test", "lastName": "Buyer", "email": "buyer01@yourapp.invalid",
                             "username": "test_buyer_01", "password": "a-long-test-password",
                             "confirmPassword": "a-long-test-password", "acceptTerms": True,
                             "suppressVerificationEmail": True},
    # A private key goes in the body, never in the URL.
    "/api/Keys/get-private-wifi": {"source": "{{privateKeyBase64}}"},
    "/api/Keys/decode-private-wif": {"data": "{{privateKeyWif}}"},
    "/api/avatar/forgot-password": {"email": "you@yourapp.invalid",
                                    "returnUrl": "https://oportal.oasisomniverse.one/reset-password.html"},
    "/api/avatar/validate-reset-token": {"token": "{{resetToken}}"},
    "/api/avatar/reset-password": {"token": "{{resetToken}}", "newPassword": "a-new-long-password",
                                   "confirmNewPassword": "a-new-long-password"},
}
# A private key travels only in the JSON body. Set walletPrivateKey in a local environment, never in the collection.
for _selector in ("{avatarId}", "username/{username}", "email/{email}"):
    EXAMPLE_BODIES[f"/api/Wallet/avatar/{_selector}/import/private-key"] = {
        "key": "{{walletPrivateKey}}", "providerToImportTo": "EthereumOASIS"}
for _selector in ("{avatarId}", "username/{username}", "email/{email}"):
    EXAMPLE_BODIES[f"/api/Wallet/avatar/{_selector}/wallet/{{walletId}}"] = {
        "name": "Main Ethereum wallet", "description": "Renamed from Postman"}

# Collecting a GeoNFT needs the caller's position: the server refuses a collection more than 50 m from the placement.
_COLLECT_GEO_NFT = {"geoNFTId": "{{geoNftId}}", "gameSource": "Our World", "itemType": 0, "quantity": 1, "stack": True,
                    "latitude": 51.5, "longitude": -0.12}
EXAMPLE_BODIES["/api/Nft/collect-geo-nft"] = _COLLECT_GEO_NFT
EXAMPLE_BODIES["/api/Nft/collect-geo-nft/{providerType}/{setGlobally}"] = _COLLECT_GEO_NFT

# Bridge orders act for the signed-in avatar and need a proof of the source transaction.
_BRIDGE_ORDER = {"fromToken": "SOL", "toToken": "XRD", "amount": 1.5, "fromAddress": "{{yourSolanaAddress}}",
                 "destinationAddress": "{{radixAddress}}", "proofPayload": "{{bridgeProof}}", "proofType": "{{bridgeProofType}}"}
EXAMPLE_BODIES["/api/v1/bridge/orders"] = _BRIDGE_ORDER
EXAMPLE_BODIES["/api/v1/bridge/orders/private"] = {**_BRIDGE_ORDER, "viewingKey": "{{viewingKey}}"}
EXAMPLE_BODIES["/api/v1/bridge/proofs/verify"] = {"proofPayload": "{{bridgeProof}}", "proofType": "{{bridgeProofType}}"}
EXAMPLE_BODIES["/api/v1/bridge/viewing-keys/audit"] = {
    "transactionId": "{{transactionId}}", "viewingKey": "{{viewingKey}}", "sourceChain": "ZcashOASIS",
    "destinationChain": "AztecOASIS", "destinationAddress": "{{destinationAddress}}", "notes": ""}

# Proving a wallet: ask for the text, sign exactly that text in the wallet app, send the signature. No key is sent.
EXAMPLE_BODIES["/api/Keys/wallet-link-challenge"] = {
    "providerType": "EthereumOASIS", "walletAddress": "{{yourEthereumAddress}}", "origin": "https://oasisomniverse.one"}
EXAMPLE_BODIES["/api/Keys/link-wallet-with-signature"] = {"nonce": "{{walletLinkNonce}}", "signature": "{{walletSignature}}"}

# Base58Check decoding takes the string (often a WIF private key) in the JSON body too.
EXAMPLE_BODIES["/api/Keys/base58-check-decode"] = {"data": "{{privateKeyWif}}"}
# A social provider's access token travels only in the JSON body. Set socialProviderAccessToken in a local environment.
EXAMPLE_BODIES["/api/social/register-social-provider"] = {
    "providerName": "Mastodon", "accessToken": "{{socialProviderAccessToken}}", "settings": {}}
SOCIAL_REGISTER_DESCRIPTION = ("Send providerName, accessToken and optional settings in this JSON body. Values in the query string "
                               "are not read, so a request without the body is refused (HTTP 400 or 415). Registering the same "
                               "provider again replaces the earlier registration.")
SOCIAL_LIST_DESCRIPTION = ("Lists the current avatar's social providers. Access tokens are never returned: accessToken is "
                           "\"********\" when a token is stored.")
WIF_KEY_DESCRIPTION = ("Send the key only in this JSON body, never in the URL: URLs are kept in access and proxy logs, "
                       "and a key in the query string is refused with HTTP 400 PRIVATE_KEY_IN_URL.")

WALLET_LINK_DESCRIPTIONS = {
    ("POST", "/api/keys/wallet-link-challenge"): (
        "Returns the text to sign and its nonce. Sign result.message exactly as it is: personal_sign on EVM chains, signMessage on "
        "Solana, signMessageV2 on TRON, a signed message on Bitcoin. The text works once, for the signed-in avatar, for 5 minutes."),
    ("POST", "/api/keys/link-wallet-with-signature"): (
        "Checks the signature and links the wallet as proven. Never send a private key or recovery phrase here. A used or expired "
        "nonce is refused: ask for a new text."),
}
PRIVATE_KEY_IMPORT_DESCRIPTION = ("Send the private key only in this JSON body. A request that carries key in the query string "
                                  "is refused with HTTP 400 PRIVATE_KEY_IN_URL, because URLs are kept in access and proxy logs.")
WEB6_PINNED_BRAID_DESCRIPTION = ("Optional requiredBraidGraph accepts graphId, version and taskType from the graph lookup. "
                                 "A pinned solve bypasses cache, and reports the applied graph after provider success or "
                                 "returns BRAID_GRAPH_NOT_APPLIED (409) before dispatch.")
WEB6_CALLBACK_DESCRIPTION = ("Optional callbackUrl must be public https (private, loopback, link-local and special-purpose "
                             "hosts are refused with 400; delivery is pinned to the checked address, without redirects). "
                             "Optional callbackSecret (16-256 characters, never stored) signs each delivery as "
                             "X-WEB6-Signature: sha256=<hex HMAC-SHA256(callbackSecret, body)>.")
WEB6_JOB_STATUS_DESCRIPTION = "Only the avatar that submitted the job can read its status; any other caller gets HTTP 404."
WEB6_DESCRIPTIONS = {
    ("POST", "/v1/complete"): WEB6_PINNED_BRAID_DESCRIPTION,
    ("POST", "/v1/complete/stream"): WEB6_PINNED_BRAID_DESCRIPTION,
    ("POST", "/v1/complete/tool-result"): WEB6_PINNED_BRAID_DESCRIPTION,
    ("GET", "/v1/holonic-braid/graph/{tasktype}"): ("Read the graph that serves you (your own, or else a curated graph a Wizard "
                                                   "published) without incrementing the reuse counter. A missing graph "
                                                   "returns HTTP 404."),
    ("POST", "/v1/batch/submit"): WEB6_CALLBACK_DESCRIPTION,
    ("POST", "/v1/fine-tuning/jobs"): WEB6_CALLBACK_DESCRIPTION,
    ("POST", "/v1/video/generate"): WEB6_CALLBACK_DESCRIPTION,
    ("GET", "/v1/batch/{batchid}/status"): WEB6_JOB_STATUS_DESCRIPTION,
    ("GET", "/v1/fine-tuning/jobs/{jobid}"): WEB6_JOB_STATUS_DESCRIPTION,
    ("GET", "/v1/health"): ("No authentication. workers lists each background worker (running, retrying, stopped, "
                            "shut-down); a stopped worker turns the answer into HTTP 503 with status degraded."),
}
WALLET_UPDATE_DESCRIPTION = ("Changes the wallet's name and description. Leave walletProviderType out: a wallet's chain cannot change, "
                             "and a different chain is refused with HTTP 400 WALLET_CHAIN_IMMUTABLE.")


REGISTER_DESCRIPTION = (
    "Returns the new avatar at result.result. result.result.verificationToken is included only for a Wizard caller, "
    "or when suppressVerificationEmail:true was honoured (operator switch OASIS_ALLOW_PROGRAMMATIC_VERIFICATION on, a "
    "development server and a .invalid email); POST it to /api/avatar/verify-email. Every other registration gets no "
    "token and verifies through the emailed link.")
PASSWORD_RESET_DESCRIPTIONS = {
    "/api/avatar/forgot-password": (
        "Always replies 'If an avatar is registered with that email address, password reset instructions have been sent "
        "to it.', whether or not the account exists. returnUrl is optional and must be an exact page from the DNA list "
        "Email.PasswordResetReturnHosts (https, no port, query or fragment, path written as listed); without it the link "
        "goes to /reset-password.html on the DNA Email.OASISWebSiteURL site. The emailed token works once, for 1 hour; a "
        "repeat request within 2 minutes sends nothing new."),
    "/api/avatar/validate-reset-token": (
        "Returns 'Valid token' for a usable token; an unknown, used, replaced or expired token gets the fixed error "
        "'The password reset token is invalid or has expired.'"),
    "/api/avatar/reset-password": (
        "Set resetToken to the token from the reset email. oldPassword is not needed (the token is the proof). "
        "newPassword must be at least 6 characters. A successful reset uses up the token and ends earlier sessions."),
}
# The OAuth endpoints: what a client (or the sign-in hub) sends, since the request is not JSON and the bearer is the avatar's.
OIDC_AUTHORIZE_QUERY = ("?response_type=code&client_id={{oidcClientId}}&redirect_uri={{oidcRedirectUri}}&scope=openid%20profile%20email"
                        "&state={{$guid}}&nonce={{$guid}}&code_challenge={{pkceChallenge}}&code_challenge_method=S256")
OIDC_REQUESTS = {
    ("GET", "/oauth/authorize"): {
        "query": OIDC_AUTHORIZE_QUERY, "bearer": "{{bearerToken}}",
        "description": (
            "Called with the avatar's own WEB4 session token (bearerToken), by the client's backend or by the OASIS sign-in hub. "
            "Every client sends PKCE (S256). Answers 302 to the registered redirect_uri with code and state (or error and state). "
            "Only an Origin listed in OASIS.Security.Oidc.HubOrigins with Accept preferring application/json gets "
            "{ \"redirect_url\": ... } instead; only those origins get CORS headers here. Scopes are limited to the client's AllowedScopes."),
    },
    ("GET", "/oauth/authorize/client"): {
        "query": "?client_id={{oidcClientId}}&redirect_uri={{oidcRedirectUri}}&scope=openid%20profile%20email", "bearer": "{{bearerToken}}",
        "description": (
            "What the sign-in hub shows before the avatar approves: { client_id, client_name, redirect_origin, scopes }. Same checks "
            "as /oauth/authorize and the avatar's own WEB4 session token; no code is issued. Errors are JSON with the authorize "
            "error codes (400 unauthorized_client, invalid_request, invalid_scope; 401 login_required). Hub origins only for CORS."),
    },
    ("POST", "/oauth/token"): {
        "form": [("grant_type", "authorization_code"), ("code", "{{oidcCode}}"), ("redirect_uri", "{{oidcRedirectUri}}"),
                 ("code_verifier", "{{pkceVerifier}}"), ("client_id", "{{oidcClientId}}"), ("client_secret", "{{oidcClientSecret}}")],
        "description": (
            "Form-encoded. Exchanges a code (with its PKCE verifier) or a refresh_token (grant_type=refresh_token, optional scope to "
            "narrow it). The access token is the avatar's WEB4 session token only when the client was granted oasis_api; otherwise "
            "only /oauth/userinfo accepts it. With openid the code exchange also returns an RS256 id_token; verify it with the keys "
            "from /oauth/jwks. The refresh token works only for the client it was issued to."),
    },
    ("GET", "/oauth/userinfo"): {
        "bearer": "{{oidcAccessToken}}",
        "description": "Send the access_token from /oauth/token (oidcAccessToken). Returns the claims of the granted scopes; needs openid.",
    },
}
CHECKOUT_PROVIDER_DESCRIPTION = "HTTP 503 CHECKOUT_PROVIDER_UNAVAILABLE when WEB4 has no Stripe configuration. The original attempt is preserved."
CHECKOUT_PROVIDER_ROUTES = {
    ("GET", "/api/subscription/checkout/session/{sessionid}"),
    ("POST", "/api/subscription/checkout/operations/{operationid}/reconcile"),
    ("POST", "/api/subscription/checkout/operations/{operationid}/cancel"),
}


def build():
    folders = []
    total = 0
    for name, data in collect().items():
        seen, items = set(), []
        for verb, template, method, anon in data["routes"]:
            path = full_path(data["prefix"], template, name)
            key = (verb, path.lower())
            if key in seen:
                continue
            seen.add(key)
            headers = [{"key": "Content-Type", "value": "application/json"}]
            if not anon:
                headers.append({"key": "Authorization", "value": "Bearer {{bearerToken}}"})
            if verb in ("POST", "PUT", "PATCH", "DELETE"):
                headers.append({"key": "Idempotency-Key", "value": "{{$guid}}"})
            request = {"method": verb, "header": headers, "url": pm_url(path)}
            if key == ("GET", "/api/subscription/app-owner/{appid}/settings"):
                request["description"] = "nodeDefaults includes sealedHistoryAvailable, versionPurgeAvailable, and versionPurgeAfterDays from the active WEB4 policies."
            if key in CHECKOUT_PROVIDER_ROUTES:
                request["description"] = CHECKOUT_PROVIDER_DESCRIPTION
            if key == ("GET", "/v1/admin/config/catalogue"):
                request["description"] = "Reads the published catalogue from the WEB6 pricing authority. An unavailable authority returns HTTP 503 with code PRICING_UNAVAILABLE."
            if key in WEB6_DESCRIPTIONS:
                request["description"] = WEB6_DESCRIPTIONS[key]
            if key == ("POST", "/api/data/query-cql/ask"):
                request["description"] = (
                    "Set execute to false to review the generated SQL. Point lookup uses pointLookupProviders "
                    "with two to eight distinct ready providers and one record GUID in question. On releases "
                    "with row-search Ask, rowSearchProviders accepts one to eight distinct ready providers "
                    "with shared searchable fields. Choose only one drafting scope. Public examples use "
                    "provider and publicExample; saved virtual mappings use provider and virtualMappingId. "
                    "See the WEB4 Native Data, Sandbox and CQL collection for executable private examples.")
            if path.lower().startswith("/api/avatar/register"):
                request["description"] = REGISTER_DESCRIPTION
            if verb == "POST" and path.lower().startswith("/api/wallet/avatar/") and path.lower().endswith("/import/private-key"):
                request["description"] = PRIVATE_KEY_IMPORT_DESCRIPTION
            if verb == "POST" and path.lower() in ("/api/keys/get-private-wifi", "/api/keys/decode-private-wif", "/api/keys/base58-check-decode"):
                request["description"] = WIF_KEY_DESCRIPTION
            if key in WALLET_LINK_DESCRIPTIONS:
                request["description"] = WALLET_LINK_DESCRIPTIONS[key]
            if verb == "PUT" and path.lower().startswith("/api/wallet/avatar/") and path.lower().endswith("/wallet/{walletid}"):
                request["description"] = WALLET_UPDATE_DESCRIPTION
            if key == ("POST", "/api/social/register-social-provider"):
                request["description"] = SOCIAL_REGISTER_DESCRIPTION
            if key == ("GET", "/api/social/registered-providers"):
                request["description"] = SOCIAL_LIST_DESCRIPTION
            for reset_path, reset_description in PASSWORD_RESET_DESCRIPTIONS.items():
                if path.lower() == reset_path or path.lower().startswith(reset_path + "/"):
                    request["description"] = reset_description
            if path.lower() == "/api/avatar/version-purge":
                request["description"] = "The response includes enabled and days. Explicit null means the avatar inherits that setting."
            oidc = OIDC_REQUESTS.get(key)
            if oidc:
                request["description"] = oidc["description"]
                if oidc.get("query"):
                    request["url"] = pm_url(path) + oidc["query"]
                if oidc.get("bearer"):
                    headers.append({"key": "Authorization", "value": "Bearer " + oidc["bearer"]})
                if oidc.get("form"):
                    headers[0] = {"key": "Content-Type", "value": "application/x-www-form-urlencoded"}
                    request["body"] = {"mode": "urlencoded", "urlencoded": [{"key": k, "value": v} for k, v in oidc["form"]]}
            if verb in ("POST", "PUT", "PATCH") and "body" not in request:
                request["body"] = {"mode": "raw", "raw": json.dumps(EXAMPLE_BODIES[path], indent=2) if path in EXAMPLE_BODIES else "{}", "options": {"raw": {"language": "json"}}}
            label = re.sub(r"(?<!^)(?=[A-Z])", " ", method).replace("Async", "").strip()
            items.append({"name": f"{label}  [{verb} {path}]", "request": request})
            if key == ("POST", "/api/avatar/inventory"):
                # A catalogue grant takes every field from the catalogue item; the body carries only Quantity (and Stack).
                catalogue = dict(request)
                catalogue["url"] = request["url"] + "?catalogueItemId={{catalogueItemId}}"
                catalogue["body"] = {"mode": "raw", "raw": json.dumps({"quantity": 1}, indent=2), "options": {"raw": {"language": "json"}}}
                catalogue["description"] = ("Grants a STARNET inventory catalogue item. Send only quantity (0 to 1000) and stack; any other "
                    "field is refused with INVENTORY_CATALOGUE_FIELDS_REFUSED. NFT-backed catalogue items are refused.")
                items.append({"name": f"{label} from catalogue  [{verb} {path}]", "request": catalogue})
        if items:
            items.sort(key=lambda i: i["request"]["url"])
            folders.append({"name": re.sub(r"(?<!^)(?=[A-Z][a-z])", " ", name), "item": items})
            total += len(items)
    folders.sort(key=lambda f: f["name"].lower())
    return {
        "info": {
            "name": "WEB4 OASIS API (all routes)",
            "description": (
                f"Every WEB4 OASIS API route ({total} requests), generated from the ONODE WebAPI controllers by "
                "Scripts/generate_web4_full_postman.py. Set web4BaseUrl (production https://api.web4.oasisomniverse.one, "
                "dev https://dev.api.web4.oasisomniverse.one) and bearerToken (from POST /api/avatar/authenticate). "
                "Most request bodies are left as {}; see the controller or Swagger for each model. Do not run money, crypto "
                "or minting requests against production."),
            "schema": "https://schema.getpostman.com/json/collection/v2.1.0/collection.json",
        },
        "variable": [
            {"key": "web4BaseUrl", "value": "https://dev.api.web4.oasisomniverse.one"},
            {"key": "bearerToken", "value": ""},
            {"key": "oidcClientId", "value": ""},
            {"key": "oidcClientSecret", "value": ""},
            {"key": "oidcRedirectUri", "value": ""},
            {"key": "pkceVerifier", "value": ""},
            {"key": "pkceChallenge", "value": ""},
            {"key": "oidcCode", "value": ""},
            {"key": "oidcAccessToken", "value": ""},
        ],
        "item": folders,
    }, total


def main():
    collection, total = build()
    text = json.dumps(collection, indent=2, ensure_ascii=False) + "\n"
    if "--check" in sys.argv:
        current = TARGET.read_text(encoding="utf-8") if TARGET.exists() else ""
        if current != text:
            print(f"{TARGET.name} is stale; run Scripts/generate_web4_full_postman.py")
            sys.exit(1)
        print(f"{TARGET.name} is current ({total} requests)")
        return
    TARGET.write_text(text, encoding="utf-8", newline="\n")
    print(f"wrote {TARGET.relative_to(ROOT)} ({total} requests, {len(collection['item'])} folders)")


if __name__ == "__main__":
    main()
