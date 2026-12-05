# Isolated OPORTAL Karma Ledger and Inventory — 5 December 2026

Both runs used OPORTAL 6efba6bcc69269fb556b04f33dd233be8191cc45 in fresh browser contexts with isolated engines. The retained outcomes set passed and closePassed to true. The artifacts confirmed an internal network, graceful exit and all five cleanup checks.

| Run | Scope and real service identity | Verified behavior |
| --- | --- | --- |
| [Karma Ledger 47477546795](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47477546795) | Immutable WEB4 85d41ba799643d18dfaa9cf37343d6912069f531, image sha256:2b64988aade9e22b5ac981bf78c3d2527697a7f292f05a37242bf0fa4b28023e | Opened /karma-ledger, loaded the older page and compared all 51 records, applied and cleared the display filter, refreshed to show a newly persisted record and closed back to the portal. |
| [Inventory 47478307635](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47478307635) | Immutable WEB4 fbea95eb33b67bfa1dc11d6a2b6c15bc9a7d7717, image sha256:f5cca6cd4781834468545a5ec2e24e50e1d7a34e3f2511a5e7d8b1a8eda8cabb. WEB5 source f6d4d602706b790aa9f33375253ed3bb29530644 | Opened /inventory, read and refreshed an owned WEB4 item, closed its details, searched and refreshed the WEB5 catalogue with a persisted STARNET item, returned to My Items and closed back to the portal. |

The new tally includes two direct links and eight popup controls. Existing credits for opening and closing the popups and reading item details were retained. The catalogue's external asset-types link and alternate dismiss behavior remain open. These results are isolated, with hosted and device acceptance tracked separately.
