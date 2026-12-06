# Quest popup location inventory reconciliation

Quest details display the linked Geo hotspot ID and Handoff URI as text. The Map popup owns quest-location navigation and has its own inventory entries. Removing the earlier Quest popup annotation makes Quests 13/13 and the inventory 1494/2290 (544 isolated and 950 hosted).

The original inventory source `f8da93d71862c6efa698aa823a1d7f5775123a7f` and verified portal `2691e57a70a2e482c8fda7b829bcf10abd1be85f` both render these fields through `row()` in `assets/js/quests-modal.js`. The linked location logic is in `assets/js/map-modal.js`. The earlier [Quest popup CI receipt](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47572562540) covers all 13 Quest popup actions.
