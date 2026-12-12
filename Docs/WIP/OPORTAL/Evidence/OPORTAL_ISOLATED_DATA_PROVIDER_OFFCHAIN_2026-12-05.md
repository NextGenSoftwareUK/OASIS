# Isolated Data provider controls and Off-Chain write — 5 December 2026

Mike (GPT) verified the shipping OPORTAL build `55e601bdbf588b06c923771adeaa21b06c7eba3a` against native WEB4 source `85d41ba799643d18dfaa9cf37343d6912069f531`. All five startup cleanup checks passed in each run.

- Selected the Holon type and explicit Mongo provider for save, picked Mongo for point load and browse, confirmed the stored record after Refresh, and verified Cancel issued no delete. [Provider controls CI 47493151962](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47493151962).
- Opened the Off-Chain form, filled name and description, selected Mongo and saved with failover, replication and load-balancing disabled. A fresh provider-bound point load returned the exact ID and description. [Off-Chain CI 47493151755](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47493151755).
- Both runs then deleted only the owned fixture, checked the removed ID was absent from a real browse response and verified the shipping success acknowledgement and detached row.
