# Public OPORTAL X links in the background browser

6 December 2026, Mike (GPT). Read-only checks started from the shipping dev portal. Each passing row opened a new tab and rendered its exact public profile heading or handle. No X account action was performed.

| Portal surface | Rendered profiles | Result |
| --- | --- | --- |
| Developer Portal footer | The OASIS (@OASISWEB4), HoloNET (@H0L0NET), Our World (@OurWorldTheGame) | 3/3 |
| Landing page footer | The OASIS (@OASISWEB4), Our World (@OurWorldTheGame) | 2/3. The older @HoloNET_OASIS destination returned This account doesn’t exist. |

[Portal dev correction](https://github.com/NextGenSoftwareUK/OPORTAL-JS/commit/85f99d1) uses the verified Developer Portal HoloNET destination on the landing page. After deployment, the landing page returned HTTP 200 and contained only the corrected HoloNET destination. Clicking X HoloNET in the background browser opened the exact public profile and displayed @H0L0NET. The landing group passed 3/3 and the complete sweep passed 6/6.
