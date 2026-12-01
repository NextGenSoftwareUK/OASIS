# OPORTAL OAPP Map native browser verification

[Run 46513782124](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46513782124) passed for OPORTAL 9337c08057c035030f04b9dc581e1bc12916405f, verifier 2e39fd999d2b7df96e06ba04aad0ea63bd44e453 and immutable WEB4 source 85d41ba799643d18dfaa9cf37343d6912069f531.

The isolated journey saved an owned OAPP and a canonical child via the actual WEB5 API. From the signed-in page, it opened the production map and verified the read returned the exact child. Both labels and a rendered graph edge appeared, and the popup closed. The first attempt, 46511237161, stopped during direct navigation and received no acceptance credit.

Artifact 15424601746 confirms the actual WEB4/WEB5 browser journey and all five cleanup checks: owned containers and network absent, ephemeral volumes deleted, WEB5 process stopped, and temporary WEB5 configuration absent. The artifact was inspected in memory. Hosted acceptance remains open for this popup.

## Later portal changes

- OPORTAL dev 8ec56514 clears the filter, status and viewport when the signed-in account changes. The focused login check failed on the previous revision and passed on 8ec56514.
- OPORTAL dev 4b6c2554 retains descendant relationships from separate entries for the same record ID. The focused traversal check verified three nodes with unique IDs and three preserved edges, including a back edge. The previous revision dropped the leaf.
- [Keyboard run 46515813149](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46515813149) passed on the earlier 9337c080 portal revision. Enter and Space opened the exact saved child and parent and showed their related IDs. Artifact 15426181978 confirmed all five cleanup checks.
- OPORTAL dev 04b53a44 preserves the ancestor path when filtering. A focused check retained the expected two edges and excluded an unrelated branch. Browser run 46517027733 passed on this revision, keeping the saved parent and edge visible. Artifact 15424709294 has five successful cleanup checks.
- Browser run 46518706892 passed on 04b53a44. With one real WEB5 graph response held, the avatar renewed and the second read rendered the saved child. Artifact 15427071294 has five successful cleanup checks.
