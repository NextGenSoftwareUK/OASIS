# WEB4 SDK Git prerequisite fix — 29 November 2026 UTC

The official .NET SDK image already supplies Git. WEB4 unnecessarily fetched Ubuntu package indexes and requested Git again before its pinned public dependency clones. A public repository transport timeout therefore blocked a prerequisite that was already satisfied.

The exact successful image run46240293486/job141275348125 used SDK digest `sha256:8c6edfb26c85153f236d26efebd9ad349aec403583f343f201ee67838b23658d`, fetched Ubuntu indexes without cache, then reported Git already current and **0 newly installed packages**. Failed run46244111849/job141287261378 used that same SDK digest and unchanged Docker instructions; its Ubuntu HTTPS waits expired before clone/compile. Diagnostic46245989471 established normal descriptor/process limits and successful verified TCP/TLS probes; its APT downloads timed out. The error text alone does not establish resource exhaustion or an application regression.

The SDK stage now requires `git --version` before the unchanged manifest-pinned clones. If a future SDK violates the bundled-Git contract, the build fails directly. Only this redundant SDK apt update/install/cleanup is removed. Required runtime package stages remain byte-identical and strict; no retry, mirror switch, protocol downgrade, disabled verification or fallback is introduced. This fixes the unnecessary dependency edge; it does not claim that Ubuntu's observed transport problem is repaired.

Native feature sources and Core23f3 remain unchanged. Retained jobs3/ordinary-bundle8/19/guard3/portable evidence preserves its original exact source scope. The new source still requires a fresh complete image and exact package gate before Development acceptance. Main153/168 and open parity rows remain unchanged; private TPC work is excluded.

Compact selected log and primary-source evidence is adjacent in `GPT_WEB4_SDK_GIT_BOOTSTRAP_EVIDENCE_2026-11-29.json`. No local runtime, build, database or archive was created.
