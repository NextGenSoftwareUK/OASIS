# Hosted OGEditor SDK downloads

Portal dev `23e2a23b`. The landing page OGEditor SDK and both Developer Portal OGEditor SDK controls opened the exact public v1.0.0 Alpha release in the hosted browser. The Windows and Linux ZIPs and the managed NuGet package all returned HTTP 200 and matched the public SHA256SUMS. The two native archives contain the correct platform library, matching OGEditorClient.h, license and pinned source. The NuGet archive contains the .NET Standard 2.0 managed DLL. [Public release](https://github.com/NextGenSoftwareUK/OASIS/releases/tag/ogeditor-sdk-v1.0.0) [Release CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47653646732)

[Portal checks](https://github.com/NextGenSoftwareUK/OPORTAL-JS/actions/runs/47654063536) and [mobile build CI](https://github.com/NextGenSoftwareUK/OPORTAL-JS/actions/runs/47654063486) succeeded on the exact portal dev commit.

[Browser end-to-end CI](https://github.com/NextGenSoftwareUK/OPORTAL-JS/actions/runs/47654063421) also succeeded on this commit. The three exact download actions are credited from the hosted browser receipts above.
