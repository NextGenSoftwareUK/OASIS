# Isolated Subscription Admin analytics and ledger tabs — 2026-12-06

The shipping portal opened the authenticated Admin route with its owned Wizard. Analytics loaded from native WEB4 and the browser sent the exact UTC start and exclusive end after changing both date fields and clicking Refresh. Subscriptions showed the owned subscription. USD Overages, Usage, Audit and Outboxes each displayed the real returned records. Selecting Settled and clicking the separate outbox Refresh sent that state to WEB4 and rendered exactly its returned rows. The existing Subscriptions tab credit was retained.

Portal `a1ea2c615e8eae30227bd696c85c82f0faf434ec`, WEB4 source `85d41ba799643d18dfaa9cf37343d6912069f531`, verifier `412744094b`. All five owned cleanup checks passed. [Native browser CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47594489817)
