# Populated Eggs — implementation in progress

Native Core hatch now enforces stored IsHatchable before changing or saving an egg, returning EGG_NOT_HATCHABLE for collectibles. All four controller reads preserve native errors and reject missing result contracts; valid empty lists remain valid. The legacy test-data flag cannot fabricate successful egg reads. Routes, request/response types and owner scope unchanged. Real native/browser qualification pending; earlier empty-list acceptance retained. No shared Atlas operations, local outputs or owner action.
