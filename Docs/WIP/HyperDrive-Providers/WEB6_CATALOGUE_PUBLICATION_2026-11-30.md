# WEB6 catalogue publication

Core `67272635b207c33a038e6d0a76e81302fcdac522` and WEB6 `7abec838425936bf091c8c9b79323c51af4368cd` were built with paired manifest and gitlinks in `ca7ab63e2a2d73690cf077cdad29c36c12dcee71`. The [isolated SQLite run](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46364189266) verified native revision enforcement, rejection of a delayed write, durable winner readback and no rejected history entry. Owned build outputs were cleaned. The previous [fixture failure](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46363448383) happened during provider registration before either write.

The new Startup harness is wired for two concurrent shipping WEB6 containers plus a fresh reader. It requires CI packaging of the paired WEB6 image, a compatible pinned WEB4 package, and the owned internal Mongo fixture. It has not yet run. Multi-host runtime publication, hosted rollout, live price propagation and the remaining subscription gates remain open.
