# Isolated Settings recovery and subscription handoffs — 2026-12-06

The shipping Settings panel opened the Terms of Service in a new tab. Send Password Reset Email returned a successful native WEB4 acknowledgement and generated a fresh expiry-bound reset token in the job-owned avatar’s persistent record. The browser displayed the acknowledgement. This isolated fixture verifies issuance with email delivery disabled. The Security panel also opened My Subscriptions and Usage via the two actual handoff controls and loaded native WEB4 results, including the exact usage request count.

Portal `a1ea2c615e8eae30227bd696c85c82f0faf434ec`, WEB4 source `85d41ba799643d18dfaa9cf37343d6912069f531`, verifier `8b8eb07892`. All five owned cleanup checks passed. [Native browser CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47593852659)

Delivery transport follow-up. The shipping native WEB4 runtime uses the Resend API client. The current isolated verifier explicitly disables email. The SMTP sender in the .NET Standard variant does not drive this runtime. A passing delivery check needs an isolated native runtime with a verified sender and confined Resend key, an owned recipient inbox, and the approved portal return URL. The browser must open the link recovered from the real email. A standalone SMTP container would leave the native Resend transport untested.
