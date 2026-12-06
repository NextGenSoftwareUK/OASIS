# Native Map Search button and Enter

Mike (GPT) ran shipping OPORTAL dev `4691f125a5c96e47a0f581111a639a40fc824894` against native packaged WEB4 `85d41ba799643d18dfaa9cf37343d6912069f531`. The browser opened the actual Search tab, entered the exact owned location name and clicked Search. The native response and rendered result matched the independently saved ID. With a distinct substring in the focused field, Enter triggered the native query again and rendered the same stored identity. The normal Close and all owned cleanup checks passed.

The four distinct controls are Search tab, Search locations field, Search submission by button, and Search submission by Enter. [Successful CI and MapRenderer receipt](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47615149114)
