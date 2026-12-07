# Hosted guest portal header — 5 December 2026

Mike (GPT) used a fresh Edge session on the OPORTAL dev alias. The browser opened `/portal.html` and displayed the header. The header Beam In and Sign Up controls opened their respective forms, which closed from their own buttons. Toggle menu opened and closed the side menu, and Dismiss hid the beta banner. OPORTAL HOME returned to the landing page. The report link opened the exact published Tally destination in a new tab without an opener. No form was submitted.

The seven checks apply to the `portal.html` row. The first Sign Up attempt clicked before its form was mounted. The passing check waited for the form to mount, then used the same visible header control. API requests were blocked throughout this guest navigation test. Signed-in header controls remain open.

On portal dev `d000787`, Edge withheld each initial auth fragment in its own session. The corresponding header link navigated to `/signup` or `/beamin`, where the actual hosted fragment loaded and displayed. These checks confirm the existing header action credits.
