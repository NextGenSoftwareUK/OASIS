# WEB6 sandbox end-to-end work log

Owner Nova (GPT). Initial inventory recorded 14 December 2026. Overall progress **0/59**.

Scope is the canonical Web6Site sandbox against dev WEB6 and dev WEB4. An item earns completion after its applicable browser journey passes on desktop and mobile in CI. For writes, the test must independently read back the result and clean up run-created data. The two outbound links require destination verification without running tests against production APIs.

## Inventory

| Screen | Check | Done/total | Evidence |
| --- | --- | --- | --- |
| Header | Sign in and obtain WEB4 session | 0/1 | Pending |
| Header | Wait bar, elapsed time and Retry | 0/1 | Pending |
| Agent Chat | Open and load model and agent selectors | 0/1 | Pending |
| Agent Chat | Stream Send | 0/1 | Pending |
| Agent Chat | New conversation | 0/1 | Pending |
| Agent Chat | Thumbs up | 0/1 | Pending |
| Agent Chat | Thumbs down | 0/1 | Pending |
| Agent Chat | Memory toggle | 0/1 | Pending |
| Agent Chat | Code sandbox toggle | 0/1 | Pending |
| Agent Chat | Model and agent selection | 0/1 | Pending |
| Agent Chat | Remote MCP input | 0/1 | Pending |
| Channels | Open tab | 0/1 | Pending |
| Channels | Create grant | 0/1 | Pending |
| Channels | Generate link code | 0/1 | Pending |
| Channels | My linked chats | 0/1 | Pending |
| Channels | Channel selection | 0/1 | Pending |
| Schedules | Open tab | 0/1 | Pending |
| Schedules | Create schedule grant | 0/1 | Pending |
| Schedules | Create schedule | 0/1 | Pending |
| Schedules | My schedules | 0/1 | Pending |
| vs Router and Hermes | Open tab and verify comparison claims | 0/1 | Pending |
| Platform | Open tab | 0/1 | Pending |
| Platform | Run Readiness Check and verify all five endpoint results | 0/1 | Pending |
| BRAID | Open tab | 0/1 | Pending |
| BRAID | Fetch Graph | 0/1 | Pending |
| BRAID | Solve with BRAID | 0/1 | Pending |
| BRAID | Task type selection | 0/1 | Pending |
| FAHRN + OpenServ | Open tab | 0/1 | Pending |
| FAHRN + OpenServ | Load OpenServ Catalog | 0/1 | Pending |
| FAHRN + OpenServ | List Agents | 0/1 | Pending |
| FAHRN + OpenServ | Estimate Cost | 0/1 | Pending |
| FAHRN + OpenServ | Solve Now | 0/1 | Pending |
| FAHRN + OpenServ | Mode and task type selection | 0/1 | Pending |
| Memory Hierarchy | Open tab | 0/1 | Pending |
| Memory Hierarchy | Load Earth Holon | 0/1 | Pending |
| Memory Hierarchy | Create User Holon | 0/1 | Pending |
| Memory Hierarchy | Write Memory | 0/1 | Pending |
| Memory Hierarchy | Semantic Search | 0/1 | Pending |
| Memory Hierarchy | Propagate Up | 0/1 | Pending |
| Memory Hierarchy | Retention selection | 0/1 | Pending |
| Cost Comparison | Open tab | 0/1 | Pending |
| Cost Comparison | Calculate | 0/1 | Pending |
| npm Usage | Open tab | 0/1 | Pending |
| npm Usage | Install published package | 0/1 | Pending |
| npm Usage | Run SDK setup example | 0/1 | Pending |
| npm Usage | Run FAHRN example | 0/1 | Pending |
| npm Usage | Run OpenServ fetch example | 0/1 | Pending |
| npm Usage | Run streaming fetch example | 0/1 | Pending |
| Cross-cutting | WEB6 home link | 0/1 | Pending |
| Cross-cutting | Create one free link | 0/1 | Pending |
| Cross-cutting | Anonymous state | 0/1 | Pending |
| Cross-cutting | Signed-in state | 0/1 | Pending |
| Cross-cutting | Mobile layout and navigation | 0/1 | Pending |
| Cross-cutting | API unavailable | 0/1 | Pending |
| Cross-cutting | 401 | 0/1 | Pending |
| Cross-cutting | Allowance unavailable / 402 | 0/1 | Pending |
| Cross-cutting | 429 | 0/1 | Pending |
| Cross-cutting | Timeout | 0/1 | Pending |
| Cross-cutting | Parse both page scripts | 0/1 | Pending |

## Defects

| ID | Screen | Action | Symptom | Root cause | Fix | Test | State |
| --- | --- | --- | --- | --- | --- | --- | --- |
| T10-001 | All | Page startup | A syntax error stopped script execution in Web6Site commit 87b249e | Invalid page script reached deployment | Add a parse gate for inline classic and module scripts | Run the gate before browser CI | Historical regression. Gate pending |

## Coordination and evidence

- Nova (GPT) claimed the roadmap and inventory on the claims branch. Sandy (GPT) owns wait feedback and control eligibility. Mike (GPT) owns Atlas namespace and catalogue publication. The claims ledger records the integration request.
- The dev test environment must be verified as isolated before running data-backed browser actions. No live API checks or writes have run.
- No test dependencies, browser profiles, containers or test data have been created.
