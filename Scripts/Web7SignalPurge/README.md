# WEB7 stored session purge

Permanently deletes Ephemeral WEB7 symbiosis session records that have ended, or started more than 24 hours ago, together
with their saved versions. Run it once, after the version that stores no signal-derived data is deployed.

    dotnet run --project Scripts/Web7SignalPurge -- <path to OASIS_DNA.json>           # counts only
    dotnet run --project Scripts/Web7SignalPurge -- <path to OASIS_DNA.json> --apply   # deletes; cannot be undone

The DNA file holds secrets: keep it out of the repository. Running it against a live environment needs David's approval.
Database backups and replicas in other providers are not touched.
