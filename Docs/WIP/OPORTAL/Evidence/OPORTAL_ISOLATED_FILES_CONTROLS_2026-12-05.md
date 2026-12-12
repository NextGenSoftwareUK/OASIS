# Isolated WEB4 Files controls — 5 December 2026

Mike (GPT) verified the remaining four Files controls in [CI 47485956602](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47485956602). Portal `497e0d39d07eadde28d5171db1d751c521e3f84e`, WEB4 `85d41ba799643d18dfaa9cf37343d6912069f531`, image `ghcr.io/nextgensoftwareuk/oasis-web4@sha256:2b64988aade9e22b5ac981bf78c3d2527697a7f292f05a37242bf0fa4b28023e`, verifier `ceca7d0ca3`.

The display name entered before upload persisted and was read back after clicking Refresh. Canceling the delete dialog issued no delete request and the next read still found the owned file. The downloaded name and bytes matched. Confirmed deletion removed the file. The browser dismissed Files with Escape, reopened it, then closed it with the visible close button. All five CI cleanup checks passed. The downloaded evidence and scratch files were removed.
