# Ranked host export

Include `ranked_host.h` only in a trusted dedicated server translation unit. The API accepts a finished round from authoritative host state. Never expose the private folder or scoring API to a game client. The existing local monster name callbacks and entity removal notifications cannot establish who killed a particular spawn.

1. At match start, freeze an authenticated seat per player. Use the verified clan GUID or the zero GUID. Use zero for free-for-all teams. Keep the original seat index after a disconnect.
2. Allocate a life GUID on each spawn. On confirmed death, record that life, the killer seat or −1 for environment, and either a player victim seat or −1 with the monster class name. Use UTC milliseconds, including for start and end. The end is exclusive.
3. Supply a fresh match GUID and set the game enum. Pass the immutable round to `ow_queue_round(private_directory, &round)` on a server worker after the round ends. Keep arrays and strings alive until it returns. Do not use on a render or simulation tick.
4. A return of one means queued. Keep the original record until WEB4 produces a saved receipt. A zero may indicate an existing file, a bad record or a write failure. Check for the original receipt before retrying. A stale .tmp file requires operator inspection after a crash.

The WEB4 worker reads the same private folder via OASIS_RANKED_ROUNDS. Use a filesystem with exclusive creation and atomic same-directory publication. On Unix the directory needs hard-link support.

## Interoperability check

Compile round_check.c as C11 and as C++17. Run each with its own empty temporary directory. The executable checks replay rejection, invalid seats and overwrite protection. Each run emits two fixtures. Run RoundInterop.cs as a console entry point in a test assembly named NextGenSoftware.OASIS.API.Core.UnitTests with a reference to the matching .NET 10 Core build and the directory as its argument. It consumes both fixtures with the WEB4 worker and checks exact scoring and millisecond timestamps. Its storage callback is a stub. Never put fixtures in a live worker folder.

## Rift campaign receipts

Use the same private directory for story events. From an authenticated server seat call ow_queue_rift with a new event GUID, the verified avatar and UTC millisecond times. Emit OW_CELL_DEFENDED only after 120 uninterrupted seconds of successful defence in OQUAKE. Restart the timer if the player loses the encounter. Emit OW_POWERED when the cell is installed, OW_ESCAPED after crossing the gate, and OW_BLUE_DOOR upon reaching the locked door in ODOOM. For instantaneous events use the same start and end. Keep server clocks synchronized. Never infer these actions from the gold door, the phone HUD or a client timer.

WEB4 checks the story entitlement and both door receipts. The worker saves each step on the avatar's CrossTimeStory settings using a conditional write. Retry using the original event ID. A missing preceding event stays pending. A repeated completed step with a different ID is archived as .duplicate. Invalid records are archived as .invalid. Inspect long-pending files for missing earlier events. Both APIs return the latest contiguous riftCheckpoint to an eligible avatar on a Story read.

The native check emits six .rift files in addition to the two .round files. The interop runner checks event order, minimum duration and replay handling with an in-memory book. Production server map callbacks must still supply authenticated events.

## Campaign interactions

Each authenticated seat owns a zero-initialized `ow_trigger_use`. Bind the following interactions only to their authored server entities. Use a confirmed story read or a saved worker receipt for the previous step. A player entering the map with an existing receipt can resume from that step.

| Server event | Trigger | Requires | After successful finish |
| --- | --- | --- | --- |
| OQUAKE player fits the cell | OW_FIT_CELL | CellDefended | Power the portal |
| OQUAKE player crosses the active portal | OW_CROSS_PORTAL | Powered | Offer the ODOOM handoff |
| ODOOM player reaches the lab lock | OW_REACH_LAB | Escaped | Show Second Signal on the phone |
| ODOOM player activates the generator | OW_START_GENERATOR | BlueOpened | Play the chapter ending |

Call `ow_trigger_begin` on the simulation thread with a new event UUID, UTC milliseconds, a living player and a confirmed interaction. Reject replays. Copy the accepted request to the worker. Call `ow_trigger_check` with submit 1 once, then 0 when polling. Pass the original copy and result to `ow_trigger_finish` on the simulation thread. Apply the effect only on a return of 1. Use fresh nonzero map and connection generations. Clear the seat on disconnect and map unload. On timeout check authoritative story state before retrying. The separate blue switch and defence handlers remain required.

The interoperability fixture exercises all four interactions against the worker and reads the resulting archives. The fixture does not install entities or authenticate real game sessions.

## Delta Labs

