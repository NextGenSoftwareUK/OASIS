# Native Map older Place Visits

- Date UTC. 2026-12-06. Isolated Chromium used real WEB4, a dedicated ephemeral MongoDB and a real Overpass engine loaded with the pinned owned OSM extract.
- Portal dev `4691f125a5c96e47a0f581111a639a40fc824894` and packaged WEB4 `85d41ba799643d18dfaa9cf37343d6912069f531`.
- Two controlled app names recorded 51 real visits on the owned fixture. The browser displayed the first 50 and clicked Load older place visits. The native request used offset 50. It returned the exact first observation ID independently retrieved by the fixture. The browser then rendered its distinct app name and removed the paging control.
- The earlier run stopped before Chromium because its runner step omitted the OSM extract. The corrected run passed all runner cleanup checks. [CI and exact MapPlaces receipt](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47614684107)
