# OPORTAL native wallet creation — in progress

Core9654f351eba846b9b0e8d18d23f025360fc94531 removes generic-key substitution when the selected blockchain provider is unavailable, errors, throws or returns incomplete keys. Failed native generation cannot create a wallet candidate or enter a persistence path. Valid native envelopes retain their provider error/receipt semantics. New wallets no longer store an unrelated random recovery phrase: the shared key-generation contract carries keys/address, not a seed. Private-key export/import remains the actual recovery path; no existing stored wallet or historical seed is rewritten.

Only two Core files changed; current peer CQL source250c5936e8bbd1b08505995f3e61b4e4501c7c06 is retained. Native shipping image build and actual OPORTAL create/readback are pending. No funds, external chain writes, shared Atlas operations, DNA settings, local installation/output or new David action.
