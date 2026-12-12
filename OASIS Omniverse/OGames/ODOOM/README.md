# ODOOM – Doom + OASIS STAR API

**ODOOM** is a fork of [UZDoom](https://github.com/UZDoom/UZDoom) with the **OASIS STAR API** integrated for cross-game features in the OASIS Omniverse. Keys collected in **OQuake**, **ODOOM3** (Doom 3 classic), **ODOOM3-BFG** (Doom 3 BFG), **ODuke3D** (Duke Nukem 3D, EDuke32 fork), **ODuke3D-RT** (Duke Nukem 3D ray-traced), or **OWolf3D** (Wolfenstein 3D, ECWolf fork) can open doors in ODOOM and vice versa (cross-game keys across all seven OASIS Omniverse games).

**Engine checkout (`UZDOOM_SRC`):** use **[NextGenSoftwareUK/ODOOM](https://github.com/NextGenSoftwareUK/ODOOM)** (patched UZDoom fork). Vanilla UZDoom is possible but the Omniverse build copies integration from this repo; the fork reduces drift. See [Docs/DEVELOPER_ONBOARDING.md](../../Docs/DEVELOPER_ONBOARDING.md).

ODOOM uses a native Windows/SDL2 stack with proper sound, music, and mouse handling. By NextGen World Ltd.

## Quick start

### Windows

1. **Prerequisites:** Visual Studio 2019+, CMake, Python 3, ODOOM/UZDoom clone (e.g. `C:\Source\ODOOM`). See [WINDOWS_INTEGRATION.md](WINDOWS_INTEGRATION.md).

2. **Build:** From this folder run:
   ```batch
   BUILD ODOOM.bat
   ```
   Output: **ODOOM.exe** and DLLs in `ODOOM\build\`. Put your IWAD (e.g. doom2.wad) there.

3. **Run:** Use **RUN ODOOM.bat** to build (if needed) and launch, or run `build\ODOOM.exe` directly.

4. **STAR API:** Set `STAR_USERNAME` / `STAR_PASSWORD` or `OGENGINE_KEY` / `STAR_AVATAR_ID` for cross-game keys and inventory.

### Linux (and macOS)

1. **Prerequisites:** pkg-config, SDL2, ODOOM/UZDoom clone (e.g. `$HOME/Source/ODOOM`). See **ODOOM Linux INSTALl.txt** for package install commands.

2. **Build:** From the ODOOM folder run:
   ```bash
   ./BUILD_ODOOM.sh
   ```
   The script creates `~/.local/share/games/odoom` automatically. Put your IWAD (doom.wad, doom2.wad, heretic.wad, etc.) in either:
   - **ODOOM/build/** (next to the ODOOM binary), or  
   - **~/.local/share/games/odoom** (created by the build and run scripts).

3. **Run:** `./RUN_ODOOM.sh` (builds if needed, ensures IWAD search paths and folder exist, then launches).

## Architecture

ODOOM sits at the top of the OASIS Omniverse integration stack:

```
uzdoom_ogengine_integration.cpp  (ODOOM engine hooks only)
         ↓
    OGLib  (shared C library — config, beamin, session shims)
         ↓
  OGEngineClient  (C# NativeAOT → ogengine.dll)
         ↓
  WEB4 / WEB5 OASIS APIs
```

See **[OASIS Omniverse/ARCHITECTURE.md](../../ARCHITECTURE.md)** for the full design.  
See **[OGLib/README.md](../../OGLib/README.md)** for the shared game integration library.

## Documentation

| Document | Description |
|----------|-------------|
| [WINDOWS_INTEGRATION.md](WINDOWS_INTEGRATION.md) | Full Windows setup, build, STAR API, troubleshooting |
| [CREDITS_AND_LICENSE.md](CREDITS_AND_LICENSE.md) | Credits to UZDoom and license obligations (GPL-3.0) |
| [RELEASE_NOTES.md](RELEASE_NOTES.md) | Version history and release notes |
| [CONTRIBUTING.md](CONTRIBUTING.md) | How to contribute |
| [LICENSE](LICENSE) | License summary and link to GPL-3.0 |
| [FILES_AND_VERSIONS.md](FILES_AND_VERSIONS.md) | Full file list and why there are multiple version files |
| [../ARCHITECTURE.md](../../ARCHITECTURE.md) | Full OASIS Omniverse architecture |
| [../OGLib/README.md](../../OGLib/README.md) | Shared C game integration library |

## Version

Version and build number are set in **odoom_version.txt** (line 1 = version, line 2 = build). The build script regenerates headers and launcher text from this file.

## Cross-game keys

- OQuake **gold_key** and **silver_key** are shared to STAR inventory from ODOOM pickups.
- OQuake **gold_key** and **silver_key** are OQuake-only door keys (they do not unlock ODOOM doors).

See [WINDOWS_INTEGRATION.md](WINDOWS_INTEGRATION.md) for STAR API setup and in-game console commands (`star version`, `star inventory`, etc.).

## Beamed-in face (OASFACE)

When you beam in, the status bar can show a custom face. The game looks for a texture named **OASFACE**. If it’s missing, the normal Doom guy face is used.

**How to add OASFACE:**

- **Ready-made:** Run `python create_odoom_face_pk3.py` from the ODOOM folder (or use the existing `odoom_face.pk3` there). Copy `odoom_face.pk3` next to ODOOM.exe so the beamed-in face appears.
- **PK3 (custom):** Put a 32×32 image as `textures/OASFACE.png` in a zip, rename to `odoom_face.pk3`. See [textures/README.txt](textures/README.txt).
- **WAD:** In SLADE, add a graphic lump named **OASFACE**, save your WAD, then run ODOOM with `-file your.wad`.
