# ClickHouse virtual holon mappings (draft design, not built)

Goal: `INativeDataQueryProvider` on `ClickHouseOASIS`, so a saved ClickHouse connection can back a virtual mapping.

- Reuse the import reader's connection parsing, table/column discovery and `readonly=1` HTTP requests.
- Predicates run in ClickHouse before `LIMIT`; literals are typed `param_*` query parameters, never query text.
- Literal and column types must agree (as in the SQL Server reader); a mismatch matches nothing. String inequality includes NULL.
- Text: `String`/`FixedString` compare bytes. `Contains`/`StartsWith`/`EndsWith` use `position`, `startsWith`, `endsWith`;
  UTF-16 length needs `length(convertCharset(x,'UTF-8','UTF-16LE'))/2` (verify against a real server).
- Row identity: virtual mappings need a stable key. Offer them only for tables whose sorting key is proven unique
  (the import reader's check); refuse hash-identified tables, because a virtual row could not be matched back reliably.
- Not offered: projection and snapshot reads.
- Acceptance: a real-server test of every operator, type mismatch and NULL case, as `SqlServerNativeImportAcceptanceTests` does.
