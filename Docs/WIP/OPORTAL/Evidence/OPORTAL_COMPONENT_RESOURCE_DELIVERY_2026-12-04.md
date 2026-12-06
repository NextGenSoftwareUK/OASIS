# Hosted Developer Portal component resource delivery — 4 December 2026

Portal dev `6efba6b` adds a cache-key regression assertion, updates the
fragment key to `2139382310c0`, and updates the script key to `86c3ef991fac`.
Both hosted responses matched their exact tracked bytes. Edge opened the six
new destination URLs from the hosted portal in separate tabs without an
opener. All six returned HTTP 200.

- [purchase-oasis-virtual-land-nft.component.ts](https://github.com/NextGenSoftwareUK/OASIS-Angular-UI-Component-Library/blob/main/src/components/nft/purchase-oasis-virtual-land-nft.component.ts)
- [solana.component.ts](https://github.com/NextGenSoftwareUK/OASIS-Angular-UI-Component-Library/blob/main/src/components/nft/solana.component.ts)
- [index.tsx](https://github.com/NextGenSoftwareUK/OASIS-NextJS-UI-Component-Library/blob/main/src/components/popups/karma/index.tsx)
- [index.jsx](https://github.com/NextGenSoftwareUK/OASIS-React-UI-Component-Library/blob/main/src/components/popups/karma/index.jsx)
- [Solana.vue](https://github.com/NextGenSoftwareUK/OASIS-Vue-UI-Component-Library/blob/main/src/components/NFT/Solana.vue)
- [Seeds.vue](https://github.com/NextGenSoftwareUK/OASIS-Vue-UI-Component-Library/blob/main/src/components/Provider/Seeds.vue)

The checks used static assets and public GitHub navigation. No data API calls, shared Atlas traffic or payments occurred.
