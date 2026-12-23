"""Replace one secret inside every OASIS_DNA_JSON on Railway (and the local DNA backups).

Run by David. The new value is typed with hidden input and is never printed or logged.

  python rotate_dna_secret.py --env dev                 # Mongo connection string, dev only
  python rotate_dna_secret.py --env staging --env prod
  python rotate_dna_secret.py --env dev --dry-run       # show what would change, ask nothing
  python rotate_dna_secret.py --path OASIS.Email.SmtpPass --env dev
  python rotate_dna_secret.py --path OASIS.Security.OASISProviderPrivateKeys.Rijndael256Key --single-path \
      --value-env OASIS_ROTATION_NEW_KEY --exposed-sha256 exposed.txt --env prod --dry-run
  python rotate_dna_secret.py --path "OASIS.Security.Oidc.SigningKeys[0].PrivateKeyPem" \
      --value-file C:/Users/<you>/oidc-keys/oasis-2026-12.pem --env dev   # a PEM, read from a file outside the repo

A path names object keys joined by '.' and array items as [i], so an entry of a list (such as one OIDC signing key)
can be changed. --value-file reads a multi-line value such as a PEM private key from a file (never printed); keep the
file outside every repository and delete it once the value is set.

Single-path mode (--single-path, always on for paths under OASIS.Security.): only the value at --path changes. The
string at that JSON path is located in the DNA text and replaced there, so another setting that happens to hold the
same value (for example AvatarPassword.Rijndael256Key sharing the OASISProviderPrivateKeys key) keeps it. Before
anything is written, every other setting is compared before and after by SHA-256 and must be identical; the result
lists how many were compared. Services in one environment must hold the same value at the path, or nothing changes.
The dry run lists, by path only, the other settings holding the same value, and with --exposed-sha256 (a file of
SHA-256 hex digests, one per line) whether the current value is a known exposed one. Values are never printed.

Without single-path mode (connection strings and other non-key settings): it reads every service's OASIS_DNA_JSON, finds the current value
at --path, asks for the new value (typed twice), replaces that exact old value everywhere in the DNA
text (so formatting and every other setting stay as they are), checks the result is valid JSON with
the new value in place and the old value gone, writes it, reads it back and compares. Railway then
redeploys each service with the new DNA.

A DNA longer than one Railway variable is stored as OASIS_DNA_JSON, OASIS_DNA_JSON_2, _3 ... The script joins
the parts before replacing, and writes it back split again (never cutting through the new value), continuation
parts first without a redeploy and the first part last, so each service redeploys once with every part in place.
Tests: python -m unittest test_rotate_dna_secret
"""
import argparse, getpass, hashlib, json, os, re, sys, urllib.parse, urllib.request

PROJECT = "712f50f6-3b7b-46d4-b229-44b49922f16b"
ENVS = {"dev": "a31011a2-d047-4057-b5e8-57d52ebcfefe",
        "staging": "e0796a6e-8afe-4a38-8472-675ef572f7d7",
        "prod": "86de55b2-51e3-4c83-ae6b-806d554349cc"}
BACKUPS = {"dev": r"C:\Source\BACKUP\DEV\OASIS_DNA.json", "prod": r"C:\Source\BACKUP\LIVE\OASIS_DNA.json"}


def token():
    with open(os.path.expanduser("~/.railway/config.json"), encoding="utf-8") as f:
        return json.load(f)["user"]["accessToken"]


def load_dna(text):
    """Parse a DNA file that may hold // comments, whole-line or after a value (David's local backups do).
    Only text outside JSON strings is treated as a comment, so URLs such as https:// are kept."""
    out, i, n, in_str = [], 0, len(text), False
    text = text.lstrip("\ufeff")
    n = len(text)
    while i < n:
        c = text[i]
        if in_str:
            out.append(c)
            if c == "\\" and i + 1 < n:
                out.append(text[i + 1]); i += 2; continue
            if c == '"':
                in_str = False
        elif c == '"':
            in_str = True; out.append(c)
        elif c == "/" and text.startswith("//", i):
            while i < n and text[i] not in "\r\n":
                i += 1
            continue
        else:
            out.append(c)
        i += 1
    return json.loads("".join(out))


