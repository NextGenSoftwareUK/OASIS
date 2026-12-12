"""One protected credential bundle per owned HTTP acceptance session.

Refresh is an explicit journalled rotation. Unknown outcomes never resend a
credential or create another avatar. No provider/database writes occur here.
"""
import base64
import hashlib
import json
import os
import re
import time
from http.cookies import SimpleCookie


def isolated_base():
    """The loopback API of a throwaway CI stack, or None for hosted runs. Anything but loopback is refused."""
    value = os.environ.get("OASIS_ISOLATED_BASE")
    if value and not re.fullmatch(r"http://127\.0\.0\.1:\d{2,5}/api/", value):
        raise RuntimeError("OASIS_ISOLATED_BASE must be a loopback API address.")
    return value or None


def refresh_cookie(headers):
    found = []
    for header in headers:
        cookie = SimpleCookie()
        cookie.load(header)
        if "refreshToken" in cookie:
            value = cookie["refreshToken"]
            if (not value.value or not value["httponly"] or not (value["secure"] or isolated_base())
                    or value["path"] != "/" or value["samesite"].lower() != "lax"):
                raise RuntimeError("A scoped HTTPS HttpOnly refresh cookie is required.")
            found.append("refreshToken=" + value.coded_value)
    if len(found) != 1:
        raise RuntimeError("Exactly one refresh cookie is required; preserve the original issuance outcome.")
    return found[0]


def claims(token):
    return json.loads(base64.urlsafe_b64decode(token.split(".")[1] + "==="))


def bundle(owner, token, cookies, *, requested_at=None):
    parsed = claims(token)
    issued, expires = parsed.get("iat"), parsed.get("exp")
    if (parsed.get("sub") != owner or type(issued) is not int or type(expires) is not int
            or expires <= issued):
        raise RuntimeError("Issued access token must match the acknowledged owner and remain unexpired.")
    deadline = (time.time() if requested_at is None else requested_at) + expires - issued
    if deadline <= time.time():
        raise RuntimeError("Authentication response arrived after the issued token lifetime.")
    return {"schema": 2, "ownerId": owner, "jwtToken": token,
            "cookieHeader": refresh_cookie(cookies), "expiresAtLocal": deadline}


def validate(value, owner):
    fields = {"schema", "ownerId", "jwtToken", "cookieHeader"}
    if value.get("schema") == 2:
        fields.add("expiresAtLocal")
    if (set(value) != fields or value["schema"] not in (1, 2)
            or (value["schema"] == 2 and (type(value["expiresAtLocal"]) not in (int, float)
                                        or not 0 < value["expiresAtLocal"] < float("inf")))
            or value["ownerId"] != owner or claims(value["jwtToken"]).get("sub") != owner
            or not value["cookieHeader"].startswith("refreshToken=")
            or any(char in value["cookieHeader"] for char in "\r\n;")):
        raise RuntimeError("The original typed session credential bundle differs.")
    return value


def needs_renewal(value):
    # Legacy bundles lack a recorded local deadline. Rotate once with the
    # retained refresh credential to establish one for the same avatar.
    return value["schema"] == 1 or value["expiresAtLocal"] - time.time() <= 60


def no_pending_rotation(state, label):
    for intent in state.glob(label + "-refresh-*.intent.json"):
        if not intent.with_name(intent.name.replace(".intent.json", ".acknowledged.json")).exists():
            raise RuntimeError("An original refresh rotation requires reconciliation; do not repeat it.")


def rotate(state, label, original, transport, protect, write_new):
    """Commit access/refresh credentials together; response and old bundle remain sealed."""
    validate(original, original["ownerId"])
    no_pending_rotation(state, label)
    digest = hashlib.sha256(original["jwtToken"].encode()).hexdigest()
    credential_digest = hashlib.sha256(json.dumps(original, sort_keys=True, separators=(",", ":")).encode()).hexdigest()
    prefix = label + "-refresh-" + credential_digest[:16]
    intent = state / (prefix + ".intent.json")
    if intent.exists():
        raise RuntimeError("Original rotation already has an outcome; reconcile rather than replay.")
    write_new(intent, json.dumps({"ownerId": original["ownerId"], "route": "avatar/refresh-token",
                                 "originalJwtSha256": digest, "originalCredentialSha256": credential_digest}).encode())

    def capture(status, raw, cookies):
        write_new(state / (prefix + ".response.dpapi"), protect(json.dumps({"status": status,
            "bodyBase64": base64.b64encode(raw).decode(), "cookies": cookies}).encode()))
        captured.append((status, cookies))

    captured = []
    requested_at = time.time()
    result = transport("avatar/refresh-token", body={}, cookie_header=original["cookieHeader"], capture_auth=capture)
    if len(captured) != 1 or captured[0][0] != 200:
        raise RuntimeError("Refresh acknowledgement missing; preserve original intent.")
    avatar = result["result"]
    if result.get("isError") or avatar.get("id") != original["ownerId"]:
        raise RuntimeError("A refresh cannot replace the acknowledged avatar.")
    updated = bundle(original["ownerId"], avatar["jwtToken"], captured[0][1], requested_at=requested_at)
    if updated["cookieHeader"] == original["cookieHeader"]:
        raise RuntimeError("Refresh credential was not rotated.")
    write_new(state / (prefix + ".before.dpapi"), protect(json.dumps(original).encode()))
    ready = state / (prefix + ".ready.dpapi")
    write_new(ready, protect(json.dumps(updated).encode()))
    # One atomic file replacement is the local access/refresh ownership boundary.
    os.replace(ready, state / (label + ".session.dpapi"))
    write_new(state / (prefix + ".acknowledged.json"), json.dumps({"ownerId": updated["ownerId"],
        "originalJwtSha256": digest, "newJwtSha256": hashlib.sha256(updated["jwtToken"].encode()).hexdigest(),
        "credentialsProtected": True, "accountReplaced": False}).encode())
    return updated
