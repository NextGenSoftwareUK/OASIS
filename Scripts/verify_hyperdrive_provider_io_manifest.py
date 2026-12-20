#!/usr/bin/env python3
"""Verify that every public method in the Core Managers tree is in the HyperDrive provider-I/O review manifest.

Port of verify_hyperdrive_provider_io_manifest.ps1 (same scanner, dispositions, CSV layout and checks).
Run with --update-manifest after intentionally reviewing new manager methods, then review the generated
dispositions before committing the manifest.

Usage:
    python3 Scripts/verify_hyperdrive_provider_io_manifest.py [--update-manifest] [--manifest-path PATH]
"""
import argparse
import csv
import os
import re
import sys

REPO_ROOT = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), ".."))
MANAGER_ROOT = os.path.join(REPO_ROOT, "OASIS Architecture", "NextGenSoftware.OASIS.API.Core", "Managers")
DEFAULT_MANIFEST = "Docs/WIP/HyperDrive-Providers/HYPERDRIVE_V2_PUBLIC_MANAGER_METHOD_MANIFEST.csv"
FIELDS = ["SourceFile", "Line", "Signature", "ProviderBacked", "Disposition"]
I = re.IGNORECASE  # PowerShell -match is case-insensitive.


def normalize(value):
    return re.sub(r"\s+", " ", value).strip()


def get_disposition(relative_path, body):
    if re.search(r"/OASIS HyperDrive/Synchronization/", relative_path, I):
        return "HostedTransactionalBoundary"
    if re.search(r"/OASIS HyperDrive/Provider Management/", relative_path, I):
        return "RuntimeControlPlane"
    if re.search(r"/OASIS HyperDrive/OASISHyperDrive\.cs$", relative_path, I):
        return "CentralV2Router"
    if re.search(r"/OASIS HyperDrive/", relative_path, I):
        return "LocalHyperDriveAnalytics"
    if re.search(r"/(AvatarManager|HolonManager)/", relative_path, I):
        return "ModeAwareLegacyAndV2Boundary"
    if re.search(r"/EmailManager\.", relative_path, I):
        return "ExplicitExternalTransport"
    # Quote feed over plain HTTP: not a storage provider, so SendAsync/Load are transport, not provider I/O.
    if re.search(r"/Bridge/Services/CoinGeckoExchangeRateService\.", relative_path, I):
        return "ExplicitExternalTransport"
    if re.search(r"\b(?:_holonManager|HolonManager|_avatarManager|AvatarManager|_walletManager|WalletManager)\b", body, I):
        return "CoveredManagerDelegation"
    if re.search(r"\b(?:OASISHyperDrive|RouteRequest(?:Async)?|LoadBalanceRequest(?:Async)?)\b", body, I):
        return "CentralV2Delegation"
    if re.search(r"\b(?:IOASIS\w*Provider|OASISStorageProvider|CurrentStorageProvider|GetStorageProvider|ActivateProvider|ProviderManager)\b", body, I):
        return "ExplicitProviderNativeOrAdministrative"
    return "LocalOrchestration"


def is_provider_backed(body, disposition):
    if disposition != "LocalOrchestration":
        return True
    return re.search(r"\.(?:Load|Save|Delete|Remove|Search|Send|Mint|Burn|Transfer|Import|Export)[A-Z]\w*(?:Async)?\s*\(", body, I) is not None


def read_lines(path):
    with open(path, encoding="utf-8-sig", newline="") as handle:
        text = handle.read()
    lines = re.split(r"\r\n|\n|\r", text)
    if lines and lines[-1] == "":
        lines.pop()  # Get-Content does not return the empty piece after the final newline.
    return lines


def first_brace_or_semicolon(text):
    positions = [p for p in (text.find("{"), text.find(";")) if p >= 0]
    return min(positions) if positions else -1