Zero-initialize one `ow_delta_use` per seat. Call `ow_delta_begin` only at the authored campaign switch on a live player's explicit use. Give every map load and every connection a fresh nonzero generation number, including reconnects by the same player. Supply a new event UUID for each attempt. A second press while pending is ignored.

Send a copy to the worker. Call `ow_delta_check` with submit set to 1 once, then 0 on subsequent polls. Return the unchanged copy and result to the simulation thread. Only a return of 1 from `ow_delta_finish` with the current authenticated avatar and current generations allows the door to move. Clear pending state when unloading or disconnecting. A wait is inconclusive, including during storage failures. On timeout, reconcile with authenticated story state before another attempt. A denied response clears the request. If the card was missing, restore it to the bag and use the door again.

Retain the original event, including copies of both UUID strings and the exact timestamps, on the dedicated host. Poll `ow_rift_saved(private_directory, &event, authenticated_avatar)` on the worker. It compares the entire worker archive to the original event. A missing file, another avatar, a different action or a time mismatch keeps the lock closed. Recheck the current seat and map instance on the game thread before applying a successful response. Discard the pending interaction on disconnect or map change. The directory must be private to the trusted worker and host.

For each native build, run `round_check <empty-directory>`, then run RoundInterop against that directory, then run `round_check <same-directory> --receipts`. The last step reads the actual worker archive and checks both the successful unlock and rejection cases.

At the designated campaign lock in ODOOM, OW_BLUE_DOOR means the player has found the locked door. It does not consume anything. On a later explicit use, submit OW_BLUE_OPENED with a new event ID. Wait for the saved receipt for that event, or an authenticated story read for this avatar showing BlueOpened or Displaced, before letting the player through. Never treat a file being queued, a duplicate archive or an ordinary blue lock as success. Use server time after the relay reply. A missing or transferred card cannot open the door. Reserve the Blue Access Card for this interaction. Do not invoke the normal keycard use path.

After the generator pulls the player through, emit OW_DISPLACED. This is a separate event and the only Chapter 1 ending. Campaign server callbacks must originate from the actual map actions. The fixture only verifies the protocol. It cannot stand in for a map, an authenticated seat or an authoritative game session.

## Continuous defence

Start ow_defence_begin on the host when the authenticated player lifts the cell after the gold lock. Each frame call ow_defence_tick with the current authenticated avatar, server UTC milliseconds, monotonic simulation milliseconds, life state, presence in the defence zone and cell integrity. Freeze simulation time while paused. Pass a null seat on disconnect and invalidate the instance on level changes. A gap over one simulated second cancels the attempt. A failed attempt requires a new pickup.

Show the positive remaining milliseconds on the HUD. On the single zero result, copy the completed structure to the host worker and call ow_publish_defence there. Retain the copy until the receipt is confirmed. The native checks include a pause, disconnection, seat change, skipped ticks, death, leaving the zone, a destroyed cell and a full successful run.

## Link an OQUAKE player to a ranked host

The dedicated OQUAKE server and WEB4 must share the same private, local OASIS_RANKED_ROUNDS directory. Grant access only to those services. Use a trusted private network or encrypted session transport. The original game console protocol does not protect seat codes from interception. Keep codes off streams, screenshots, chat and public logs. Without this directory the feature stays off.

1. Connect to the dedicated host. Type **cmd owlink** in the game console after spawning. Only that connection receives the code. It expires two minutes after issue.
2. In Our World open **My Pets → Arena → Rescue Cup → Sprints → Link Game**. Enter the code from your own screen. The link is available only to avatars eligible for the Rift story.
3. Wait for confirmation in the OQUAKE console. A phone acknowledgement alone means the claim was submitted. If it expires, request a fresh code. Disconnect to unlink.

The phone sends only a code to WEB4 POST /api/places/ranked-seat through OGEngineWorldClient. The API uses its authenticated avatar, checks the server challenge, and atomically publishes a single claim. A retry for the same avatar succeeds while pending. Other claims fail. The host removes both files on acceptance or disconnect. WEB4 clears abandoned files after five minutes.

Only the host may read client_t.oasis_seat.avatar. An empty value means unpaired. Do not copy this field into network messages or logs. Freeze linked seats when the round begins and reject duplicate avatars. Pairing alone grants no points, clan membership or campaign progress. The OQUAKE round hook below is separate from story events and ODOOM scoring.

