# Settling what is still queued in the old outbox (28 December 2026, not run)

The new build keeps the usage outbox as holons and does not read the old collection
(`subscription_usage_outbox_v1`, one database per service). The billing ledger also moves to holons with no data move, so
a queued item cannot be settled afterwards: **the old build must settle everything before the new one is deployed.**

States in the old collection: `executing`, `pending`, `recovery-required`, `deadletter`, `settled`. Only `settled` is done.

1. The workers must be running on every service. WEB6 has `OASIS_PAUSE_USAGE_SETTLEMENT=true`: its queue does not drain
   until that is turned off (David's decision).
2. Close new metered requests while the old workers keep running. **Turning metering off does not do this:**
   `SUBSCRIPTION_USAGE_ENABLED` removes the worker together with the middleware. It needs one of: a short stop of public
   traffic to the services, or a "no new admissions" switch released in the old line beforehand.
3. `executing` finishes or passes its lease; `pending` settles. `recovery-required` and `deadletter` need an administrator
   with `Scripts/SubscriptionLedger.OutboxAdmin`, under the old build.
4. Read-only count per service database, which must show only `settled`:
   `db.subscription_usage_outbox_v1.aggregate([{$group:{_id:"$State",n:{$sum:1}}}])` (David's yes to read live).
5. Deploy, then open. Each charge is settled once: the old ledger's operation id makes a repeat a no-op, and nothing is
   copied to the new store.
