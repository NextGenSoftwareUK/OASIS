#!/usr/bin/env python3
"""Generate the provider x COSMIC capability matrix from a committed revision.

A provider has a capability when any non-test .cs file of its project declares a class that
implements a Core COSMIC or native data provider contract (source presence only: native
acceptance is recorded separately in CQL_PARITY_CHECKLIST.md).
Usage: python3 Scripts/cosmic_provider_capability_matrix.py [--check] [--ref REVISION]
"""
import argparse
import os
import re
import subprocess
import posixpath
from collections import defaultdict
from xml.etree import ElementTree

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
CORE_PATH = "OASIS Architecture/NextGenSoftware.OASIS.API.Core"
CORE = os.path.join(ROOT, CORE_PATH)
CORE_CONTRACT_DIRECTORIES = ("Interfaces", "Queries", "Objects/NativeData")
OUT = os.path.join(ROOT, "Docs", "WIP", "COSMIC ORM", "PROVIDER_COSMIC_CAPABILITY_MATRIX.md")
PROJECT = re.compile(r"NextGenSoftware\.OASIS\.API\.Providers\.(\w+)")
SKIP_DIRECTORIES = {"bin", "obj"}

def git(directory, *args, data=None, allow_empty=False):
    result = subprocess.run(["git", *args], cwd=directory, input=data, capture_output=True)
    if allow_empty and result.returncode == 1 and not result.stderr:
        return b""
    result.check_returncode()
    return result.stdout


def matching_sources(directory, revision, pattern, *paths):
    matches = git(directory, "grep", "-l", "-z", "-E", pattern, revision, "--", *paths, allow_empty=True)
    return [entry.decode("utf-8") for entry in matches.split(b"\0") if entry]


def read_blobs(directory, revisions):
    if not revisions:
        return
    request = ("\n".join(revisions) + "\n").encode("utf-8")
    data = git(directory, "cat-file", "--batch", data=request)
    cursor = 0
    for revision in revisions:
        end = data.index(b"\n", cursor)
        _, kind, length = data[cursor:end].split()
        if kind != b"blob":
            raise ValueError(f"Expected source blob: {revision}")
        length = int(length)
        begin = end + 1
        yield revision, data[begin:begin + length].decode("utf-8", errors="replace")
        cursor = begin + length + 1


def interfaces(core_revision):
    contracts = {}
    interface = re.compile(
        r"\binterface\s+((?:ICosmic\w+(?:StorageProvider|Provider|Reader)|INativeData\w+Provider))\b"
        r"(?:\s*<[^{};]*?>)?(?:\s*:\s*([^{};]+))?"
    )
    sources = matching_sources(CORE, core_revision, r"interface[[:space:]]+I(Cosmic|NativeData)", *CORE_CONTRACT_DIRECTORIES)
    for _, text in read_blobs(CORE, sources):
        for name, bases in interface.findall(text):
            contracts[name] = set(re.findall(r"\b(?:ICosmic|INativeData)\w+\b", bases))
    return contracts


def inherited_contracts(names, contracts):
    expanded = set(names)
    remaining = list(names)
    while remaining:
        for base in contracts[remaining.pop()] & contracts.keys() - expanded:
            expanded.add(base)
            remaining.append(base)
    return expanded


CLASS_DECLARATION = re.compile(
    r"(?m)^\s*(?:public|internal)\s+(?:(?:abstract|sealed|partial|static|new|unsafe)\s+)*"
    r"class\s+(\w+)\s*(?:<[^{};>]*>)?\s*(?:\([^{};]*?\))?\s*(?::\s*([^{};]*))?"
)
NAMESPACE = re.compile(r"(?m)^\s*namespace\s+([\w.]+)\s*[{;]")
USING = re.compile(r"(?m)^\s*(?:global\s+)?using\s+([\w.]+)\s*;")
BASE_TYPE = re.compile(r"(?:global::)?([\w.]+)")


def declared_types(bases):
    """Read the top-level type names in a C# base list."""
    depth = 0
    start = 0
    for index, character in enumerate(bases):
        if character in "<(":
            depth += 1
        elif character in ">)":
            depth -= 1
        elif character == "," and depth == 0:
            match = BASE_TYPE.match(bases[start:index].strip())
            if match:
                yield match[1]
            start = index + 1
    match = BASE_TYPE.match(bases[start:].strip())
    if match:
        yield match[1]


def referenced_projects(revision, project_files):
    by_path = {path: project for project, path in project_files.items()}
    revisions = {revision + ":" + path: project for project, path in project_files.items()}
    references = defaultdict(set)
    for key, source in read_blobs(ROOT, list(revisions)):
        project = revisions[key]
        for item in ElementTree.fromstring(source).iter():
            if item.tag.rsplit("}", 1)[-1] != "ProjectReference":
                continue
            referent = item.get("Include", "").replace("\\", "/")
            path = posixpath.normpath(posixpath.join(project, referent))
            if path in by_path:
                references[project].add(by_path[path])
    return references


