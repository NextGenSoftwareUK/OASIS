# Nostr storage: relay-client contract

Applies to `NostrOASIS` storage (NIP-78 application data, kind 30078), implemented in
`Providers/Social/NextGenSoftware.OASIS.API.Providers.NostrOASIS/NostrRelayKeyValueBackend.cs`.
This is a designed behaviour, not a fallback.

## Exchanges

Every query (`REQ` until `EOSE`) and every publish (`EVENT` until `OK`) is one exchange with one relay on its own
WebSocket connection. A write is acknowledged only when every configured relay answers `OK true`.

## Deadline, reconnect, attempts

| Rule | Value |
|---|---|
| Connection deadline | 15 seconds |
| Reply deadline | 10 seconds for each frame the relay owes |
| Attempts per exchange | at most 3, each on a new connection |
| Pause between attempts | 250 ms, then 500 ms |
| Failure after the third attempt | `TimeoutException` (or the I/O error), surfaced as an `OASISResult` error |

Why: nostr-rs-relay was seen accepting a connection and never answering, which failed one conformance run in six
(the relay logged one connection open for 30 s with nothing sent). A new connection answers.

## What is and is not repeated

- A query is repeated because it changes nothing. Rows from a failed attempt are discarded; only a complete answer
  (`EOSE`) is used.
- A publish is repeated with the same signed event. The id is fixed by its content, so a relay that already stored it
  answers `OK` as a duplicate.
- Never repeated: a relay's explicit refusal (`OK false`, `CLOSED`), an invalid id or signature, and caller
  cancellation.

## Write ordering

Replaceable events are ordered by `created_at`. Each write is dated after the newest event the relays hold for that key
(and after a deletion of its address), so a second instance of the same author is never silently ignored.

## Tests

- `NostrRelayClientContractTests` (unit tests): a real WebSocket relay that goes silent on chosen connections. Covers
  silence on the first two connections (reached on the third), permanent silence (exactly three attempts, then a
  `TimeoutException`), a publish that goes unanswered (same event id sent again), a refusal (sent once) and
  cancellation (one connection).
- `NostrNativeStorageConformanceTests` (integration): the shared storage suite against a real `nostr-rs-relay`, plus a
  two-instance check of the write ordering.
