# WEB4 scheduled retention for OPORTAL Data

[Isolated run 46475555413](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46475555413) verified the fix on WEB4 source 2e62e206c2c2855c25a8e1d6c6c7c61622776f82, immutable image digest sha256:15af14ae17d1fc6cc7e2ca7a97cd280482d6b36370e5818d1cf9cc1db9ddfb2d, OPORTAL d7495a525a95603c79c65a15b076a4359b1a33e2 and verifier 6f470421c78b92a3e3f08d5896e7ad1eba170b42.

After a successful conditional soft delete, [Core 099559b4](https://github.com/NextGenSoftwareUK/OASIS-API-Core/commit/099559b4e7f6b2784fae4ef626a5693075ab13d2) now notifies the existing worker when an originally live holon becomes a tombstone. In the isolated journey the avatar opted in through Settings, created two Data records, and submitted one conditional soft delete. The worker reported the target purged. Native MongoDB confirmed both exact records before the delete, then confirmed the scheduled audit entry and its removed-version count, the target absent, and the live control present.

Artifact 15405596623, 3819 bytes, SHA-256 41743b83fad7ff4129d704b9629cef0c7d0f2cf6a86e251b10221de17709a11e. All five cleanup checks passed. Shared Atlas was untouched. Hosted rollout and broader retention modes remain open.

## Railway development deployment

Railway reported WEB4 dev deployment 7eb38bd2-8190-4c4c-ab99-dfa5f2a82092 as successful for source cacaebffe18280ba10bcaa02d2f24001358a0845. Its Core gitlink and deployment manifest both specify the isolated-tested revision 099559b4e7f6b2784fae4ef626a5693075ab13d2. Deployment of the original integration commit 0be6b3af was removed. During the readback, the later deployment for 34928853 was queued. Its paired Core revision 91670b654577e883d1996e5c58922d8f34abb4ab descends from 099559b4 and retains byte-identical HolonManager-Tracking.cs. This readback establishes deployed source lineage. Verification of the live purge journey and staging and production remain open. No shared Atlas operation was issued.