def gql(query, variables):
    req = urllib.request.Request("https://backboard.railway.app/graphql/v2",
                                 json.dumps({"query": query, "variables": variables}).encode(),
                                 {"Authorization": "Bearer " + token(), "Content-Type": "application/json",
                                  "User-Agent": "railway-cli"})
    with urllib.request.urlopen(req) as response:
        out = json.load(response)
    if out.get("errors"):
        raise SystemExit("Railway error: " + out["errors"][0].get("message", "unknown") +
                         " (run `railway whoami` to refresh the login, then try again)")
    return out["data"]


def get_path(obj, path):
    """The value at `path` (object keys joined by '.', array items as [i], as in Key.List[0].Name), or None."""
    for part in path.split("."):
        m = re.fullmatch(r"([^\[\]]*)((?:\[\d+\])*)", part)
        if not m:
            return None
        if m.group(1):
            if not isinstance(obj, dict) or m.group(1) not in obj:
                return None
            obj = obj[m.group(1)]
        for index in (int(i) for i in re.findall(r"\[(\d+)\]", m.group(2))):
            if not isinstance(obj, list) or index >= len(obj):
                return None
            obj = obj[index]
    return obj


def read_value_file(file):
    """The new value from a file: its text with line endings as \\n and surrounding blank space removed. Refused when empty."""
    with open(file, encoding="utf-8-sig") as f:
        value = f.read().replace("\r\n", "\n").strip()
    if not value:
        raise SystemExit(f"  {file} is empty; nothing was changed.")
    return value


def esc(value):
    return json.dumps(value)[1:-1]  # the value as it appears inside a JSON string


# ---- single-path mode: change one JSON path in the DNA text and prove nothing else changed ----

def _value_spans(text):
    """{path: [(start, end, is_string), ...]} for every value in the JSON text, paths as get_path uses them
    (object keys joined by '.', array items as [i]). A path listed twice means a duplicated key."""
    spans, i, n = {}, 0, len(text)

    def ws():
        nonlocal i
        while i < n:
            if text[i] in " \t\r\n":
                i += 1
            elif text.startswith("//", i):  # comments in David's local backups
                while i < n and text[i] not in "\r\n":
                    i += 1
            else:
                break

    def string():
        nonlocal i
        if text[i] != '"':
            raise ValueError("expected a string")
        start = i
        i += 1
        while text[i] != '"':
            i += 2 if text[i] == "\\" else 1
        i += 1
        return start, i, json.loads(text[start:i])

    def value(path):
        nonlocal i
        ws()
        start = i
        if text[i] == "{":
            i += 1
            ws()
            if text[i] == "}":
                i += 1
            else:
                while True:
                    ws()
                    _, _, key = string()
                    ws()
                    if text[i] != ":":
                        raise ValueError("expected ':'")
                    i += 1
                    value(f"{path}.{key}" if path else key)
                    ws()
                    i += 1
                    if text[i - 1] == "}":
                        break
                    if text[i - 1] != ",":
                        raise ValueError("expected ',' or '}'")
            spans.setdefault(path, []).append((start, i, False))
        elif text[i] == "[":
            i += 1
            ws()
            k = 0
            if text[i] == "]":
                i += 1
            else:
                while True:
                    value(f"{path}[{k}]")
                    k += 1
                    ws()
                    i += 1
                    if text[i - 1] == "]":
                        break
                    if text[i - 1] != ",":
                        raise ValueError("expected ',' or ']'")
            spans.setdefault(path, []).append((start, i, False))
        elif text[i] == '"':
            s, e, _ = string()
            spans.setdefault(path, []).append((s, e, True))
        else:
            m = re.compile(r"-?\d+(\.\d+)?([eE][+-]?\d+)?|true|false|null").match(text, i)
            if not m:
                raise ValueError("unexpected character")
            i = m.end()
            spans.setdefault(path, []).append((start, i, False))

    if text.startswith("\ufeff"):
        i = 1
    try:
        value("")
        ws()
    except IndexError:
        raise ValueError("the DNA text ends early")
    if i != n:
        raise ValueError("text after the DNA")
    return spans


