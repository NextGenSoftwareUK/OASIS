# Wallet dashboard and read integrity — in progress

Portal2a6e6114refreshes only wallet summary after acknowledged creation and prevents an older pending summary from replacing the new one. The summary refresh does not block popup success and does not reload every dashboard card. Failed wallet-list refresh after creation stays explicit.

WEB4 previously converted native wallet-read failures and exceptions to an empty successful dictionary under the legacy test-data flag. Those conversions are removed. Native failures remain failures; null successful results become WALLET_READ_NO_RESULT and exceptions WALLET_READ_FAILED. Actual successful empty dictionaries remain valid. No API argument/interface/DNA setting or billing-price change.

Real changed-behavior native acceptance pending. Preserve wallet creation46167179266and every prior provider/browser proof. New flows must use owned isolated Mongo and shipping entry points; no shared Atlas or real money. No local installs/env/downloads/build/results, owner actions or CQL implementation changes.
