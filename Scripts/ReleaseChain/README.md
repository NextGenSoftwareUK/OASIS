# Release chain

Production releases are one chain: each step contains the one before it. Before a production batch is called final, do
both of these and send the output with the commits.

1. **It contains what is running.** For each service deployed, with the commit that service runs now as `<previous>`:

       python Scripts/ReleaseChain/check_release_chain.py <previous> <next>

2. **The pushed commit builds and passes on its own.** Never accept a run from the folder the work was done in:

       python Scripts/ReleaseChain/with_fresh_checkout.py <next> -- bash <your test script>

   The script runs from the root of a new checkout with its submodules, which is removed afterwards. Under Git Bash,
   take the build slot first so that it wraps the whole call.

Tests: `python -m unittest discover -s Scripts/ReleaseChain`
