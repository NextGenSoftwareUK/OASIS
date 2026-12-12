# VercelKV owned client lifecycle — 29 November2026

The shipping public constructor owns an HttpClient but previously exposed no final disposal. The provider and backend now implement IDisposable; final disposal closes the owned client and preserves an injected caller-owned handler. Ordinary deactivation remains reversible. No HTTP/store behavior, DNA setting or hosted credential changes.

CI46245994866/job141293160033 on5c6570c4 passes2/2ownership controls,0failed/0skipped,63ms; source builds against the recorded paired dependencies. Root/submodule ignored-output cleanup and uploaded receipt removal pass. First46245379939 compiled the shipping change but failed the new test's namespace/type binding; that test error is corrected. No hosted/native backend call or provider credit;133/163unchanged. Hosted VercelKV acceptance remains the existing account action.

Artifact15303064857 is1435bytes, GitHub metadata digest23e1730c24514037b1b4e0e0a28559ba8b43de5264a9dc4eb478db2ff064d102. Its redirected archive could not be retrieved during intermittent TLS failures; do not call that archive independently hash-verified. Acceptance counts above are verified from the actual successful job log and cleanup steps. No ZIP was saved locally.

Only two active worktrees remain, five inactive worktrees removed after integration/preservation. Latest disk check32.18GiBfree. No local Vercel build/SDK/runtime/environment/database/results created. A separate OPORTAL metadata UI check used two small temporary source/check files and removed the exact directory immediately in finally; absence verified. No shared Atlas/protected535/543/DNA/worker change or new owner action.

Later transport recovery: artifact15303064857was independently read entirely in RAM and its1435bytes/SHA25623e1730c24514037b1b4e0e0a28559ba8b43de5264a9dc4eb478db2ff064d102matches GitHub metadata. Actual TRX counters2executed/2passed/0failed/0skipped. No ZIP/extraction retained and no control rerun. The earlier transport failure above is historical, not the current artifact-verification state.
