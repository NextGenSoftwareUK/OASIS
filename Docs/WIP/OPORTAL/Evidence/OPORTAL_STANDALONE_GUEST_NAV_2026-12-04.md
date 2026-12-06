# Hosted standalone guest activation and recovery navigation — 4 December 2026

Edge opened the public standalone routes on dev.oportal.oasisomniverse.one without activation or recovery tokens. Route and destination documents returned HTTP 200. Data API calls were blocked and no email was submitted.

| Page | Confirmed controls | Count |
| --- | --- | ---: |
| /activate.html | Open Set Your Password, OPORTAL HOME, Telegram community | 3 |
| /reset-password.html | Open Reset Your Password, OPORTAL HOME, Request a new password reset link opens Forgot Password, Telegram community | 4 |
| /avatar/verify-email/ | Open Verify your email, OPORTAL HOME, Return to portal, Telegram community | 4 |
| /avatar/forgot-password/ | Open Forgot your password, enter and read back an email input, Return to portal | 3 |

The forgot-password opening and input checks were repeated separately after the initial locator did not resolve. The resolved heading and exact input readback passed. Authenticated writes, email delivery, and real token use need separate isolated acceptance.
