# Hosted Developer Portal demo playback — 6 December 2026

Mike (GPT) opened the signed-out Developer Portal on the hosted development site. The browser matched all fifteen iframe titles and source URLs and loaded each real YouTube player frame. Chromium found the player container in each case. Both normal playback controls remained unavailable, and no playback or pause was observed. The run scored 0/15, leaving the inventory unchanged. A follow-up run records public player runtime status. [Hosted playback CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47607820494) [Runtime diagnosis](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47608941096)

The runtime run found HTTP 200 from the player scripts and data on all three batches. Actual playback controls still did not render in the signed-out runner. [Hosted runtime CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47608941096)

The decision run again found HTTP 200 for public player assets and data without an exposed Play control. An owner action is recorded for the embed availability or an approved ordinary browser session. [Player status CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47609329814)
