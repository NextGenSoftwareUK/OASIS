"""Exercise the real QuakeC compiler without a game installation or campaign keys."""
from pathlib import Path
import subprocess
import struct
import sys
import tempfile

from build_echo_gates import verify


def main():
    compiler = Path(sys.argv[1]).resolve(strict=True)
    builder = Path(__file__).with_name("build_echo_gates.py").resolve()
    with tempfile.TemporaryDirectory() as temp:
        root = Path(temp)
        src = root / "src"
        src.mkdir()
        manifest = src / "progs.src"
        manifest.write_text("../progs.dat\nfixture.qc\n", encoding="ascii")
        (src / "fixture.qc").write_text("""
entity self, world, activator;
float deathmatch, coop;
void end_sys_globals;
.string classname, target, targetname;
.float health;
.void() use;
void end_sys_fields;
entity(entity start, .string field, string value) find = #18;
void() SUB_Null = {};
void() SUB_UseTargets = { self.health = self.health + 1; };
""", encoding="ascii")
        mod = root / "echoes"
        command = [sys.executable, "-B", str(builder), str(manifest), str(compiler), str(mod)]
        subprocess.run(command, check=True, timeout=60)
        product = mod / "progs.dat"
        data = product.read_bytes()
        verify(data)
        try:
            verify(data, playable=True)
        except ValueError as exc:
            if "worldspawn" not in str(exc):
                raise
        else:
            raise RuntimeError("Compiler fixture accepted as a playable game")
        if (root / "progs.dat").exists() or (src / "oquake_echo_gate.qc").exists():
            raise RuntimeError("The build changed the source installation")
        for name in (b"oasis_silver_gate", b"oasis_gold_gate", b"oasis_echo_use", b"ex_OQuake_CheckDoorAccess"):
            try:
                verify(data.replace(name, b"x" * len(name)))
            except ValueError:
                continue
            raise RuntimeError("Missing symbol accepted: " + name.decode())
        offset, count, strings = struct.unpack_from("<iii", data, 32)
        for i in range(count):
            function = offset + i*36
            name = struct.unpack_from("<i", data, function+16)[0]
            if data.startswith(b"ex_OQuake_CheckDoorAccess\0", strings+name):
                for field in (4, 8):
                    invalid = bytearray(data)
                    struct.pack_into("<i", invalid, function+field, 1)
                    try:
                        verify(bytes(invalid))
                    except ValueError:
                        continue
                    raise RuntimeError("Unbindable door extension accepted")
        product.write_bytes(b"existing mod")
        retry = subprocess.run(command, capture_output=True, timeout=60)
        if not retry.returncode or b"Refusing to overwrite" not in retry.stderr or product.read_bytes()!=b"existing mod":
            raise RuntimeError("Existing mod was not protected")
        print("Relay compilation, symbol checks, source isolation and overwrite protection passed")


if __name__ == "__main__":
    main()
