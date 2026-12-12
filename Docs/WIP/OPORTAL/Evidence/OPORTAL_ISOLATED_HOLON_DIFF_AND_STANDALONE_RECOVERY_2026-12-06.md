# Isolated Holon Diff and standalone password recovery

Both native Holon Diff comparisons loaded the exact saved versions and verified seals using their stored IDs. The standalone forgot form now shows the native acknowledgement. The browser consumed the saved reset token, signed in with the new password, and confirmed WEB4 refused the old password. Holon Diff is 8/8, standalone forgot is 4/4, and deep links are 40/48. The inventory is 1619/2271 (669 isolated and 950 hosted). The Holon Diff table removes duplicate descriptions of the same input, selectors, Compare and Close.

- Holon Diff used portal `868f61042d4d3f148d06577eae95d89e1af3e3c7`, verifier `3a3efb30cd`, WEB5 `f6d4d602706b790aa9f33375253ed3bb29530644` and WEB4 `fbea95eb33b67bfa1dc11d6a2b6c15bc9a7d7717`. [Native CI 47585367944](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47585367944)
- Password recovery used portal `457ca9be098cd5557f3a55fddcd8bd56626c8c5a`, verifier `fc9f07ddd4` and WEB4 `85d41ba799643d18dfaa9cf37343d6912069f531`. The isolated standard WEB4 account reset used its own stored token. Hosted delivery verification remains a separate checklist item. [Native CI 47585615338](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47585615338)

Both artifacts confirm all five owned startup cleanup checks.
