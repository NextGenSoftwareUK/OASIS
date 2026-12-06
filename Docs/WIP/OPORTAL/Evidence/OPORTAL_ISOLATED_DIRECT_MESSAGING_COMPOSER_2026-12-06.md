# Isolated native Direct Messages composer and conversation list — 6 December 2026

Mike (GPT) qualified the shipping direct composer in OPORTAL dev `a4e50c12acb66feb74a92d4c7bdc0ae49c23060b` against packaged native WEB4 `85d41ba799643d18dfaa9cf37343d6912069f531`. The browser entered the owned recipient, clicked Chat, entered the message, clicked Send and independently matched the exact native message ID, author, recipient and content from the recipient account. At a 390 × 844 browser viewport it clicked Back to conversations and reopened the same stored thread. The popup closed and all cleanup checks passed.

The visible Back control replaces the old direct-message history entry. The shipped view exposes Retry on failed messages and has no separate direct-history paging button. Live Chat retains its native Load older chat messages and one Send button. [Native browser receipts](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/47603092220)