def string_span(text, path):
    """(start, end) of the JSON string literal, quotes included, at exactly `path`."""
    found = _value_spans(text).get(path, [])
    if len(found) != 1:
        raise ValueError(f"{path} is {'missing' if not found else 'set more than once'} in the DNA")
    start, end, is_string = found[0]
    if not is_string:
        raise ValueError(f"{path} is not a string")
    return start, end


def leaves(node, path=""):
    """(path, value) for every scalar in a parsed DNA."""
    if isinstance(node, dict):
        for k, v in node.items():
            yield from leaves(v, f"{path}.{k}" if path else k)
    elif isinstance(node, list):
        for k, v in enumerate(node):
            yield from leaves(v, f"{path}[{k}]")
    else:
        yield path, node


def sha256(value):
    return hashlib.sha256(json.dumps(value).encode("utf-8")).hexdigest()


def setting_hashes(text):
    return {p: sha256(v) for p, v in leaves(load_dna(text))}


def set_path_text(text, path, new):
    """The DNA text with only the string at `path` replaced by `new`, and the number of other settings proven
    unchanged. Raises (and nothing should be written) if anything but that one value differs."""
    start, end = string_span(text, path)
    updated = text[:start] + json.dumps(new) + text[end:]
    try:
        before, after = setting_hashes(text), setting_hashes(updated)
    except ValueError:
        raise SystemExit(f"  The change to {path} would not leave valid JSON; nothing was changed.")
    others = [p for p in before if p != path]
    if set(before) != set(after) or after.get(path) != sha256(new) or any(before[p] != after[p] for p in others):
        raise SystemExit(f"  The change to {path} would alter another setting; nothing was changed.")
    return updated, len(others)


def shared_paths(dna, path, value):
    """Paths of the other settings holding the same value."""
    return [p for p, v in leaves(dna) if v == value and p != path]


def load_hashes(file):
    with open(file, encoding="utf-8-sig") as f:
        return {line.split("#")[0].strip().lower() for line in f if line.split("#")[0].strip()}


def value_sha256(value):
    return hashlib.sha256(value.encode("utf-8")).hexdigest()


def services():
    edges = gql('query($p:String!){project(id:$p){services{edges{node{id name}}}}}', {"p": PROJECT})
    return [e["node"] for e in edges["project"]["services"]["edges"]]


# Railway caps one variable at 32,768 characters, so a long DNA is stored as OASIS_DNA_JSON, OASIS_DNA_JSON_2, _3 ...
# and the Docker entrypoints join them in order (OASIS repo, Docker/entrypoint*.sh).
PART_LIMIT = 32000


def part_name(n):
    return "OASIS_DNA_JSON" if n == 1 else f"OASIS_DNA_JSON_{n}"


def join_parts(variables):
    """(joined DNA text or None, number of parts) from a service's variables."""
    if not variables.get("OASIS_DNA_JSON"):
        return None, 0
    n = 1
    while variables.get(part_name(n + 1)):
        n += 1
    return "".join(variables[part_name(i)] for i in range(1, n + 1)), n


def split_parts(text, avoid=(), limit=PART_LIMIT):
    """Cuts text into pieces of at most `limit` characters, never inside an occurrence of any string in `avoid`
    (so a secret is never split across two variables)."""
    spans = [(m.start(), m.end()) for a in avoid if a for m in re.finditer(re.escape(a), text)]
    parts, start = [], 0
    while len(text) - start > limit:
        cut = start + limit
        for s, e in spans:
            if s < cut < e:
                cut = s
        if cut <= start:
            raise SystemExit("  A secret is longer than one Railway variable; nothing was changed.")
        parts.append(text[start:cut])
        start = cut
    parts.append(text[start:])
    return parts


def variables_of(env_id, svc_id):
    return gql("query($p:String!,$e:String!,$s:String!){variables(projectId:$p,environmentId:$e,serviceId:$s)}",
               {"p": PROJECT, "e": env_id, "s": svc_id})["variables"] or {}