def apply_provider_class_inheritance(revision, names, project_files, sources, rows, projects):
    references = referenced_projects(revision, project_files)
    entries = defaultdict(set)
    links = defaultdict(list)
    types = defaultdict(set)
    known_contracts = set(names)
    for revision_path, content in read_blobs(ROOT, list(sources)):
        project = sources[revision_path]
        namespaces = set(NAMESPACE.findall(content))
        if len(namespaces) != 1:
            continue
        namespace, = namespaces
        imports = frozenset(USING.findall(content)) | {namespace}
        for name, bases in CLASS_DECLARATION.findall(content):
            full_name = namespace + "." + name
            key = (project, full_name)
            types[name].add(key)
            for base_type in declared_types(re.split(r"\bwhere\b", bases, maxsplit=1)[0]):
                if base_type.rsplit(".", 1)[-1] in known_contracts:
                    entries[key].add(base_type.rsplit(".", 1)[-1])
                else:
                    links[key].append((base_type, imports))

    edges = defaultdict(set)
    for child, declarations in links.items():
        project = child[0]
        for name, imports in declarations:
            matching = [candidate for candidate in types[name.rsplit(".", 1)[-1]]
                        if (candidate[0] == project or candidate[0] in references[project])
                        and (candidate[1] == name or any(candidate[1] == namespace + "." + name for namespace in imports))]
            if len(matching) == 1 and matching[0] != child:
                edges[child].add(matching[0])

    # Interfaces on the same partial class are collected before propagation.
    # Propagate only resolvable links and terminate even on malformed cyclic input.
    changed = True
    while changed:
        changed = False
        for child, parents in edges.items():
            inherited = set().union(*(entries[parent] for parent in parents)) - entries[child]
            if inherited:
                entries[child].update(inherited)
                rows[projects[child[0]]].update(inherited)
                changed = True


def providers(revision, names):
    rows = {}
    projects = {}
    project_files = {}
    paths = git(ROOT, "ls-tree", "-r", "-z", "--name-only", revision, "--", "Providers")
    for path in paths.decode("utf-8").split("\0"):
        parts = path.split("/")
        if len(parts) != 4 or not parts[3].endswith(".csproj"):
            continue
        match = PROJECT.fullmatch(parts[2])
        if match and PROJECT.fullmatch(parts[3][:-7]):
            project = "/".join(parts[:3])
            projects[project] = match[1]
            project_files[project] = path
            rows.setdefault(match[1], set())

    sources = matching_sources(ROOT, revision, "ICosmic|INativeData", "Providers")
    files = {}
    for source in sources:
        _, path = source.split(":", 1)
        parts = path.split("/")
        project = "/".join(parts[:3])
        if (project in projects and path.endswith(".cs") and
                not any(name in SKIP_DIRECTORIES or name.endswith("Tests") for name in parts[3:-1])):
            files[source] = projects[project]

    capability = re.compile(r"\b(" + "|".join(re.escape(name) for name in names) + r")\b")
    for source, text in read_blobs(ROOT, list(files)):
        for declaration in re.split(r"[{};]", text):
            if "class " in declaration and ":" in declaration:
                rows[files[source]].update(capability.findall(declaration))
    class_sources = {}
    for entry in matching_sources(ROOT, revision, "[[:space:]]class[[:space:]]|^class[[:space:]]", "Providers"):
        _, path = entry.split(":", 1)
        parts = path.split("/")
        project = "/".join(parts[:3])
        if (project in projects and path.endswith(".cs") and
                not any(name in SKIP_DIRECTORIES or name.endswith("Tests") for name in parts[3:-1])):
            class_sources[entry] = project
    apply_provider_class_inheritance(revision, names, project_files, class_sources, rows, projects)
    return rows

def render(revision):
    core_revision = git(ROOT, "rev-parse", f"{revision}:{CORE_PATH}").decode().strip()
    contracts = interfaces(core_revision)
    names = sorted(contracts)
    rows = {provider: inherited_contracts(names, contracts)
            for provider, names in providers(revision, names).items()}
    short = [(n[len("ICosmic"):] if n.startswith("ICosmic") else n[1:]).removesuffix("StorageProvider").removesuffix("Provider") or n for n in names]
    out = ["# Provider × COSMIC capability matrix", "",
           "Generated by `python3 Scripts/cosmic_provider_capability_matrix.py` — do not edit by hand.",
           "A ✓ identifies a direct or inherited contract in shipping source, including resolved provider base classes.",
           "A blank cell records no declaration found by this source scan.",
           "The NativeData columns describe import, schema and saved virtual-source contracts. Native acceptance per feature lives in [CQL_PARITY_CHECKLIST.md](CQL_PARITY_CHECKLIST.md).", "",
           "| Provider | " + " | ".join(short) + " | Count |",
           "|---|" + "---|" * (len(names) + 1)]
    for p in sorted(rows, key=lambda k: (-len(rows[k]), k)):
        out.append("| " + p + " | " + " | ".join("✓" if n in rows[p] else "" for n in names) + " | %d |" % len(rows[p]))
    out += ["", "Provider projects: %d. Projects with declared interfaces: %d. Interfaces: %d." %
            (len(rows), sum(bool(values) for values in rows.values()), len(names)), ""]
    return "\n".join(out)

if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--check", action="store_true")
    parser.add_argument("--ref", default="HEAD", help="Scan the specified committed revision")
    args = parser.parse_args()
    revision = git(ROOT, "rev-parse", "--verify", args.ref + "^{commit}").decode().strip()
    text = render(revision)
    if args.check:
        cur = open(OUT, encoding="utf-8").read() if os.path.exists(OUT) else ""
        if cur.replace(chr(13), "") != text: print("Matrix is stale; regenerate it."); raise SystemExit(1)
        print("Matrix is current."); raise SystemExit(0)
    open(OUT, "w", encoding="utf-8", newline="\n").write(text); print(OUT)
