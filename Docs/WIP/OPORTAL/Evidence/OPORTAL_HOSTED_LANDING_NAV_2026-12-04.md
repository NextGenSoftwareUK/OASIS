# Hosted OPORTAL landing navigation — 4 December 2026

Fresh Edge sessions clicked visible controls on oportal.oasisomniverse.one. The narrow-window menu was exercised at 390 × 844. Portal static assets and fonts were permitted. Data API traffic was blocked.

| Inventory actions | Verified | Browser result |
| --- | ---: | --- |
| Open index, OPORTAL brand, Identity, Inside, How it works, Explore the Portal, Toggle menu | 7 | Landing rendered, anchors reached intended sections, and the menu opened and closed after selecting an anchor. |
| Beam In, Sign Up, BEAM IN, SIGN UP, ⚡ BEAM IN, CREATE YOUR AVATAR, I ALREADY HAVE ONE | 7 | Each element opened the right login or signup popup in a new tab with no opener. Identical labels and URLs share inventory credit. |
| Feature cards for My Avatar, Wallet, NFT Wallet, Karma, Messages & Chat, Settings, Data, HyperDrive, ONET, ONODE, Map, Developer Portal | 12 | Public links opened their intended popup. Protected links opened Beam In. The My Avatar result is from the hosted dev alias. |
| Footer links for My Avatar, Developer Portal, Data, HyperDrive, ONET, Map | 6 | Each opened the expected popup or Beam In. The My Avatar result is from the hosted dev alias. |

Production passed 26 of 28 first-party link elements. For both My Avatar elements, production served the standalone page at /avatar with HTTP 200, then returned the guest to /. On dev.oportal.oasisomniverse.one, both elements reached Beam In through the existing /avatar-popup redirect. The 28 elements map to 25 distinct inventory entries after duplicate labels and URLs are deduplicated. The existing guest route receipt covers direct navigation. This receipt covers clicks from the landing page.
