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

### Building a campaign level

After installing both files, run `python -B Code/check_echo_map.py --mod PATH_TO_GAME/echoes` before launch. This checks the loose files maps/echo_walk.bsp and progs.dat together. It rejects the minimal compiler fixture and missing spawn handlers. It cannot confirm which files a running engine loads from packages or whether the native extension is enabled.

For a small test map without an editor, build the Echo mod as described below, then run `python -B Code/build_echo_walk.py PATH_TO_ERICW_TOOLS PATH_TO_GAME/echoes` from the OQuake directory. Use a trusted directory containing qbsp, vis and light. Tested with ericw-tools 2.0.0-alpha11. The script generates a corridor and indexed textures, compiles the level, checks both relay chains and writes only a new maps/echo_walk.bsp. It refuses to replace a previous build.

Launch the patched engine with `-game echoes +map echo_walk` in single player using a development avatar. This level uses real campaign key requests. Use a test account with the appropriate keys or saved milestones. Walk into the striped wall button on the left before the first door, step back until the button resets, then touch it again after confirmation. Repeat with the two-stripe button at the second door. The far end displays “Both Echo gates opened!” Verify the two milestones on the same avatar in Our World. No keys are placed in the corridor. The BSP alone does not supply the relay mod, engine or base game data.

After compiling the level, run `python -B Code/check_echo_map.py PATH_TO_LEVEL.bsp` from the OQuake folder. For a split campaign add `--require silver` or `--require gold`. The check reads the BSP29 entity lump and checks each button, relay and door for broken links, competing triggers and incompatible flags. Run `python -B Code/test_echo_map.py` for synthetic wiring tests. Neither test verifies geometry, engine bindings, physical reachability or live key spending. Test those in the running game.

Run `python -B Code/check_echo_gates.py PATH_TO_FTEQCC` from the OQuake folder for a compiler smoke test. This fixture supplies only the fields and functions used by the relays. FTEQCC may report Q208 because the fixture deliberately omits the full engine system definitions. Never deploy this fixture. The test checks the named builtin against the function layout required by OQUAKE's Quake/pr_ext.c and verifies that existing mod files are protected.

Use a trusted, self-contained QuakeC source directory with a conventional progs.src and a compiler that accepts a named #0 extension and reads progs.src from its working directory. From the OQuake folder run

```text
python Code/build_echo_gates.py PATH_TO/progs.src PATH_TO_COMPILER PATH_TO_GAME/echoes
```

This builds in a temporary directory, checks the version 6 function table for both relay classes, the handler and the door extension, and writes a new echoes/progs.dat. It refuses to overwrite existing game data. The engine build scripts stage the relay source when the optional QuakeC checkout exists. They do not install a mod into the base game.

In TrenchBroom load OASIS_OQuake.fgd. For each door connect a repeatable player button to an oasis_silver_gate or oasis_gold_gate point entity by its unique targetname. Set the relay target to a named, initially closed func_door with wait -1, no local key flags and no other opening triggers. Use distinct target names for the two doors. Allow the player to reach the button again while the door is shut. The relay deliberately ignores multiplayer and dead or non-player activators because the native inventory belongs to the local account.

Launch the patched engine with `-game echoes +map YOUR_MAP`. Press the button once, wait for acceptance and press it again. Confirm only the connected door opens and that pressing again spends nothing. Test gold before silver, then silver followed by gold. Ordinary local doors continue to use their existing logic. A successful function-table check alone cannot prove the map wiring or live receipt.

Call the door builtin from the door entity's own QuakeC function, with the door as `self`. A world entity cannot spend a key. Use the same door again after the confirmation message. A different door with the same target name, including an empty name, must stay locked. The entity identifier is local to the game. Only the item name and the silver or gold context go to the service.

From this directory, run `python verify_oquake_door.py PATH_TO_OASIS HEAD` with a trusted checkout. On Windows append the path to the LLVM bin directory containing clang.exe and ld.lld.exe. On Linux install a C compiler named cc. The check compiles the committed builtin, handler and reply callback with simulated engine and inventory functions. It does not need game assets or an account.

In a playable level, check two doors with identical or empty names. Activate one, wait for confirmation, and try the other before returning to the first. Only the first may open. Check the campaign milestone and the single inventory spend with the same development avatar in Our World. Repeat with an ordinary local key to check the stock path.
### Restoring an Echo door

Build the two relays together with the updated native bridge and OGEngineClient. They request `oasis_echo_silver` and `oasis_echo_gold` through the existing worker. The first interaction checks the signed-in avatar's story. A saved door milestone can restore that gate after a disconnect without another inventory write. Otherwise the worker requires the corresponding live bag flag and checks the exact item name and source in WEB4 before spending one key. Gold requires silver first. Use the same button again after approval. Ordinary key requests do not accept an Echo approval.
