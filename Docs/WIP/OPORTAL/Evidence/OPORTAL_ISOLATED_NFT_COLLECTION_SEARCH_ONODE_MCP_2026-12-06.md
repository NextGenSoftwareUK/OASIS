# Isolated NFT collections, Search, ONODE and MCP shortcut

Expanded NFT collections opened the correct saved token details and returned to the collection list. The direct Search route rendered the persisted avatar. The direct ONODE route used the required Wizard session and matched the native discovery options. Developer Portal opened MCP configuration for the signed-in session and the clipboard matched the current key before cleanup. NFT Wallet is 13/65, Developer Portal is 779/1066 and deep links are 44/48. The inventory is 1634/2263 (684 isolated and 950 hosted).

- Portal `457ca9be098cd5557f3a55fddcd8bd56626c8c5a` includes the expanded collection identity fix `868f610`. The browser checked the group toggle, both exact member details, Back to Collections and the restored individual catalogue. [Native CI 47585712878](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47585712878)
- Direct Search and ONODE used the same portal commit. The ordinary account was refused ONODE discovery before the run granted its own Wizard role. In the signed-in Wizard browser, directory results included the exact owned avatar and the node selector matched the live API list. [Native CI 47585713062](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47585713062)
- Developer Portal used verifier `c4265968ef` and verified the MCP key and caller configuration without recording session values. [Native CI 47586257923](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47586257923)

The three runs used WEB4 `85d41ba799643d18dfaa9cf37343d6912069f531`; all five owned startup cleanup checks passed.
