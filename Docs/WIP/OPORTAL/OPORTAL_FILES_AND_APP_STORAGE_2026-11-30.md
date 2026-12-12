# Isolated OPORTAL Files and app storage policy

Both runs used isolated WEB4 source fbea95eb33b67bfa1dc11d6a2b6c15bc9a7d7717 and digest sha256:f5cca6cd4781834468545a5ec2e24e50e1d7a34e3f2511a5e7d8b1a8eda8cabb.

- [Files run 46536536006](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46536536006), portal e602146e and verifier 0cf9fefb. Held one real binary upload response across avatar renewal, displayed the owned file, downloaded and compared its exact bytes, deleted it, confirmed the list was empty and closed the popup. The browser download was removed. Artifact 15435315367 verifies all five cleanup checks.
- [Storage run 46536358464](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46536358464), portal 63127227 and verifier b2464f96. One proposed app scope inherited the same avatar's Virtual policy. The portal saved one Hybrid override, reset it once and independently read back the exact app key, absent override and inherited Virtual effective policy. Normal close and all five cleanup checks passed in artifact 15433628191. The earlier fixture treated omission of a null override as failure after the UI had already verified inheritance.

Both receipts were inspected in memory. Hosted verification and large-file handling remain open.
