# Public website audit: work log

Scope: all public OASIS websites (OASISOmniverseSite, Web4Site to Web10Site, oasisweb4.com, OPORTAL-JS, STAR/STARNET, OurWorld, OGEngine, OASIS Docs and Learn, the four HoloNET sites, OQuake, ODOOM, trust and the eight game sites).

## Progress

| Check | Done |
|---|---|
| Figures, years, footer counts | 30/30 sites |
| Missing title/description/viewport | 158/158 pages |
| Phone width (375px) overflow, broken images, console errors | 158/158 pages |
| Outside links (curl, GitHub API, npm and NuGet registries) | 1,442/1,442 links |
| In-site anchors | 30/30 sites |

Open items are in `ACTIONS-FOR-DAVID.md` under "Website audit". They need DNS, deployment, publishing or a decision.

## 2026-12-04: pass 1, figures and links (Website audit session (Claude))

- Corrected NuGet (323 packages), MCP tools (531), providers (238), blockchains (60+) and footer years on 8 sites.
- Fixed relative `.md` links on the HoloNET docs and learn sites and the missing favicon on oasisweb4.com.

## 2026-12-04: pass 2, link crawl (Website audit session (Claude))

- OPORTAL `/downloads/*` now redirects to the GitHub releases (OPORTAL-JS 2c3120c main, f8da93d dev).
- Dead GitHub paths, GitBook deep links and missing meta tags fixed across 15 repos.
- Web4 provider logos are served from the site itself instead of about 70 third-party favicons (2b7f018, 6b4eed1).
- holochain-client-csharp: the docs generator no longer lists the page h1 in "On this page" (b3144a21 main, 9e62f53c Development). README spelling fixed (1b7a650 Development, 31292ad main).

## 2026-12-04: pass 3, browser checks on every page (Website audit session (Claude))

- Headless Chromium at 375px over 158 pages: no page scrolls sideways.
- Web6 sandbox: an unescaped apostrophe stopped the whole script (Web6Site 87b249e). Development did not have the bug.
- oasisweb4.com: the site called api.oasisweb4.com, which does not resolve, so sign-in, register and pricing failed. It now uses api.web4.oasisomniverse.one. The portal also tried to load a file that never existed (2c6a14b).
- HoloNET sandbox: the vercel.app copy now calls the hosted API (d974c1a). The hosted API itself does not resolve yet. Replaced on 7 December 2026: the page is moving to dev WEB4 (E3), with no new DNS.
- oasisomniverse.one: removed a duplicate lightbox and empty image sources (ca678d4). HoloNETSite has the same fix (128721d).
- Remaining dead links fixed in Learn (a0d2374), Docs (51f9537) and HoloNET docs (04ad5dc, ed0410f). The source docs were fixed in holochain-client-csharp: Development 19e5c200 and 1e95a5ce, main 060c3d53 and 3dece00f.
- OPORTAL dev portal component-library links now point at the real files (main 2535eae0, dev a6c041f6).
- Web6 whitepaper-pdf now has a viewport tag (main 7e7d04e, Development c1d9dab).
- Every linked npm and NuGet package exists. ourworldthegame.com loads in a browser; it only blocks curl.
