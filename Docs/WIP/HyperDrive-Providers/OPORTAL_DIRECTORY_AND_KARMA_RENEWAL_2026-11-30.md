# Isolated OPORTAL Avatar Search and Karma Ledger renewal

Portal revision: 04b53a4436ff2c96fbe8501f9b33e3145746d647. Both runs used the immutable isolated WEB4 source 85d41ba799643d18dfaa9cf37343d6912069f531 and image digest sha256:2b64988aade9e22b5ac981bf78c3d2527697a7f292f05a37242bf0fa4b28023e.

- [Avatar Search run 46526425396](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46526425396), verifier 0aff0171, artifact 15429967064. Held one real directory response, renewed the avatar, rendered the exact owned result through a second query, then renewed again and opened the matching REST conversation. Conversation acknowledgements were confined to the single owned message. Public realtime delivery was closed by the browser fixture and remains open.
- [Karma Ledger run 46525905498](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46525905498), verifier d74651d9, artifact 15429004594. Seeded 51 owned records through real isolated WEB4, held the offset 50 response during renewal, verified a second read at that offset and all 51 exact labels, then closed the popup. Account-switch isolation has focused coverage and remains open in the browser.

Both artifacts contained successful browser receipts, five true Startup cleanup fields, and package container cleanup. Artifacts were read in memory. No shared Atlas or payment provider was used.
