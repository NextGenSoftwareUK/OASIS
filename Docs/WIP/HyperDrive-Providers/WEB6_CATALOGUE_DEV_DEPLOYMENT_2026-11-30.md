# WEB6 subscription catalogue development rollout

The catalogue publication change was integrated on Development at 10a5385a8da2ab1de844ceb216df74c21a7c245c. [Isolated multi-host publication](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46411587600) and [running-peer admission](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46413310896) both passed. They cover the owned Mongo authority, an immutable publication and fresh-host readback, and a running peer adopting the committed catalogue.

Railway reported WEB6 dev deployment d77046af-8ef2-429a-a857-944faf0a43b0 as successful for source 44689c5fa4f014f98a2aef02345860796b856895. That source descends from 10a5385a. Its manifest and gitlinks agree on WEB6 9317e677106e4758569eb8a3f45f85ddbb472c53 (the same WEB6 pin as integration) and Core 099559b4e7f6b2784fae4ef626a5693075ab13d2 (a descendant of integration Core 5a749d4ff33ad53b08bfca48a13b8dcf1cf08042). Newer WEB6 deployments were queued or building during the readback.

This verifies dev deployment lineage. Running DNA, effective hosted pricing activation, staging and paid settlement remain open. No catalogue mutation or shared database query was made.