For an isolated test, build OQUAKE test_ranked_seat.c with bcrypt on Windows. Run it with an empty temporary directory, wait for the first output line, then run RoundInterop with the same directory and --seat. Pass a lowercase y to the native process after the .NET checks succeed. Confirm both processes return zero and no seat files remain. Never use a live host folder for testing.

## OQUAKE ranked scoring

Set OASIS_RANKED_OQUAKE=1 on a trusted dedicated instance with OASIS_RANKED_ROUNDS configured. Use an operator-reviewed server game module whose Killed function receives victim and attacker entities and whose player spawn uses PutClientInServer. A different module needs a compatible authoritative hook. The client cannot submit scores. Pair each player before starting.

The host captures confirmed player and monster deaths, rejects repeated callbacks for the same life, and seals the participating roster. A level transition, linked disconnect, roster change, team change or shutdown closes the scoreboard. Results reach WEB4 after closure. A failed publication stays in memory for another attempt while the server is running. An abrupt process exit can lose an unfinished round. Our World reads the projected weekly scores from WEB5. Only players who joined the Cup with a verified clan before their credit can earn clan scores. Both sides of a clan frag need a known clan at that time.

The OQUAKE fork includes the same ranked_host.h as this folder. Keep both copies aligned. To exercise the server handler with simulated entity state and the real adjudicator, run python test_ranked_events.py <RoundInterop.dll> cc from the fork. Windows can use zig cc instead of cc. A live acceptance run still needs a paired dedicated match, persistent worker storage and the deployed sprint board.

## The Last Conduit (Chapter 1, scene 06)

Use a separate trusted OQUAKE server with one seat. Configure OASIS_RIFT_MAP=ow_relay and the same private OASIS_RANKED_ROUNDS directory as the WEB4 worker. Leave ranked scoring off. Use -dedicated 1 +deathmatch 0 +map ow_relay. Never grant clients access to the spool or server console.

From an empty working directory run python /path/to/make_relay.py source.wad wall trim glow trigger end_room with your own local WAD name, its four texture names and a real installed next map. Compile ow_relay.map with your BSP, visibility and lighting tools and install maps/ow_relay.bsp on the server and client. The generator provides geometry and entity placements only. Use a compatible game module supporting trigger_multiple, trap_spikeshooter and trigger_changelevel.

After the gold door receipt, link again via cmd owlink and the phone. Stay on the raised central platform for two minutes. Use the two low walls to shelter from spikes. Walk east to the glowing socket on the south wall, then through the arch on the east wall. A failed hold resets only that attempt. Wait for confirmation after each step. If saving times out, reconnect and relink to recover the last confirmed stage. Replaying an already confirmed exit can change maps without a second reward.

The trigger names ow_relay_cell, ow_relay_socket and ow_relay_exit are reserved. The host suppresses normal touch actions until authorised. OQUAKE2 pairing adds a single digit after the 36-byte avatar ID. Zero means no confirmed gold receipt, 1 starts defence, 2 permits socket use, 3 permits escape and 4 unlocks the exit. The worker independently verifies ordering. Legacy OQUAKE requests retain the UUID-only reply.

For a local integration check compile test_relay.c against SDL2 and bcrypt on Windows. Launch it with the two environment variables above using a fresh empty temporary spool, then immediately run RoundInterop with that directory and --relay. Both processes must succeed. This simulates the engine clock and storage while exercising the actual native triggers and worker importer. A live map playthrough and durable account readback remain separate checks.

## Supervised Delta Labs development host

ODOOM has no equivalent dedicated simulation in the current integration. The optional Delta station is a special locked-down, operator-run solo process on the trusted host. Never enable it in a distributed build. See DELTA.md in ODOOM. Only approved local data and game input are allowed. Keep console access, mods, recordings, saves and storage away from players. Restart between players. Do not use network shares. Small local file checks happen synchronously on deliberate use and during pending confirmation. Remote play is outside this adapter.

An ODOOM1 challenge requires an explicit ODOOM game field on POST /places/ranked-seat and a confirmed escape. The reply appends 4 for escape, 5 for blue door reached, 6 for blue door open and 7 for displacement. The legacy Quake protocol still caps progress at 4. Use the door to send the signal. The station automatically checks for the exact saved result twice per second while the game is running. Polling cannot initiate another action. The station accepts only one pending event at a time. The phone never supplies a stage or event.

