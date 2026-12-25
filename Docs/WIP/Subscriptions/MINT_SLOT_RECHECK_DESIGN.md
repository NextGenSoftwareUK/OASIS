# Giving back a mint slot after a later chain check (design, not built)

Billing builder (Claude), 2026-12-25. To be built straight after the mint limits release.

## Problem

A mint whose outcome is unknown (lost reply, timeout) keeps its slot until the month ends, even if the chain later shows
that nothing was minted.

## Design

1. **Know which transactions belong to a slot.** Each Solana item already records its signed transaction in a journal
   holon whose id is derived from the avatar and the item key, and the item key from the request's key. Give every plan
   mint a request key (generate one when the caller sends none), and keep the item keys on the month record's operation.
2. **Decide with the existing check.** For each open item, load its journal and ask the chain as a retry does today:
   succeeded counts it; failed, or blockhash expired and never seen, gives it back; anything else leaves it held. An item
   with no journal entry was never signed, so nothing was sent: give it back.
3. **Never send.** The check only reads. It must not rebroadcast the recorded transaction.
4. **When.** Only when a reservation would be refused for the limit, and when the caller reads their allowance, for
   unknown operations older than the blockhash lifetime (a few minutes). No worker and no polling.
5. **Once only.** Release through the month record's revision-checked update, marking each item decided, so two checks
   cannot give one slot back twice. A later retry of a released request holds its slots again under the limit.

## Tests

Succeeded, failed, expired, still pending, no journal entry, two checks at once, and a retry after a release.
