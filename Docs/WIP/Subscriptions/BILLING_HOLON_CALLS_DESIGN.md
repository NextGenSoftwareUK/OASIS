# Billing on holons: where the time goes, and fewer saves (design only, 28 December 2026)

No code. The changeover itself is David's decision.

## Measured split for one charge (run 52332892990, one at a time, real MongoDB replica set on a CI runner)
A pass-through in front of MongoDB timed how long a command was waiting for its reply. It adds about 5 ms to every path.

| Path | Median ms | Waiting on database | Our own work | Database calls |
|---|---|---|---|---|
| Today (raw collections) | 24.9 | 14.7 | 10.1 | 43 |
| Holons, same records | 72.3 | 25.4 | 46.8 | 61 |
| Holons, lean records | 58.1 | 22.4 | 35.9 | 53 |

Without the pass-through, same run: 20.8 / 69.7 / 52.0 ms one at a time, and 249 / 1281 / 982 ms with 50 at once.

**Of the extra time for lean holons, about 8 ms is the database and 26 ms is our own work.** The earlier statement that
database calls were most of it was an inference and was wrong. The gap is 10 calls, not 30, since reads were batched.

## Can the three saves become one?
No. A charge is authorise (reserve), start (mark executing), then, after the work has run, settle (record what was used).
Settle needs the result of the work, so it cannot join the first two without charging before the work is done.

**Authorise and start could be one atomic save** of the same holons, with permissions and ownership read once:
- A charge would make 38 calls instead of 53 (the start save is 15 of them).
- Estimate, not measured: about a quarter less time, so about 39 ms where this run had 52, or about 30 ms where the
  faster runner had 40. With 50 at once the runner is processor-bound, so about a quarter off 982 ms.
- It is a protocol change: a consuming service's authorise must be able to say "and start", with the old two-step kept for
  callers that reserve first and run later.

## What must not change
- No charge lost or doubled: one operation record per idempotency key, and the same states after a crash. A crash after
  the combined save leaves a started operation, which recovery already handles.
- Permission checks on every record, revision checks, versions, receipts and the committed change record.

## Verdict against the bar (about 25 ms, and 50 at once well under 150 ms)
**Not met, so not worth building for that bar.** Even merged, one charge is about 30 ms on the faster runner, and 50 at
once stays several times over 150 ms. Today's own billing measured 164 to 249 ms with 50 at once on these runners, so
150 ms is below what the current code does there. Holons at about 40 ms one at a time are the figure to decide on.

What would move it further is our own work per save (building and re-reading the record's JSON for versions, receipts
and recovery), which is the design we are keeping.

## Decision (Tech Lead, 28 December 2026)
No merged save and no further speed work. About 20 ms extra per charge is accepted: it is correct, it is on holons, and
there are no live users yet. Do not reopen this without new numbers.

**Worth another look when one WEB4 instance sustains about 25 charges a second.** With 50 charges in flight the lean
holon path completed about 50 to 70 a second on a 4-core CI runner (50 divided by a 732 to 982 ms median), against
about 200 to 300 for today's collections. The limit is processor time. The benchmark runs billing alone, so a real
instance, which also does the request's own work, has less to spare: 25 is half of the lower measured figure.
