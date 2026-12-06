# Isolated Subscription Admin and OAPP Map routes

The authenticated /admin route opened as the owned Wizard and granted Bronze to the owned avatar. Its readback and isolated audit matched the saved grant. The /oapp-map route displayed an owned WEB5 application and returned its exact identity on Refresh. The browser also exercised Filter and Reset. Deep links are 39/48, OAPP Map is 6/11, and inventory is 1612/2276 (662 isolated and 950 hosted). The filter field represents the previously duplicated Filter dependency graph entry.

- Admin used portal `868f61042d4d3f148d06577eae95d89e1af3e3c7`, verifier `50897fba95` and WEB4 `85d41ba799643d18dfaa9cf37343d6912069f531`. The runtime granted the isolated plan directly and recorded the matching ownership, reason and expiration without a payment. [Native CI 47585023140](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47585023140)
- OAPP Map used portal `b1931838f3b0819d53b74338c881ab26950d5e7a`, verifier `84612c05eb` and WEB5 `89d03b27997a598d0adb36e9d161dd2753ee3b0b`. The native response included the same identity on a second load with relationships requested. [Native CI 47584110802](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47584110802)

Both artifacts confirm the five owned startup cleanup checks.
