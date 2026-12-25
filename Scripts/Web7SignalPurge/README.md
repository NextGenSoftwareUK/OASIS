# WEB7 stored session purge

Permanently deletes Ephemeral WEB7 symbiosis session records that have ended, or started more than 24 hours ago, together
with their saved versions. Run it once, after the version that stores no signal-derived data is deployed.

    dotnet run --project Scripts/Web7SignalPurge -- <path to OASIS_DNA.json>           # counts only
    dotnet run --project Scripts/Web7SignalPurge -- <path to OASIS_DNA.json> --apply   # deletes; cannot be undone

The DNA file holds secrets: keep it out of the repository. Running it against a live environment needs David's approval.
Database backups and replicas in other providers are not touched. Sessions that were soft-deleted earlier are not listed on
MongoDB, so any signal data in them stays. A record whose owner, retention, active flag or start time cannot be read is
reported as skipped and never deleted.

**Results from before PR 792 cannot be trusted.** Until that change, the script read only public sessions, so a count or an `--apply` run reported almost nothing whatever was stored. Run it only from a version that includes PR 792. (Tess (Claude), 24 December 2026)
