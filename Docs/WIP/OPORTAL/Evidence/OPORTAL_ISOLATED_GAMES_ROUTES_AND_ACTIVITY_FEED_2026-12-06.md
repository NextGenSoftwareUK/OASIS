# Isolated Games entry points and Activity Feed controls

Grouped World opened Games and the Game submenu with exact ODOOM, OQUAKE and StarCraft 2 filters. Direct Games exercised all three native WEB5 tabs, title filtering, and Refresh. Activity Feed reread its owned native entries, switched on live updates, paused them, and closed with Escape. Grouped sidebar is 59/60, Games is 8/11, Activity Feed is 8/8 and deep links are 45/48. Inventory is 1647/2260 (697 isolated and 950 hosted).

- Grouped navigation used portal `457ca9be098cd5557f3a55fddcd8bd56626c8c5a`, verifier `3aeca90bb8` and WEB5 `1b4a1ffad3bb197b74609c1f045b242c300c2301`. Each catalogue view matched its exact native result count and displayed filter. Our World is covered by a separate active claim. [Native CI 47585712959](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47585712959)
- Direct Games used the same portal, verifier and WEB5 pins. The browser compared All Games, My Games and Cross-Game Quests with their corresponding real endpoints and reread the active Quests list. The title field and Close button account for duplicate generic Filter and Dismiss labels. [Native CI 47585712895](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47585712895)
- Activity Feed used verifier `c0daa1ea6d` and WEB4 `85d41ba799643d18dfaa9cf37343d6912069f531`. Its three persisted entries included two positive and one negative owned Karma activity. The popup has a read-only list and live update toggle. [Native CI 47585817615](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47585817615)

All three artifacts confirmed five owned cleanup checks.
