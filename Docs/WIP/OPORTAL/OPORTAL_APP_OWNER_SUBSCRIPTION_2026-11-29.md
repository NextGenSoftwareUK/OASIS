# OPORTAL app-owner subscription acceptance

The [isolated Startup run](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46288412301) passed against the shipping WEB4 package and OPORTAL `c7f2460669`. Verifier `a891cacbbd8e1044f85b1984c677d9179c3d3e36` exercised the dashboard plan card and the mounted Usage tab in Account & Settings.

The app owner saw exactly the seeded app. Usage, settings, and pay-as-you-go controls rendered. A separate signed-in avatar had an empty list and received HTTP 403 on the direct app billing route. The normal Close button dismissed Account & Settings.

Artifact 15321262132 is 3894 bytes with SHA-256 `e7e08e21ef25b7158dc04b9ceb62ba30f15fe12bed6c8fdb294f3bbefed33476`. The run used isolated MongoDB and free-plan admission. Hosted, positive Stripe activation and payment acceptance remain open.

[The settings-write run](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46288962169) passed. The app owner turned Usage warnings off in Account & Settings and saw the save confirmation. A separate authenticated GET read back the saved value. A foreign avatar's attempt to turn warnings back on received HTTP 403, and a final GET confirmed the setting stayed off. The archived cleanup receipts confirmed that the owned containers, network and database volumes were removed. Artifact 15321336815 is 3891 bytes with digest `sha256:87c17231a6abeeba15496344a8c8a67df7f8b79c2fe60db974d3039959d08355`.
