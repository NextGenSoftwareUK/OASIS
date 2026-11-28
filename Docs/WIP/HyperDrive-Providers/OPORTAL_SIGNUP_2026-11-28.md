# Standard signup and email verification — in progress

The standard verification page now requires the API’s explicit successful bool acknowledgement before showing Email verified. A200response with missing acknowledgement cannot become success. Portal-home links use /portal.html and its current API-config cache key. Existing signup payload/HTTP routes unchanged.

One real UI signup/standard verification/login through the existing email-disabled isolated Startup is being prepared; no email delivery or Founder activation/key acceptance. Public form-validation proof is retained, not replayed as a fresh native gate. No local install/output/shared backend or owner action.

Native fixture serves actual tracked directory index files and uses the backend-generated /avatar/verify-email path, preserving response bodies and real filesystem bounds. No Founder activation path or synthetic registration/token.

First46180044811stopped before any API request while looking for a visible initial signup link. The actual guest path is Beam In then Sign Up inside that dialog, matching the already accepted public navigation. New native fixture now follows that path; no product navigation rewrite or old public-suite replay.

Second46180624720reached owned form fields but no API request. Existing public tests force the custom checkbox input; the native flow now clicks its visible associated consent label and checks the resulting real input state, matching user interaction instead of forcing a hidden target. Only the new signup flow is retried.
