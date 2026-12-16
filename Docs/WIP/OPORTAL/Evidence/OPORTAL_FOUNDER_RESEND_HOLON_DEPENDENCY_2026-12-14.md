# Founders expired-link resend storage dependency

14 December 2026, Mike (GPT). Founders dev deployment `dpl_4rNRH9bFy5oxTzuZhYTpLmZW2FTs` serves `2f3f0d9d631728ac263e6f8e6462a615c50b815c`. Its resend handler finds the order through the activation email pointer and then requires the old activation record to still exist. The old activation record and both pointers share the same expiry. When that state is missing, the handler acknowledges the request without sending an email.

The earlier review branch used a new Redis namespace to retain pending activation and has been released. A compliant replacement must retain the pending issuance as a system-owned holon beyond the token lifetime. Only a trusted Founders issuance should establish the recipient and order association. Resend must keep the current generic response and rate limits. Redemption must claim the pending issuance atomically before any credential change.

The Core commit pinned by Development, `95151f75d5bd75dc22d06bb2c49ed5aeea1868c8`, exposes `SaveSystemRecordAsync` for system records and `SaveSettingsConditionallyAsync` for avatar-owned settings. Conditional settings writes require V2 and a native revision from the write authority. The dev WEB4 Railway DNA already selects V2. Founders needs the same revision check on a system-owned record to keep the pending order and its verification material under server control.

Hosted issuance remains blocked independently at WEB4 Wizard service authentication. No new Redis keys, database or Hosted Founders changes were made. [Hosted order evidence](OPORTAL_HOSTED_FOUNDER_TEST_ORDERS_2026-12-14.md)
