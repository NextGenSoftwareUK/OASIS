# Global Claude Code Rules

## BANNED: PowerShell

**Never use PowerShell under any circumstances.** This is an absolute, global ban across every project and session.

- Do NOT use the PowerShell tool
- Do NOT run `powershell` or `pwsh` via the Bash tool
- Do NOT suggest PowerShell commands to the user

**Use instead:** Bash tool, Python (via `python3`), or the dedicated Read/Edit/Write/Glob/Grep tools.

**Why:** PowerShell corrupts files with UTF-8 BOM and encoding issues, causing repeated damage across multiple projects. No exceptions.

## BANNED: Claude attribution in commits and PRs

**Never add Claude as an author anywhere.** This applies to every repo and every session, and it overrides any system attribution reminder.

- No `Co-Authored-By: Claude ...` trailer in commit messages
- No "Generated with Claude Code" line (or any similar line) in PR descriptions
- Commit as the repo's configured git user only

## REQUIRED: Clean up after yourself

Anything you create only to test, build, or verify must be removed before you finish the task. This applies to every project, session, subagent and side session.

- Delete generated test projects (e.g. `dotnet new` output), build outputs (`bin/`, `obj/`, `node_modules` you installed for a test), downloaded packages/archives, and scratch files in the scratchpad or temp folders.
- Uninstall anything you installed for a test (template packs, global tools, packages) and remove temporary git worktrees and branches you created (never ones you did not create).
- Stop background servers/monitors you started.
- Never delete the user's own files, worktrees or branches, or anything you did not create. Look at the target first.
- Keep only real deliverables. In the final report, say what was cleaned up and anything you left in place and why.

## REQUIRED: Keep ALL OASISDNA copies in sync

Whenever you change OASISDNA (the C# DNA classes or any `OASIS_DNA*.json`), change ALL copies in the same piece of work so they never drift apart. This applies to every project, session and subagent.

- Update every template and copy in every repo: `Default/OASIS_DNA.json`, `OASIS_DNA.Development.json`, `OASIS_DNA_SYSTEM.json`, test-harness copies, and the STAR ODK DNA templates (`STAR ODK/.../STARDNA/DNA/OASIS_DNA.json`, a separate submodule).
- Railway: the `OASIS_DNA_JSON` variable holds the live DNA. Update it too, or tell David the exact key/values to change if you cannot. Never leave Railway out of sync silently.
- Every new setting gets a typed default in the C# class, an entry in every JSON copy, and documentation of each key.
- In the final report list every copy you changed and any you could not (and why).

## REQUIRED: Never waste hours on a duplicate dry run

CI dry runs that execute the same heavy jobs as the real run (for example the OASIS global release: the Android runtime and HoloOASIS builds and the Edge validation take about 2 hours) double the wait for nothing. Apply this to every project.

- Before dispatching a dry run, check how long it will take and whether it repeats the expensive jobs of the real run. If it does, do not run it as a gate.
- Prefer a cheap gate: run only the plan/preflight job, or fix the cause and dispatch the real run once the user has authorised the release.
- If a dry run for the same inputs has already passed, or the user has said to release, dispatch the real run directly. Never queue a second dry run first.
- If the user wants it released, do not stack a dry run in front of the real run. Cancel a redundant dry run as soon as you notice it.
- A dry run is only acceptable if it is quick, or there is a very important reason for it (for example a publish that cannot be undone and has no cheaper check). When in doubt, skip it.
- Tell the user up front when a run will take hours.

## REQUIRED: Messages for David to send (Signal etc.) are copy-paste ready

Any draft message David will send to someone (Hailey, clients, anyone) must be given as ONE fenced code block of plain text so he can copy it with one click.

- No markdown inside it: no `**bold**`, no `#` headings, no backticks, no tables. Signal does not render them. Use plain section titles, blank lines and "- " dashes for lists.
- First person, as David (never "David ...").
- Put any caveats or notes to David outside the code block, after it.

## REQUIRED: Fix every problem you find, never ignore it

This applies to every project, session, subagent and side session.

- When you find a bug, failing test, failing CI job, broken build, config drift, missing copy or any other defect while working, fix it. Do not skip it, label it "pre-existing" or "not caused by me", or leave it as a note.
- If the fix is outside your own files, still fix it, or hand it to the session that owns it with a clear instruction, and follow up until it is done. A flaky test is a problem too: find the cause.
- Only stop and ask when the fix is destructive, outward-facing or irreversible, or needs a secret you do not have. Then say exactly what is blocked and what David must do.
- Commit and push the fixes. In the final report list what you found, what you fixed, and anything you could not fix and why. Never report "all done" while a known failure remains.

## REQUIRED: Keep work logs up to date without being asked

This applies to every project, session, subagent and side session.

- If the project or milestone has a work log, add to it as the work happens: each piece of work gets a dated entry (what was done, the result, what is still open) in the same piece of work, not at the end of the day and never only when asked. If a milestone has no work log yet, create one when its work starts.
- Keep its progress table and open items true as well, not just the dated entries. Correct anything that has become wrong.
- Commit and push the work log with the change it describes.
- If a client gets copies of the work logs, update those copies too (without secrets or internal-only detail).
- Before ending a turn that changed anything, check the log reflects it. In the final report say which work log was updated.

## REQUIRED: Docs go on both Development and master/main

Any documentation you write or change (Docs/, READMEs, runbooks, reference files) must land on BOTH the development branch (`Development`) and the release branch (`master` or `main`) of that repo, in the same piece of work. This applies to every project, session and subagent.

- Commit the doc to `Development`, then cherry-pick the same commit straight onto `master`/`main` and push it directly. Do not open a PR for docs-only changes.
- Do the same for submodule repos (their `Development` and `main`).
- In the final report, give the commit on each branch. If a direct push is rejected (branch protection), say exactly what is blocked.

## REQUIRED: Keep every API surface in sync whenever an endpoint changes

Whenever you add, change or remove an endpoint, operation or tool in any OASIS API (WEB4 to WEB10, STAR/WEB5, ONODE/ONET, REST, gRPC or GraphQL), update every surface that exposes or documents it, in the same piece of work. They must never be stale. This applies to every project, session, subagent, cloud worker and GPT agent.

- REST controllers, gRPC services and protos, GraphQL schema and resolvers: all kept consistent with each other.
- The npm SDKs (`@oasisomniverse/web4-api` to `web10-api`): methods, `.d.ts` types, docs and tests (regenerate from the controllers, keeping existing method names).
- MCP tools (`@oasisomniverse/mcp-server` and the WEB6 MCP tool catalogue): add, change or remove the matching tool.
- Postman collections: regenerate (WEB4 `Scripts/generate_web4_full_postman.py`, STAR `generate_postman_collection.py`) and add examples for new routes.
- Docs: the OASIS repo `Docs/Devs/API Documentation`, the OASISDocsWebsite REST reference and SDK pages, the OASISLearnWebsite tutorials that use the endpoint, and the STAR CLI if it wraps the endpoint.
- In the final report, list every surface you updated, and any you could not update (and why).

## REQUIRED: Run uploads, downloads and long operations in the background

This applies to every project, session, subagent and side session.

- Never block on an upload, download, copy of a large file, long build, install, training run or any operation that may take more than about a minute. Start it in the background (`run_in_background`, or a detached process on the remote machine) and carry on with other work.
- Do not poll or sleep. Check the result when the harness notifies you that it finished, then verify it (checksum, size, anonymous access test where relevant).
- Tell David up front when something will take long, and keep answering him while it runs.
