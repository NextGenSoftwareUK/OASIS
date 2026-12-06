# Native My Subscription list Retry — 6 December 2026

Mike (GPT) used portal dev `387586a0a927ebfa93c1ccab180caadd73ae4027`, verifier `9438f27981` and packaged WEB4 `85d41ba799643d18dfaa9cf37343d6912069f531`. My Subscription received an actual HTTP 429 in the disposable native rate window. The shipping Retry subscriptions button reissued the authorized read after the window, returned exactly the original owned Free plan ID and status, and rendered the same active plan. Close and all five cleanup checks passed. [Native CI](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47611249205)
