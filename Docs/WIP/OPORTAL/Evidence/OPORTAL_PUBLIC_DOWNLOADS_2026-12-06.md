# OPORTAL public downloads

OPORTAL dev `dfbf700f` hosts fourteen legacy SDK source ZIPs under `/downloads/legacy-sdks/`. The source is STAR ODK pin `b3816fd31959d3b32103394d90890c6e4de33b16`. All fourteen hosted responses returned HTTP 200 and matched the verified local archives. The archives contain 45 tracked source or documentation files. Some original directories contain integration guides or plugin descriptors only. Package installation against their upstream dependencies was outside this download check.

For OIDE and HyperDrive Client, build an exact version through the existing component release workflow first. Once its release contains the expected platform assets, use Mirror public component release with the same version. Leave Publish unchecked to verify source reads and checksums. To publish through Global OASIS Release, select the component, choose its exact existing version and enable Mirror existing component assets. This copies only known installers and SHA256SUMS to public OASIS Releases. New private builds and public mirroring are separate runs. Public tags are `oide-vX.Y.Z` and `hyperdrive-client-vX.Y.Z`. Verify the public download before changing the portal installer links.

Global OASIS Release can also rebuild the fourteen legacy SDK ZIPs from its pinned STAR ODK source. Select Refresh legacy portal SDKs with Publish disabled to preview the file changes. Enable Publish only for a reviewed source revision. The job commits only the public legacy download folder and pushes normally to OPORTAL dev.

[The release SDK refresh preview](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47654485540) passed against the exact pinned STAR and portal sources. It rebuilt and rechecked the archive bytes without pushing to the portal.

The [postmerge Subscription usage protocol workflow](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47662085557) passed for Development commit `70606167d9`. This is the native subscription gate for the merge, separate from hosted Stripe Sandbox checkout and public download receipts.
