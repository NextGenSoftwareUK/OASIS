# Isolated Wallet Refresh and Copy Address — 5 December 2026

Mike (GPT) used shipping OPORTAL dev `068b5d6c424a6264f4afa15208bdf0c170a7978a` on isolated WEB4 source `85d41ba799643d18dfaa9cf37343d6912069f531`. The browser created an owned wallet and independently read back the stored wallet. Refresh returned the same public address from the native wallet list. Copy Address acknowledged the write, and browser clipboard readback matched the exact stored public address. All five startup cleanup checks passed. [CI 47506750807](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47506750807).