def scan_declarations(lines):
    declarations = []
    index = 0
    while index < len(lines):
        line = lines[index]
        if not re.match(r"^\s*public\s+", line, I) or re.match(
                r"^\s*public\s+(?:sealed\s+|abstract\s+|partial\s+)*(?:class|interface|enum|record|struct)\b", line, I):
            index += 1
            continue
        if re.match(r"^\s*public\s+(?:static\s+)?(?:event|delegate)\b", line, I):
            index += 1
            continue
        declaration = line.strip()
        cursor = index
        while ("(" not in declaration and not re.search(r"[{;]|=>", declaration)
               and cursor + 1 < len(lines) and cursor - index < 30):
            cursor += 1
            declaration += " " + lines[cursor].strip()
        paren = declaration.find("(")
        stop = first_brace_or_semicolon(declaration)
        if paren < 0 or (stop >= 0 and stop < paren):
            index += 1
            continue
        while ")" not in declaration and cursor + 1 < len(lines) and cursor - index < 30:
            cursor += 1
            declaration += " " + lines[cursor].strip()
        if ")" not in declaration:
            index += 1
            continue
        signature_text = declaration[: declaration.rfind(")") + 1]
        if re.search(r"\b(?:get|set|add|remove)\s*\(", signature_text, I):
            index += 1
            continue
        prefix = normalize(signature_text[: signature_text.index("(")])
        if re.search(r"[{;}]|=>|=", prefix):  # Exclude properties/field initializers calling methods.
            index += 1
            continue
        prefix = re.sub(r"^public\s+(?:(?:static|async|virtual|override|new|sealed|partial|unsafe|extern)\s+)*", "", prefix, flags=I)
        if not re.search(r"\s", prefix):  # Constructor, not a method.
            index += 1
            continue
        declarations.append({"index": index, "line": index + 1, "signature": normalize(signature_text)})
        index = cursor + 1
    return declarations


def scan_rows():
    rows = []
    paths = []
    for directory, _, names in os.walk(MANAGER_ROOT):
        for name in names:
            if name.lower().endswith(".cs"):
                paths.append(os.path.join(directory, name))
    for path in sorted(paths, key=lambda p: p.lower()):
        lines = read_lines(path)
        declarations = scan_declarations(lines)
        relative = os.path.relpath(path, REPO_ROOT).replace("\\", "/")
        for position, declaration in enumerate(declarations):
            end = declarations[position + 1]["index"] - 1 if position + 1 < len(declarations) else len(lines) - 1
            body = "\n".join(lines[declaration["index"]: end + 1])
            disposition = get_disposition(relative, body)
            rows.append({
                "SourceFile": relative,
                "Line": str(declaration["line"]),
                "Signature": declaration["signature"],
                "ProviderBacked": "True" if is_provider_backed(body, disposition) else "False",
                "Disposition": disposition,
            })
    rows.sort(key=lambda r: (r["SourceFile"].lower(), int(r["Line"]), r["Signature"].lower()))
    return rows


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--update-manifest", action="store_true")
    parser.add_argument("--manifest-path", default=DEFAULT_MANIFEST)
    args = parser.parse_args()
    manifest = os.path.abspath(os.path.join(REPO_ROOT, args.manifest_path))
    rows = scan_rows()

    if args.update_manifest:
        os.makedirs(os.path.dirname(manifest), exist_ok=True)
        with open(manifest, "w", encoding="utf-8", newline="") as handle:
            writer = csv.DictWriter(handle, fieldnames=FIELDS, quoting=csv.QUOTE_ALL, lineterminator="\r\n")
            writer.writeheader()
            writer.writerows(rows)
        print(f"Updated {manifest} with {len(rows)} public manager methods.")
        return 0

    if not os.path.isfile(manifest):
        print(f"Provider-I/O manifest is missing: {manifest}. Run this script with --update-manifest and review it.", file=sys.stderr)
        return 1
    with open(manifest, encoding="utf-8-sig", newline="") as handle:
        expected = list(csv.DictReader(handle))

    def key(row):
        return f"{row['SourceFile']}|{row['Signature']}".lower()

    actual_keys = [key(r) for r in rows]
    expected_keys = [key(r) for r in expected]
    expected_set, actual_set = set(expected_keys), set(actual_keys)
    missing = [k for k in actual_keys if k not in expected_set]
    stale = [k for k in expected_keys if k not in actual_set]
    invalid = [r for r in expected if r["ProviderBacked"].lower() == "true" and r["Disposition"].lower() == "localorchestration"]

    if missing or stale or invalid:
        if missing:
            print("Unreviewed public methods:\n" + "\n".join(missing), file=sys.stderr)
        if stale:
            print("Stale manifest methods:\n" + "\n".join(stale), file=sys.stderr)
        if invalid:
            print(f"Provider-backed methods lack an intentional disposition: {len(invalid)}", file=sys.stderr)
        return 1

    provider_backed = sum(1 for r in expected if r["ProviderBacked"].lower() == "true")
    print(f"HyperDrive provider-I/O manifest verified: {len(expected)} public manager methods; "
          f"{provider_backed} provider-backed/delegating methods intentionally classified.")
    return 0


if __name__ == "__main__":
    sys.exit(main())
