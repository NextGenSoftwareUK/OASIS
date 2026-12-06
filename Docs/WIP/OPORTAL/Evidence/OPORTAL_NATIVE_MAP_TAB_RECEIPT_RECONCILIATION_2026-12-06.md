# Native Map tabs and catalogue load receipts

| Shipping action | Exact result | Browser CI |
| --- | --- | --- |
| Nearby tab | After opening Search, the browser clicked Nearby and rendered the exact stored location loaded through native WEB4. | [47616126509](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47616126509) |
| Geo Assets tab | The browser selected the Geo panel before loading the owned placement. The selected panel exposed Load geo assets. | [47611000359](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47611000359) |
| Load geo assets | The click requested native WEB4 and returned the exact owned placement and coordinates. | [47611000359](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47611000359) |
| Visit History tab | Selecting the tab requested the first page of 50 visits from real WEB4. | [47612050086](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47612050086) |
| Place Visits tab | Selecting the tab loaded the first 50 saved cross-app place visits from native WEB4. | [47614684107](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47614684107) |

The nearby list exposes Visit, covered by Record visit. Its rendered map pin opens through the same click-to-select handler credited by Select map feature. The generic Open nearby place row referred to that same pin selection. [Existing renderer receipt](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47594767812)
