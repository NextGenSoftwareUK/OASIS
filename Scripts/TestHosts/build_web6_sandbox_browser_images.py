"""Build OASIS API images from the pinned local Git checkout without Docker credentials."""
import argparse
from pathlib import Path
import re
import subprocess
import sys
import tempfile

ROOT = Path(__file__).resolve().parents[2]
CLONE_STEP = re.compile(
    r"^ARG GITHUB_PAT\n"
    r"COPY Docker/clone-pinned-oasis-dependencies\.sh[^\n]*\n"
    r"RUN chmod \+x /tmp/clone-pinned-oasis-dependencies\.sh [^\n]*\n"
    r"    && /tmp/clone-pinned-oasis-dependencies\.sh [^\n]*\n"
    r"    && rm /tmp/clone-pinned-oasis-dependencies\.sh [^\n]*\n",
    re.MULTILINE,
)
MODULES = (
    "OASIS Architecture/NextGenSoftware.OASIS.API.Core",
    "ONODE/NextGenSoftware.OASIS.API.ONODE.Core",
    "ONODE/ONODEManager",
    "STAR ODK",
    "WEB6",
    "OASIS Omniverse/OGEngineClient",
    "HoloNET-ORM",
)


def verify_checkout():
    subprocess.run(
        [sys.executable, "-B", "Scripts/validate_railway_dependency_manifest.py", "--require-gitlinks"],
        cwd=ROOT, check=True,
    )
    result = subprocess.check_output(
        ["git", "submodule", "status", "--", *MODULES], cwd=ROOT, text=True,
    )
    lines = result.splitlines()
    if len(lines) != len(MODULES) or any(not line.startswith(" ") for line in lines):
        raise RuntimeError("Check out all seven backend dependencies at their parent gitlinks first.")


def local_build(api, scratch, builder=None):
    dockerfile = ROOT / "Docker" / f"Dockerfile.{api}"
    text = dockerfile.read_text(encoding="utf-8")
    # The seven verified source trees are already in the build context.
    local_source, substitutions = CLONE_STEP.subn("", text)
    if substitutions != 1:
        raise RuntimeError(f"Expected one authenticated clone step in {dockerfile.name}.")
    if api == "web4":
        anchor = "RUN test -f /app/publish/DNA/STAR_DNA.json"
        if local_source.count(anchor) != 1:
            raise RuntimeError("Expected one WEB4 publish marker for the disposable allowance fixture.")
        fixture = (
            "RUN dotnet build /src/Scripts/TestHosts/Fixtures/Track10AllowanceFixture/Track10AllowanceFixture.csproj "
            "-c Release -o /tmp/track10-allowance -p:Web4FixtureAssemblies=/app/publish "
            "-p:ImportDirectoryBuildProps=false -p:ImportDirectoryBuildTargets=false \\\n"
            "    && cp /tmp/track10-allowance/Track10AllowanceFixture.dll /app/publish/\n"
        )
        local_source = local_source.replace(anchor, fixture + anchor)
    local_file = scratch / dockerfile.name
    local_file.write_text(local_source, encoding="utf-8")
    args = ["docker", "build"]
    if builder:
        args = ["docker", "buildx", "build", "--builder", builder, "--load"]
    args.extend(["-f", str(local_file), "-t", f"oasis-track10-{api}:local"])
    if api == "web4":
        args += ["--build-arg", "OASIS_SANDBOX_RUNTIMES=false"]
    subprocess.run([*args, "."], cwd=ROOT, check=True)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--builder", help="Use a dedicated Docker Buildx builder for removable local cache.")
    args = parser.parse_args()
    verify_checkout()
    with tempfile.TemporaryDirectory(prefix="web6-browser-build-") as scratch:
        for api in ("web4", "web6"):
            local_build(api, Path(scratch), args.builder)
