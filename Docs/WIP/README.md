# Work in progress documentation

Transient reports, audits, ledgers, evidence and handovers. Lasting guides and policies belong in `Docs/Devs` (see AGENTS.md).

Overall progress: [`Docs/MASTER_ROADMAP.md`](../MASTER_ROADMAP.md). Things only David can do: [ACTIONS-FOR-DAVID.md](<Release and Status/ACTIONS-FOR-DAVID.md>).

## Active topics

| Folder | What it holds | Start here |
|---|---|---|
| [COSMIC ORM](<COSMIC ORM/>) | COSMIC ORM, CQL, phase 2 provider matrix, WEB4 sandbox (tracks 1-4, 9) | `CURRENT_STATUS.md`, `PHASE2_PROVIDER_MATRIX.md` |
| [HyperDrive-Providers](HyperDrive-Providers/) | HyperDrive failover, replication and load balancing per provider; TestHarness ledger (tracks 5, 7) | [README](HyperDrive-Providers/README.md), `CURRENT_STATUS.md` |
| [OPORTAL](OPORTAL/) | OPORTAL portal: screens, popups, actions and their evidence | [README](OPORTAL/README.md), [OPORTAL_ROADMAP.md](OPORTAL/OPORTAL_ROADMAP.md) |
| [Provider-Completeness](Provider-Completeness/) | Provider completeness (track 6) | matrix in `Docs/Devs/Provider-Completeness-Matrix.md` |
| [Release and Status](<Release and Status/>) | Owner actions, progress reports, release status | `ACTIONS-FOR-DAVID.md` |
| [Handovers](Handovers/) | Session handovers, Tech Lead and GPT agent setup | [README](Handovers/README.md) |
| [Messaging](Messaging/) | Messaging remaining work | `MESSAGING_REMAINING_WORK.md` |
| [Subscriptions](Subscriptions/) | WEB4 subscriptions, usage and app accounts | |
| [Our World](<Our World/>) | Our World work | |
| [ONET](ONET/) | ONET audit and storage plan | |
| [Strategy](Strategy/) | WEB4 vision, sandbox and per-avatar HyperDrive specs | |
| [Cleanup](Cleanup/) | Disk and cleanup ledgers | |
| [Archive](Archive/) | Stale material kept for history; not resume instructions | [README](Archive/README.md) |

## Rules

- Put new documents in the topic folder they belong to. A new product or track gets its own folder, not a corner of another one.
- Raw evidence goes in the topic's `Evidence/` folder (or TestResults), not beside the status docs.
- When something is superseded, move it to that folder's `Archive/` (or `Docs/WIP/Archive/`) and fix the links.

## Reorganisation, 4 December 2026

- OPORTAL documents (79) and evidence (25) moved out of `HyperDrive-Providers` into `OPORTAL/` and `OPORTAL/Evidence/`; links and the `oportal-web5-startup-qualification` workflow updated.
- Loose October files, `Edge and Games`, `Mongo-Test-Traffic` and `Source-Repository-Sync` (untouched since 21 October) moved to `Archive/`.
- Superseded handovers moved to `Handovers/Archive/`; `MESSAGING_REMAINING_WORK.md` moved to `Messaging/`.
- Nothing was deleted. Earlier reorganisation: 19 October 2026 (topic folders created).