def dna_of(env_id, svc_id):
    return join_parts(variables_of(env_id, svc_id))


def write_dna(env_id, svc_id, text, old_parts, avoid, upsert):
    """Writes text as parts: continuation parts first without a redeploy, then the head, whose write redeploys once
    with every part in place. Refuses to shrink the part count, since leftover parts would be appended at startup."""
    parts = split_parts(text, avoid)
    if len(parts) < old_parts:
        raise SystemExit(f"  New DNA needs {len(parts)} part(s) but {old_parts} exist; nothing more was changed.")
    for n in range(len(parts), 0, -1):
        upsert({"projectId": PROJECT, "environmentId": env_id, "serviceId": svc_id,
                "name": part_name(n), "value": parts[n - 1], "skipDeploys": n != 1})
    return len(parts)


def upsert_variable(i):
    gql("mutation($i:VariableUpsertInput!){variableUpsert(input:$i)}", {"i": i})


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--env", action="append", choices=list(ENVS), required=True)
    ap.add_argument("--path", default="OASIS.StorageProviders.MongoDBOASIS.ConnectionString")
    ap.add_argument("--dry-run", action="store_true")
    ap.add_argument("--single-path", action="store_true",
                    help="change only the value at --path (always on under OASIS.Security.)")
    source = ap.add_mutually_exclusive_group()
    source.add_argument("--value-env", metavar="NAME",
                        help="read the new value from this environment variable instead of typing it")
    source.add_argument("--value-file", metavar="FILE",
                        help="read the new value (for example a PEM private key) from this file instead of typing it")
    ap.add_argument("--exposed-sha256", metavar="FILE",
                    help="report whether the current value's SHA-256 is listed in FILE")
    a = ap.parse_args()
    single = a.single_path or a.path.startswith("OASIS.Security.")
    exposed = load_hashes(a.exposed_sha256) if a.exposed_sha256 else None
    svcs = services()
    for env in a.env:
        eid = ENVS[env]
        print(f"\n== {env}" + (" (single path: only " + a.path + " changes)" if single else ""))
        found = []
        olds = set()
        unlocatable = []
        for s in svcs:
            raw, nparts = dna_of(eid, s["id"])
            if not raw:
                continue
            try:
                dna = json.loads(raw.lstrip("\ufeff"))
                old = get_path(dna, a.path)
            except ValueError:
                print(f"  {s['name']}: OASIS_DNA_JSON is not valid JSON, skipped")
                continue
            if not isinstance(old, str) or not old:
                print(f"  {s['name']}: no value at {a.path}, skipped")
                continue
            shared = shared_paths(dna, a.path, old)
            note = f"; also held by {len(shared)} other setting(s): {', '.join(shared)}" if shared else ""
            if exposed is not None:
                note += "; MATCHES A KNOWN EXPOSED VALUE" if value_sha256(old) in exposed else "; not a known exposed value"
            if single:
                try:
                    string_span(raw, a.path)
                except ValueError as e:
                    # Skipping it would leave this service on the old value while the others move.
                    print(f"  {s['name']}: {e}")
                    unlocatable.append(s["name"])
                    continue
                print(f"  {s['name']}: value found ({nparts} part(s)){note}")
            else:
                print(f"  {s['name']}: value found ({raw.count(esc(old))} place(s) in its DNA, {nparts} part(s)){note}")
            found.append((s, raw, old, nparts))
            olds.add(old)
        bk = BACKUPS.get(env)
        if bk and os.path.exists(bk):
            with open(bk, encoding="utf-8-sig", newline="") as f:
                kept_dna = load_dna(f.read())
            kept = get_path(kept_dna, a.path)
            if isinstance(kept, str) and kept:
                shared = shared_paths(kept_dna, a.path, kept)
                note = f"; also held by {len(shared)} other setting(s): {', '.join(shared)}" if shared else ""
                if exposed is not None:
                    note += "; MATCHES A KNOWN EXPOSED VALUE" if value_sha256(kept) in exposed else "; not a known exposed value"
                print(f"  backup {bk}: {'same as' if kept in olds else 'differs from'} the Railway value{note}")
            else:
                print(f"  backup {bk}: no value at {a.path}")
        if not found:
            print("  nothing to change")
            continue
        print(f"  {len(found)} service(s), {len(olds)} distinct current value(s)")
        if single and unlocatable:
            message = (f"  {a.path} could not be located exactly in the DNA of: {', '.join(unlocatable)}. "
                       "Fix that DNA first, so every service changes together.")
            if a.dry_run:
                print(message)
                continue
            raise SystemExit(message + " Nothing was changed.")
        if single and len(olds) > 1:
            message = (f"  The services hold different values at {a.path}. Data encrypted under each would need its own "
                       "rotation; make them agree first.")
            if a.dry_run:
                print(message)
                continue
            raise SystemExit(message + " Nothing was changed.")
        if a.dry_run:
            continue
        mongo = not single and all(re.match(r"mongodb(\+srv)?://[^:/@]+:[^@]+@", o) for o in olds)
        new_user = ""
        if a.value_file:
            entered = read_value_file(a.value_file)
        elif a.value_env:
            entered = os.environ.get(a.value_env, "")
            if not entered:
                raise SystemExit(f"  {a.value_env} is not set; nothing was changed.")
        else:
            new_user = input(f"  New Atlas USERNAME for {env} (Enter keeps the current one): ").strip() if mongo else ""
            if new_user and not re.fullmatch(r"[A-Za-z0-9._-]+", new_user):
                raise SystemExit("  That username has characters Atlas usernames don't use; nothing was changed.")
            prompt = "New Atlas PASSWORD only" if mongo else f"New value for {a.path}"
            entered = getpass.getpass(f"  {prompt} in {env} (hidden): ")
            if not entered or entered != getpass.getpass("  Type it again: "):
                raise SystemExit("  The two entries were empty or did not match; nothing was changed.")
        def replacement(old):
            if not mongo:
                return entered
            return re.sub(r"^(mongodb(?:\+srv)?://)([^:/@]+):[^@]+(@)",
                          lambda m: m.group(1) + (new_user or m.group(2)) + ":"
                          + urllib.parse.quote(entered, safe="") + m.group(3), old)
        new = replacement(next(iter(olds)))
        if new in olds:
            raise SystemExit("  That is the current value; nothing was changed.")
        for s, raw, old, nparts in found:
            new = replacement(old)
            if single:
                updated, compared = set_path_text(raw, a.path, new)
                checked = f", {compared} other settings unchanged"
            else:
                updated = raw.replace(esc(old), esc(new))
                check = json.loads(updated.lstrip("\ufeff"))
                assert get_path(check, a.path) == new and esc(old) not in updated
                checked = ""
            written = write_dna(eid, s["id"], updated, nparts, [esc(new)], upsert_variable)
            back, back_parts = dna_of(eid, s["id"])
            ok = back == updated and back_parts == written
            print(f"  {s['name']}: {'updated and checked' if ok else 'WRITE NOT CONFIRMED - check this service'}"
                  f" ({written} part(s){checked})")
        bk = BACKUPS.get(env)
        if bk and os.path.exists(bk):
            # Read as written (a byte order mark, if any, stays in the text and is written back).
            with open(bk, encoding="utf-8", newline="") as f:
                text = f.read()
            if single:
                current = get_path(load_dna(text), a.path)
                # The backup mirrors Railway, so it takes the new value even if an earlier run left it behind.
                text, compared = set_path_text(text, a.path, new)
                with open(bk, "w", encoding="utf-8", newline="") as f:
                    f.write(text)
                was = "" if current in olds else " (it was behind Railway)"
                print(f"  backup {bk}: {a.path} updated{was}, {compared} other settings unchanged")
            else:
                n = sum(text.count(esc(o)) for o in olds)
                for o in olds:
                    text = text.replace(esc(o), esc(replacement(o)))
                with open(bk, "w", encoding="utf-8", newline="") as f:
                    f.write(text)
                print(f"  backup {bk}: {n} place(s) updated")
        print(f"  {env} done. Railway is redeploying these services.")


if __name__ == "__main__":
    main()
