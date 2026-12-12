# Checkout recovery while Stripe is unconfigured

The [isolated test](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/46294932971) passed with shipping WEB4 `afc5a0b31d` and OPORTAL `ba9951fc4e`. Checking the original attempt returned HTTP 503 and rendered the temporary-unavailability warning. No replacement payment, resume or cancel action appeared, and an independent GET found the same pending operation. Direct session status returned the same 503 code. Cancellation without a recorded session returned HTTP 409. The normal Close worked and all five cleanup checks passed.

Artifact 15323562148 (3894 bytes, `sha256:62e19c1df7182a98e7af9cc363442a51dffb8c2084376a3046f8776ccc18a1af`). The fixture used an isolated MongoDB journal and made no Stripe calls. Configured Stripe recovery and hosted acceptance remain open.
