#!/usr/bin/env python3
"""Print the Railway watch paths of each WEB4-WEB10 service: the folders of its ProjectReference closure.

Run from a checkout with its submodules:  python3 Scripts/Railway/watch_paths.py [repo-root]
Each line of output is one service and the JSON to paste into its Watch Paths setting.
"""
import json
import pathlib
import re
import sys

# Inputs of every image besides its projects.
COMMON = ["Docker/**", ".dockerignore", "Directory.Build.*", "global.json"]
PUBLISH = re.compile(r'RUN dotnet publish "([^"]+\.csproj)"')
WORKDIR = re.compile(r'WORKDIR "?/src/([^"\n\r]+?)"?\s*$', re.M)
REFERENCE = re.compile(r'<ProjectReference\s+Include="([^"]+)"')
# MSBuild properties used inside ProjectReference paths, with their default values.
PROPERTIES = {"$(StarDnaProjectPath)": "../../STAR ODK/NextGenSoftware.OASIS.STAR.STARDNA/NextGenSoftware.OASIS.STAR.DNA.csproj"}


def closure(project, root):
    seen, pending, unread = set(), [project], []
    while pending:
        current = pending.pop()
        if current in seen:
            continue
        seen.add(current)
        if not current.is_file():
            unread.append(current.relative_to(root).as_posix())
            continue
        text = re.sub(r"<!--.*?-->", "", current.read_text(encoding="utf-8-sig"), flags=re.S)
        for include in REFERENCE.findall(text):
            include = PROPERTIES.get(include, include)
            target = (current.parent / include.replace("\\", "/")).resolve()
            # Sibling repositories are cloned from pins in Docker/, which is already watched.
            if target.is_relative_to(root):
                pending.append(target)
    return seen, unread


def watch_paths(dockerfile, root):
    text = dockerfile.read_text(encoding="utf-8-sig")
    project = root / WORKDIR.findall(text)[-1] / PUBLISH.search(text).group(1)
    projects, unread = closure(project.resolve(), root)
    if not project.is_file():
        raise SystemExit(f"{project} is missing")
    folders = sorted({p.parent.relative_to(root).as_posix() for p in projects})
    # A folder inside another watched folder adds nothing.
    folders = [f for f in folders if not any(f.startswith(other + "/") for other in folders)]
    return COMMON + [f + "/**" for f in folders] + ["!**/*.md"], unread


def main(argv):
    root = pathlib.Path(argv[1] if len(argv) > 1 else ".").resolve()
    failed = False
    for number in range(4, 11):
        paths, unread = watch_paths(root / "Docker" / f"Dockerfile.web{number}", root)
        print(f"WEB{number} {json.dumps(paths, separators=(',', ':'))}")
        for name in unread:
            failed = True
            print(f"error: WEB{number} references {name}, which is not checked out", file=sys.stderr)
    return 1 if failed else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))