For isolated integration testing compile test_delta.c with bcrypt on Windows. Start it with a fresh temporary directory as its only argument and immediately run RoundInterop with the same folder and --lab. Both must exit successfully. The test uses a simulated reply and in-memory campaign history. It covers an early denial, retry after reply, generator confirmation and expiry. It does not verify a persistent inventory spend or a live playthrough.

## Supervised ODOOM sprint

Use the private Delta host build and spool on a locked operator station with cheats, mods, console access and save loading unavailable to players. Set OASIS_RANKED_ODOOM_MAP to one exact solo map name other than OWDELTA. Leave it unset for practice. Start a fresh level per player. The operator must keep the player at the start until linked.

Open Sprints → Link Game → ODOOM on an eligible phone and enter the station code within two minutes. The station starts a minute on confirmation. Only direct player monster kills count, once per spawn, up to 4,096. Stay on the map until submission. Leaving early cancels the run. The worker records the result separately from the story. This requires supervision and is unsuitable for public client distribution.

Run both station tests with `python check_station.py path/to/NextGenSoftware.OASIS.API.Core.UnitTests.dll --cc zig cc` using the RoundInterop build described above. Each test has a disposable spool. The sprint test checks wrong-game denial, duplicate spawns, invalid species and the one-minute cutoff.

## One World crystal delivery

Use crystal_host.h only from a trusted dedicated server. The game must authorize the craft, debit inventory and record a durable outgoing delivery in one transaction. Use one writer and one unique record per gate. Pass the private OASIS_RANKED_ROUNDS directory, lowercase dashed gate and guide UUIDs, and the server-authenticated guide identity to ow_send_crystal. Never mount the directory on a player device.

Keep RETRY and QUEUED records for another check. Mark DELIVERED complete. Hold REVIEW for reconciliation without automatically refunding or debiting again. The helper handles transport only. Connecting the game inventory is still required.

For an isolated test, compile with `cc test_crystal.c -o test_crystal` and run these against a fresh empty directory with the Core interop harness.

    test_crystal <directory> queue
    RoundInterop <directory> --crystal
    test_crystal <directory> saved

## Park reinforcements

A trusted One World host calls ow_send_beam from beam_host.h after committing the inventory debit, gate, support kind, landing point and unique dispatch UUID together. Use one publisher per dispatch. Keep the same ID across retries. Follow the crystal receipt states above. The private directory must be shared with the receiving worker. Never grant player clients access.

East and North are signed whole metres from the tower centre. Check the approved park boundary on the host. The receiver verifies the guide, recovered gate, park and active tower radius. Supported kinds are Dino, Shield, Armor, Supplies, Guide, Weapon, Ammo PowerUp, AtlanteanCore and SurgeCrystal. Dino, Guide and PowerUp are shared once per tower. Each new Weapon, Shield, Armor, Ammo or Supplies dispatch delivers a separate parcel to the recovered gate keeper. The authenticated keeper reads pickupToken and pickupKind from the park board, then sends CollectParcel with the token as operationId, the tower sessionId and a recent visitId for that park. Repeat the same token after a lost reply. Never substitute a fresh ID. The inventory ledger records the credit before the private park receipt closes. An invalid dispatch needs reconciliation before issuing a new one.

Compile test_beam.c, then run test_beam <empty-directory> queue, RoundInterop <directory> --beam and test_beam <directory> saved. This checks delivery at the level-one edge. The official game server still needs the forge and inventory connection.

An AtlanteanCore or SurgeCrystal arrives uninstalled. Read coreSocket and surgeSocket on the verified park board. Use InstallCore or InstallSurge with the latest revision, unique operation and current visit. The permanent core adds two to beam strength in future Titan rescues. A surge adds four for one encounter that reaches its first ready beam. The park records the winning match before applying the bonus. Replaying its dispatch never rearms a spent surge. A new dispatch can replace a spent surge. Each socket holds at most one delivery.

The native integration test accepts an optional third argument of SurgeCrystal, AtlanteanCore, Ammo or Dino for all three commands. Use a separate empty directory per kind.

The host envelope permits offsets within 490 metres for a level 10 ley-line tower with ten Radius ranks and five active neighbours. Each neighbour adds 5% of purchased reach up to 25%. Round the total extra metres up at half a metre before applying the ley multiplier. Without links the maximum is 220 metres or 440 on a ley line. This is only a transport limit. Check the actual tower radius and park boundary for each landing. A level 1 tower starts at 30 metres. Each activated level and each Radius rank add another 10 metres. Aura and other specialisations do not extend reach.
