# NextGen Software WEB4 OASIS API Holochain OASIS Provider

WEB4 OASIS API Holochain OASIS Provider is one of the many WEB2/WEB3 providers that plug in and integtate into the OASIS.

The wraps around the [HoloNET .NET/Unity Client](https://github.com/holochain-open-dev/holochain-client-csharp).

Initial Release targeting OASIS API v2.3.1 (Current LIVE REST version): \
https://api.oasisweb4.one

Full documentation and source code can be found here: \
https://github.com/NextGenSoftwareUK/Our-World-OASIS-API-HoloNET-HoloUnity-And-.NET-HDK

Make sure you check out the Overview and Benefits Of Building On The WEB 4 OASIS API sections above! :) Thank you!
## Network of a hosted conductor

`OASIS.StorageProviders.HoloOASIS.HostedConductorNetwork` applies only to a conductor an OASIS host starts itself (WEB4 on demand).

| Value | Meaning |
|---|---|
| `Offline` (default, also when the key is absent) | Bootstrap and relay are Holochain's own server, started on the same computer and reachable only there. The conductor does not look for other peers. |
| `Public` | Holochain's public bootstrap and relay servers, so the conductor can reach other peers. |

Conductors you run yourself keep whatever network their own configuration gives them.

## WEB4's hosted conductor keeps saved data

The conductor's state is wiped at a start only while `/data/COSMIC/HoloOasisCql/state-kind` says `teaching-only`. The first other save or delete through HoloOASIS changes it to `holds-data` before anything is written; if that cannot be recorded, the change is refused. State with no such record is kept. Opening kept state can take several minutes, and the status says so.
