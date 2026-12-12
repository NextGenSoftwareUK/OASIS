# Conditional Subscription Admin controls

Mike (GPT) audited shipping OPORTAL dev `4691f125a5c96e47a0f581111a639a40fc824894`. The Admin script generates four Load more buttons from native continuation values. Invoice pagination was already tracked. This update adds the independently generated controls for Subscriptions, Usage and Audit.

The Outboxes table generates Requeue for an actual dead-letter record. That action opens a browser prompt for its reason, with a cancellation path. The native write, reason entry and cancellation are tracked separately. This audit adds six items without granting acceptance credit. [Shipping Admin source](https://github.com/NextGenSoftwareUK/OPORTAL-JS/blob/4691f125a5c96e47a0f581111a639a40fc824894/assets/js/subscription-admin-modal.js)
