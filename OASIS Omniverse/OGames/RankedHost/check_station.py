"""Exercise both station protocols with an isolated real worker and stub storage."""
import argparse
import os
from pathlib import Path
import subprocess
import tempfile


def check(compiler, worker):
    root = Path(__file__).resolve().parent
    for name, mode in (("test_delta", "--lab"), ("test_doom_sprint", "--doom-sprint")):
        with tempfile.TemporaryDirectory() as tmp:
            folder = Path(tmp)
            spool = folder / "spool"
            spool.mkdir()
            exe = folder / ("station.exe" if os.name == "nt" else "station")
            args = [*compiler, "-std=gnu11", str(root / (name + ".c")), "-o", str(exe)]
            if os.name == "nt":
                args.append("-lbcrypt")
            subprocess.run(args, check=True)
            with subprocess.Popen([str(exe), str(spool)]) as host:
                try:
                    subprocess.run(["dotnet", str(worker), str(spool), mode], check=True, timeout=30)
                    if host.wait(timeout=15):
                        raise RuntimeError(name + " failed")
                    if list(spool.glob("*.seat*")):
                        raise RuntimeError(name + " leaked a pairing file")
                finally:
                    if host.poll() is None:
                        host.kill()


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("worker", type=Path)
    parser.add_argument("--cc", nargs="+", default=["cc"])
    options = parser.parse_args()
    check(options.cc, options.worker)
