# Ranked host export

Include `ranked_host.h` only in a trusted dedicated server translation unit. The API accepts a finished round from authoritative host state. Never expose the private folder or scoring API to a game client. The existing local monster name callbacks and entity removal notifications cannot establish who killed a particular spawn.

1. At match start, freeze an authenticated seat per player. Use the verified clan GUID or the zero GUID. Use zero for free-for-all teams. Keep the original seat index after a disconnect.
2. Allocate a life GUID on each spawn. On confirmed death, record that life, the killer seat or −1 for environment, and either a player victim seat or −1 with the monster class name. Use UTC milliseconds, including for start and end. The end is exclusive.
3. Supply a fresh match GUID and set the game enum. Pass the immutable round to `ow_queue_round(private_directory, &round)` on a server worker after the round ends. Keep arrays and strings alive until it returns. Do not use on a render or simulation tick.
4. A return of one means queued. Keep the original record until WEB4 produces a saved receipt. A zero may indicate an existing file, a bad record or a write failure. Check for the original receipt before retrying. A stale .tmp file requires operator inspection after a crash.

The WEB4 worker reads the same private folder via OASIS_RANKED_ROUNDS. Use a filesystem with exclusive creation and atomic same-directory publication. On Unix the directory needs hard-link support.

## Interoperability check

Compile round_check.c as C11 and as C++17. Run each with its own empty temporary directory. The executable checks replay rejection, invalid seats and overwrite protection. Each run emits two fixtures. Run RoundInterop.cs as a console entry point in a test assembly named NextGenSoftware.OASIS.API.Core.UnitTests with a reference to the matching .NET 10 Core build and the directory as its argument. It consumes both fixtures with the WEB4 worker and checks exact scoring and millisecond timestamps. Its storage callback is a stub. Never put fixtures in a live worker folder.
