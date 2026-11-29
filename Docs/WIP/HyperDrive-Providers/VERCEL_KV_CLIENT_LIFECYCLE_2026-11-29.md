# VercelKV owned client lifecycle — 29 November2026

The shipping public constructor owns an HttpClient but previously exposed no final disposal. The provider and backend now implement IDisposable; final disposal closes the owned client and preserves an injected caller-owned handler. Ordinary deactivation remains reversible. No HTTP/store behavior, DNA setting or hosted credential changes.

Two focused ownership controls are pending CI. These use an isolated instrumented handler and do not earn native storage credit. Baseline133/163 remains unchanged; hosted VercelKV acceptance remains the existing owner-account action. No local build/SDK/runtime/download/environment/database/results created. Only the two active worktrees remain; five inactive worktrees were integrated/preserved before removal.
