# vkQuake OQuake integration

Files here let you build **OQuake**: vkQuake with OASIS STAR API so cross-game keys (OQuake ↔ ODOOM) work.

| File | Purpose |
|------|--------|
| **pr_ext_oquake.c** | PF_ wrappers for `ex_OQuake_OnKeyPickup` and `ex_OQuake_CheckDoorAccess`. Add to vkQuake's Quake target. |
| **VKQUAKE_OQUAKE_INTEGRATION.md** | Step-by-step: copy files, edit host.c and pr_ext.c, add sources and link star_api. |
| **apply_oquake_to_vkquake.ps1** | Copies OQuake Code + STAR files into a vkQuake `Quake/` folder. Run from OQuake root or with `-VkQuakeSrc`. |

**Quick start**

1. Run `apply_oquake_to_vkquake.ps1` to copy files into your vkQuake tree.
2. Follow **VKQUAKE_OQUAKE_INTEGRATION.md** to patch host.c, pr_ext.c, and the build.
3. Build vkQuake and put `ogengine.dll` next to the exe.

**BUILD_OQUAKE.bat** (in the parent folder) runs the apply script and builds vkQuake. The script does **everything automatically** (like ODOOM): patches **host.c**, **pr_ext.c**, **sbar.c**, **gl_screen.c**, and the Visual Studio project (OQuake sources + ogengine.lib). No manual edits are required; see VKQUAKE_OQUAKE_INTEGRATION.md.


## Cross-game door checks

Call the door builtin from the door entity's own QuakeC function, with the door as `self`. A world entity cannot spend a key. Use the same door again after the confirmation message. A different door with the same target name, including an empty name, must stay locked. The entity identifier is local to the game. Only the item name and the silver or gold context go to the service.

From this directory, run `python verify_oquake_door.py PATH_TO_OASIS HEAD` with a trusted checkout. On Windows append the path to the LLVM bin directory containing clang.exe and ld.lld.exe. On Linux install a C compiler named cc. The check compiles the committed builtin, handler and reply callback with simulated engine and inventory functions. It does not need game assets or an account.

In a playable level, check two doors with identical or empty names. Activate one, wait for confirmation, and try the other before returning to the first. Only the first may open. Check the campaign milestone and the single inventory spend with the same development avatar in Our World. Repeat with an ordinary local key to check the stock path.
