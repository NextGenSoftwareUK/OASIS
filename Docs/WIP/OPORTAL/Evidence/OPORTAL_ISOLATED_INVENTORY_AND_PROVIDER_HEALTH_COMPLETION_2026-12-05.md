# Isolated Inventory and Provider Health completion

Inventory opened the public STARNET asset-types guide and closed by Escape after showing persisted WEB4 and WEB5 items. Provider Health ran a scheduled native WEB4 check, stopped polling for the next interval and closed by Escape. Inventory is 11/11 and Provider Health is 6/6. The inventory is 1574/2288 (624 isolated and 950 hosted).

The Provider Health labels Start polling and Refresh service health described the existing Auto-poll and Check Now buttons. Each button is counted once. Stop polling is a distinct action after polling starts. The earlier dismiss receipts exercised the close buttons.

- Inventory passed `Inventory` with verifier `3b49f7552d`. [Native WEB4/WEB5 browser CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47580747034)
- Provider Health passed `ProviderHealth` with verifier `1964ab1178`, including three native successful health reads and no additional read after stop. [Native WEB4 browser CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47580844489)

Both runs used portal `2691e57a70a2e482c8fda7b829bcf10abd1be85f` and passed cleanup.
