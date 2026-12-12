# STAR CLI session handoff

Start here when an AI or developer session on the STAR CLI loses its context. It gives the file map, the build and test commands, and where to find what is done and what is next. Resume from files in git, not from chat history.

## Where things stand

- What is done and what is next: the dated work logs and handovers in `Docs/WIP/Handovers/` and `Docs/WIP/`, plus `git log` on your task branch.
- Repo rules (branches, pushes, root-cause policy): `AGENTS.md` at the repo root.
- Owner actions waiting on David: `Docs/WIP/Release and Status/ACTIONS-FOR-DAVID.md`.

## File map

`STAR ODK` is a git submodule. Initialise it first:

```bash
git submodule update --init "STAR ODK" "OASIS Architecture/NextGenSoftware.OASIS.API.Core" "ONODE/NextGenSoftware.OASIS.API.ONODE.Core" "HoloNET-ORM"
```

| Area | File |
|---|---|
| Command router (very large) | `STAR ODK/NextGenSoftware.OASIS.STAR.CLI/Program.cs` |
| Global flags (`--non-interactive`, `--json`, ...) | `STAR ODK/NextGenSoftware.OASIS.STAR.CLI/StarCliInvocation.cs` |
| JSON output and errors | `STAR ODK/NextGenSoftware.OASIS.STAR.CLI/StarCliShellOutput.cs` |
| Argument checks before sub-command predicates | `STAR ODK/NextGenSoftware.OASIS.STAR.CLI/StarCliStarnetNonInteractiveGuard.cs` |
| Generic scripted create (argv to `CustomCreateParams`) | `STAR ODK/NextGenSoftware.OASIS.STAR.CLI.Lib/StarnetUiScriptedCreateCli.cs` |
| Non-interactive create keys | `STAR ODK/NextGenSoftware.OASIS.STAR.CLI.Lib/StarCliNonInteractiveCreateKeys.cs` |
| Wizards and confirmations (`CreateAsync`, `GetConfirmation`) | `STAR ODK/NextGenSoftware.OASIS.STAR.CLI.Lib/STARNETUIBase.cs` |
| Shared prompts (`NonInteractive`, `AssumeYes`) | `../NextGenSoftware-Libraries/NextGenSoftware.CLI.Engine/CLIEngine.cs` (sibling repo) |

Prefer extending the generic scripted-create path over adding per-holon branches to `Program.cs`.

## Build and test

In Git Bash, write MSBuild switches with a dash (`-m:2`), because `/m:2` is rewritten into a path.

```bash
dotnet build "STAR ODK/NextGenSoftware.OASIS.STAR.CLI/NextGenSoftware.OASIS.STAR.CLI.csproj" -m:2 -nr:false -p:UseSharedCompilation=false
dotnet test "STAR ODK/NextGenSoftware.OASIS.STAR.CLI.UnitTests" -m:2 -nr:false -p:UseSharedCompilation=false
dotnet test "STAR ODK/NextGenSoftware.OASIS.STAR.CLI.Lib.UnitTests" -m:2 -nr:false -p:UseSharedCompilation=false
```

## Related guides

- [STAR CLI non-interactive mode](STAR_CLI_NonInteractive.md)
- [STAR CLI comprehensive guide](STAR_CLI_Comprehensive_Guide.md)
- [Root cause, no fallbacks](AGENT_Root_Cause_No_Fallbacks.md)
- [Long-running agent work](AGENT_Long_Running_Work_Guide.md)
