# Moving the old billing records at the switch (28 December 2026)

Code: `OldBillingImport.cs` (WEB4). Not compiled or tested. It is removed in the release after.

The new build keeps the billing ledger and the usage outbox as holons. The old queue is not emptied first (settlement is
paused on live WEB6, so it would not empty); the new build moves what is not settled and settles it itself.

## Release steps
1. David says yes, then `OASIS_IMPORT_OLD_BILLING=true` is set on the WEB4 service for this deploy. Metering and the pause
   setting are not changed.
2. Deploy. The import runs once a minute for 30 minutes. It reads the old collections and never changes them.
3. Log lines `OLD_BILLING_IMPORT` give found, imported and skipped for the ledger and for each service's outbox. Once the
   old instance is gone, a run should show `imported 0`.
4. Remove the variable.

What moves: this month's operations and every unfinished older one, with their audit entries and provider receipts (the
month and day counters are rebuilt from them), and every outbox entry that is not settled. A repeat run adds nothing twice.
Each service's saved entries are then settled by its worker; WEB6's stay queued while it is paused.

**Not moved (needs a decision):** subscription records, paid invoices, grants and app billing records.

**If the release slips past the 1st:** the steps are the same. Month-to-date use is rebuilt from the month's operations, so
it still counts.
