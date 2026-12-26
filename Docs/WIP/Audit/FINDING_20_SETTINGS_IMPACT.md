# Finding 20: what would stop being found if settings move without a migration

From the code only; no live data read. Finding 20 would move the per-avatar settings records
(`settings:{avatar}:{category}` holons) onto the avatar. Without a migration the old records are no longer read.
**Finding 20 must not ship before David decides this.**

## Harmful to lose (the user cannot set these again)

| Category | Holds | Effect of losing it |
|---|---|---|
| `karma` | Karma total, the whole transaction history, place visits, active places, departures | Balance and history read as zero; first-visit and gardening rewards can be earned or replayed again |
| `Eggs` | Egg collection and egg quest leaderboard | Collected and hatched eggs disappear |

## Lost, mild (history or counters, not settable by the user)

| Category | Holds | Effect |
|---|---|---|
| `messaging` | Stored notifications (capped list) | Old notifications disappear |
| `chat`, `gifts`, `social`, `video`, `leaderboard` | The avatar's activity counters and rank copies | Statistics restart from zero until the next activity |

## Goes back to a default; the user can set it again

| Category | Holds |
|---|---|
| `game` | Audio volumes, video settings, key bindings (STAR games) |
| `omniverse` | Our World / OGEngine preferences (plus a sync receipt, which may let one queued change apply twice) |
| `subscription` | Values behind the Settings API's subscription screen; default is Bronze. I found no code that enforces plan limits from them, but anything a user or client saved there is lost |

## Not affected: already on the avatar (`MetaData["preferences"]`)

Notification, privacy and system settings (including the two-factor setting), HyperDrive preferences, holon storage
policies, native import mappings and saved native connections.

## Other points

- No API key or other secret is stored in a settings record. `StatsManager` reads a `keys` category that nothing writes.
- Leaderboards, leagues and tournaments are global records (no avatar), so they cannot move onto an avatar and are
  outside finding 20.

## Recommendation

Do not move `karma` or `Eggs`: they are ledgers and collections, not small settings, and karma history is being split
into its own paged records. Move only `game` and `omniverse` (and, if wanted, the activity counters) and let them start
from defaults. That gets most of the record count down with no migration and no harmful loss.

## Decision (Tech Lead, 23 December 2026)

Build as a draft, per the recommendation: only `game` and `omniverse` preferences move to the avatar and start at their
defaults. No migration, no fallback read of the old records, old values are not deleted. Karma, Eggs, notifications,
activity counters and subscription screen values stay where they are (subscription moves only if shown to be unused).
Reason: losing karma or egg records would do harm the user cannot undo; game and omniverse preferences can be set again.
Not marked ready until the Tech Lead confirms David has been told game preferences reset.
