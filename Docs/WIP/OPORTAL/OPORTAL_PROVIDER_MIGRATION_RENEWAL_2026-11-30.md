# Isolated OPORTAL Provider Migration after renewal

[Run 46534011123](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46534011123) passed on OPORTAL dd1efab7d6ec434f27de05d9c35d8b07b5b84fd5 with verifier d17ad854e7a2e4f518f4d8d55733c7441ae1ff9e and isolated WEB4 source fbea95eb33b67bfa1dc11d6a2b6c15bc9a7d7717.

The owned Wizard requested one copy of an isolated MongoDB holon graph to SQLite. The test held the real copy acknowledgement during renewal, verified the acknowledgement in the portal, and read the exact parent and child from SQLite. Normal popup closure and all five owned cleanup checks passed. Artifact 15433153867 was inspected in memory. No shared Atlas or hosted migration was used. Account-change clearing has focused verification; hosted copy remains open.
