"""Build an original two-gate single-player test corridor with ericw-tools."""
import argparse
from pathlib import Path
import shutil
import struct
import subprocess
import tempfile

from check_echo_map import check


def textures():
    """Original indexed WAD2 mip textures. One stripe for silver, two for gold."""
    wad = bytearray(12)
    directory = bytearray()
    names = (b"stone", b"silver", b"gold", b"skip")
    for stripes, name in enumerate(names):
        offset = len(wad)
        wad.extend(struct.pack("<16s6I", name, 64, 64, 40, 4136, 5160, 5416))
        for size in (64, 32, 16, 8):
            for y in range(size):
                for x in range(size):
                    edge = min(x, y, size-1-x, size-1-y) < size//8
                    band = (x*8//size in ((3, 4) if stripes == 1 else (2, 5)))
                    colour = (5, 14, 111, 5)[stripes]
                    wad.append(2 if edge else colour if not stripes or band else colour-4)
        length = len(wad)-offset
        directory.extend(struct.pack("<III4B16s", offset, length, length, 68, 0, 0, 0, name))
    struct.pack_into("<4sII", wad, 0, b"WAD2", len(names), len(wad))
    return wad + directory


def box(x, y, z, X, Y, Z, texture="stone"):
    def face(a, b, c):
        points = " ".join("( %d %d %d )" % p for p in (a, b, c))
        return f"{points} {texture} 0 0 0 1 1\n"
    return ("{\n" +
            face((x,y,z),(x,Y,z),(x,Y,Z)) + face((X,y,z),(X,y,Z),(X,Y,Z)) +
            face((x,y,z),(x,y,Z),(X,y,Z)) + face((x,Y,z),(X,Y,z),(X,Y,Z)) +
            face((x,y,z),(X,y,z),(X,Y,z)) + face((x,y,Z),(x,Y,Z),(X,Y,Z)) + "}\n")


def level():
    def entity(kind, brushes="", **fields):
        props = dict(classname=kind, **fields)
        return "{\n" + "".join(f'"{k}" "{v}"\n' for k,v in props.items()) + brushes + "}\n"
    shell = (box(-16,-112,-16,1040,112,0) + box(-16,-112,160,1040,112,176) +
             box(-16,-112,0,1040,-96,160) + box(-16,96,0,1040,112,160) +
             box(-16,-96,0,0,96,160) + box(1024,-96,0,1040,96,160))
    result = entity("worldspawn", shell, wad="echo_walk.wad", message="The Two Echoes")
    result += entity("info_player_start", origin="64 0 32", angle=0)
    for x in (96, 288, 512, 672, 896):
        result += entity("light", origin=f"{x} 0 112", light=300)
    for x, metal in ((352,"silver"), (736,"gold")):
        result += entity("func_button", box(x-112,80,32,x-48,96,96,metal),
                         target=metal, angle=90, lip=4, wait=1)
        result += entity("oasis_"+metal+"_gate", origin=f"{x-80} 56 64",
                         targetname=metal, target=metal+"_door")
        result += entity("func_door", box(x,-96,0,x+16,96,160,metal),
                         targetname=metal+"_door", angle=-1, wait=-1, spawnflags=4)
    result += entity("trigger_once", box(928,-96,0,944,96,160),
                     message="Both Echo gates opened!")
    return result


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("tools", type=Path)
    parser.add_argument("mod", type=Path)
    args = parser.parse_args()
    dest = args.mod.resolve() / "maps" / "echo_walk.bsp"
    if dest.exists():
        parser.error("Refusing to overwrite an existing level")
    with tempfile.TemporaryDirectory() as tmp:
        root = Path(tmp)
        (root/"echo_walk.wad").write_bytes(textures())
        (root/"echo_walk.map").write_text(level(), encoding="ascii")
        bsp = root/"echo_walk.bsp"
        for name in ("qbsp", "vis", "light"):
            tool = shutil.which(name, path=str(args.tools.resolve()))
            if not tool:
                parser.error("Missing tool " + name)
            subprocess.run([tool, "echo_walk.map" if name == "qbsp" else bsp.name],
                           cwd=root, check=True, timeout=90)
            if (root/"echo_walk.pts").exists() or (root/"echo_walk.lin").exists():
                raise ValueError("Map leaks")
        data = bsp.read_bytes()
        check(data)
        dest.parent.mkdir(parents=True, exist_ok=True)
        with dest.open("xb") as output:
            output.write(data)
        print("Checked", dest)


if __name__ == "__main__":
    main()
