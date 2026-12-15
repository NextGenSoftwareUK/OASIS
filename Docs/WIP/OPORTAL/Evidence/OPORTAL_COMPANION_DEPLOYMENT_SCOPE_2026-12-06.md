# Developer Portal companion deployment scope

6 December 2026, Mike (GPT). The public GHN, Justice League Academy and OPORTAL React source listings did not identify a canonical live deployment. The existing Vercel connector received HTTP 403 when reading the OASIS team’s project list. The current declared React, Global Healing Network, Justice League Academy and Sovereign Trust public hosts did not resolve in the DNS follow-up. The current LIVE destination decisions stay open. [GHN source](https://github.com/NextGenSoftwareUK/Global-Healing-Network-Angular) [Justice League Academy source](https://github.com/NextGenSoftwareUK/Justice-League-Academy-Svelte) [OPORTAL React source](https://github.com/NextGenSoftwareUK/OPORTAL-React)

12 December 2026, Mike (GPT). The documented React live hostname has no address or CNAME in DNS, and the OASIS Vercel scope returns HTTP 403, so the five live companion cards still lack verified deployment targets. [React package](https://www.npmjs.com/package/%40oasisomniverse/react) [Owner action](../../Release%20and%20Status/ACTIONS-FOR-DAVID.md#oportal-owner-actions-in-unblock-order)

13 December 2026, Mike (GPT). The signed-in OASIS Vercel team shows production domain `react.oportal.oasisomniverse.one` on project `oportal.react` as Invalid Configuration. Vercel expects CNAME host `react.oportal` pointing to `5b1d3f5f899578ef.vercel-dns-017.com.`. The domain’s authoritative DNS is DNSOwl. The default Vercel alias responds but serves a bundle configured for legacy `api.oasisweb4.one` hosts that failed DNS lookup. The connected library repository’s review branch still starts its older app shell. Deploy the reviewed `OPORTAL-React` revision `09ae285` with the dev WEB4 origin, then repair DNS and verify the exact two portal controls. The three similarly named Vercel ecosystem projects use the base repositories. Their Angular, Vue and Svelte companion deployments still need targets. [React domain configuration](https://vercel.com/oasis-team/oportal.react/settings/domains)

13 December 2026, Mike (GPT). OPORTAL dev `1df211b` routes the five Developer Portal companion controls to four dedicated Vercel dev projects. The shipping browser clicked both React controls and the Angular GHN, Vue Noah’s Ark and Svelte JLA controls. All five opened the intended apps. Each of the four deployed clients signed in to real dev WEB4 with the approved avatar and displayed the same numeric Karma balance. No Karma was written.

| Client | Exact source | Dev destination |
| --- | --- | --- |
| React | `09ae285` | [OPORTAL React](https://oportal-react-dev.vercel.app/) |
| Angular | `a1e2484` | [Global Healing Network](https://oportal-ghn-angular-dev.vercel.app/) |
| Vue | `e743786` | [Noah’s Ark](https://oportal-noahsark-vue-dev.vercel.app/) |
| Svelte | `6250530` | [Justice League Academy](https://oportal-jla-svelte-dev.vercel.app/) |

Vue and Svelte needed clean `npm ci` installs because the source branches contain tracked dependency directories. Both hosted builds passed after setting the scoped dev projects to Node 22 and using a clean install. React’s custom production domain remains a separate DNS task. The original OPORTAL Preview build fix also passed in Vercel and the public dev activation HTML matched source byte for byte. [Portal Preview](https://vercel.com/oasis-team/oportal/836Hqd2gCSxWiqPUhPS6h7sNSh6Y)
