# Founders dev test orders — 14 December 2026

Mike (GPT) verified hosted `/api/config` returned 200 with Stripe test mode enabled. Real Stripe Elements in headless Edge confirmed two test-card PaymentIntents, and Founders accepted both through `/api/verify-card-payment`. No live payment was attempted.

| Intended fixture | Founders dev order | Result |
| --- | --- | --- |
| Fresh link | `20d102b6-5e79-487f-addb-3cf423d64152` | Test payment verified. Issuance returned HTTP 500 before avatar registration or activation email. |
| Expired link | `c9622286-5c3c-46de-aa4a-f86739759f3a` | Test payment verified. Issuance returned HTTP 500 before avatar registration or activation email. |

Vercel deployment `dpl_4rNRH9bFy5oxTzuZhYTpLmZW2FTs` logged `OASIS auth failed: This avatar does not exist` for both requests. The service credentials selected by `OASIS_AVATAR_USERNAME_TEST` and `OASIS_AVATAR_PASSWORD_TEST` must resolve on `OASIS_API_URL_TEST` before retrying issuance.

Activation and expired-link resend remain 0/2. Source inspection of Founders dev `2f3f0d9` showed that resend returns a generic success when the old activation record is gone. End-to-end replacement email delivery remains unverified.
