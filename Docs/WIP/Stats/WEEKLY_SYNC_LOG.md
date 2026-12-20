# Weekly download sync log

One dated line for each Monday sync. Figures: nuget.org profile total, npm `@oasisomniverse` total.

- 2026-12-07: combined 720,683 (+7,295 since 4 December, 3 days), NuGet 699,821 (+6,398), npm 20,862 (+897); 323 NuGet and 14 npm packages. First dashboard. NuGet search replica `usnc` was serving the 4 December totals, so the fetch now reads both replicas. The team dashboard page does not exist yet, so nothing was fed to it.
- 2026-12-14: combined 786,027 (+65,344 since 7 December), NuGet 764,259 (+64,438), npm 21,768 (+906); 323 NuGet and 14 npm packages. NuGet jump includes replica catch-up after stale 8 to 12 December snapshots, so its week figure is overstated. npm API returned 429 on first attempts; fetched after a 5-minute wait. No old figures found on the sites under C:\Source. Team dashboard page still does not exist.
- 2026-12-20: combined 821,243 (+35,216 since 14 December, 6 days), NuGet 798,039 (+33,780), npm 23,204 (+1,436); 323 NuGet and 14 npm packages. Run on Sunday at David's request. Snapshots from 15 to 20 December are daily, so per-package NuGet rates are now less distorted. npm API returned 429 repeatedly; fetch_download_stats.py now retries 6 times with 30 s backoff steps. Team dashboard page still does not exist.
