#!/usr/bin/env bash
# Compile this repo's ODOOM or OQuake integration file against the real engine headers, without building or linking the
# game. The engine checkout gets this repo's integration and OGLib headers, so a change here that no longer compiles
# fails before it is copied to the game repo.
#
# Usage (from the OASIS repo root): Scripts/CI/compile_game_integration.sh <odoom|oquake> <engine checkout>
# Linux uses the system compiler; Windows needs an MSVC developer environment. OQuake on Windows also needs
# VULKAN_HEADERS to point at a Vulkan-Headers checkout.
set -euo pipefail

[ "$#" -eq 2 ] || { echo "usage: $0 <odoom|oquake> <engine checkout>" >&2; exit 2; }
game="$1"
engine="$2"
games="OASIS Omniverse/OGames"

case "$game" in
  odoom)
    for file in uzdoom_ogengine_integration.cpp uzdoom_ogengine_integration.h odoom_branding.h ogengine.h ogengine_sync.h; do
      cp "$games/ODOOM/$file" "$engine/src/"
    done
    cp "OASIS Omniverse/OGLib/"*.h "$engine/src/"
    extra=()
    [ "${OS:-}" != "Windows_NT" ] || extra=(-DCMAKE_C_COMPILER=cl -DCMAKE_CXX_COMPILER=cl)
    cmake -B "$engine/build" -S "$engine" -G Ninja -DCMAKE_BUILD_TYPE=Release -DPK3_QUIET_ZIPDIR=ON "${extra[@]}" \
      -DOASIS_STAR_API=ON -DOGENGINE_DIR="$(cd "$engine/src" && pwd)"
    # Only this object and what it needs generated first (Ninja builds those), not the whole engine.
    object=$(ninja -C "$engine/build" -t targets all | grep -oE '^[^:]*uzdoom_ogengine_integration\.cpp\.(o|obj)' | head -n 1)
    [ -n "$object" ] || { echo "The engine build has no target for the ODOOM integration file." >&2; exit 1; }
    ninja -C "$engine/build" "$object"
    ;;
  oquake)
    for file in oquake_ogengine_integration.c oquake_ogengine_integration.h oquake_version.h ogengine.h ogengine_sync.h; do
      cp "$games/OQuake/Code/$file" "$engine/Quake/"
    done
    cp "OASIS Omniverse/OGLib/"*.h "$engine/Quake/"
    if [ "${OS:-}" = "Windows_NT" ]; then
      : "${VULKAN_HEADERS:?set VULKAN_HEADERS to a Vulkan-Headers checkout}"
      (cd "$engine" && MSYS2_ARG_CONV_EXCL='*' cl /nologo /c /std:c11 /FoQuake/oquake_ogengine_integration.obj \
        /DOASIS_STAR_API /DOASIS_STAR_SYNC_IN_CLIENT /DWIN32 /D_WINDOWS /D_CRT_SECURE_NO_WARNINGS \
        /D_CRT_NONSTDC_NO_DEPRECATE /D_WINSOCK_DEPRECATED_NO_WARNINGS \
        /IQuake /IQuake/mimalloc /IWindows/SDL2/include /IWindows/misc/include /IWindows/codecs/include \
        "/I$VULKAN_HEADERS/include" Quake/oquake_ogengine_integration.c)
    else
      CFLAGS="-DOASIS_STAR_API -DOASIS_STAR_SYNC_IN_CLIENT" make -C "$engine/Quake" oquake_ogengine_integration.o
    fi
    ;;
  *)
    echo "unknown game: $game" >&2
    exit 2
    ;;
esac
echo "$game integration file compiles."
