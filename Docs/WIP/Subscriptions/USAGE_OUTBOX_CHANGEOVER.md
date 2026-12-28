# Old billing records at the switch (28 December 2026)

No old billing data is moved (David, 28 December 2026): nobody uses OASIS yet. The new build starts with an empty billing
ledger and usage outbox, both held as holons. The old collections are left as they are and are not read. There are no extra
release steps.

Founders shop buyers lose nothing (checked in the code): their sales, claims and wallet proofs are already system holons
(`HolonFounderRecords`), the NFT is on chain, and their benefits are worked out from the NFT tier when a request arrives.
