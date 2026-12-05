# Hosted guest deep links — 4 December 2026

Mike (GPT) opened all 48 portal routes in fresh Edge contexts against the
hosted dev alias and checked that Browser Back closed the popup and returned
to the portal home. Real API calls were blocked throughout the guest sweep.

The initial portal revision `2c1b378` passed 47/48. On Vercel, filesystem
precedence sent the bare `/avatar` alias to the standalone Avatar page.
Portal dev `add32be` uses an exact 307 to `/avatar-popup`, preserving the
standalone `/avatar/` URL.

| Scope | Passed | Routes or assertions |
| --- | ---: | --- |
| Public popup entry | 7/7 | /map, /data, /onet, /developer, /devportal, /provider-health, /provider-benchmark |
| Guest form entry | 6/6 | /beamin, /signin, /login, /signup, /forgot, /reset |
| Protected entry | 35/35 | All protected routes opened Beam In and Browser Back returned home. Authenticated destination and API behavior remain separate. |

The post-fix hosted guest sweep passed 48/48. Independent HTTP reads returned
307 to `/avatar-popup` at `/avatar` and 200 for the standalone page at
`/avatar/`. The standalone page still sends a signed-out visitor home, as
verified in Edge. Commit `6b440b9` aligns the regression check with that
behavior. The 13 public popup and guest form navigation checks are credited
to the Deep links row. The protected routes still require signed-in evidence.
No data API calls, shared database traffic or payments were made in this sweep.
