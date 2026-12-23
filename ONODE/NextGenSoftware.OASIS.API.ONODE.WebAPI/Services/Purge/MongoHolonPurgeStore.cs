using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription.Ledger;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Purge
{
    /// <summary>One purge audit row: the insert-only record plus its own identity.</summary>
    public sealed class HolonPurgeAuditEntry : HolonPurgeAuditRecord
    {
        public string Id { get; set; } = Guid.NewGuid().ToString("D");
    }

    /// <summary>An avatar's own purge choice as stored (an empty choice is never stored).</summary>
    public sealed class AvatarPurgeChoiceRecord
    {
        public Guid AvatarId { get; set; }
        public bool? Enabled { get; set; }
        public int? Days { get; set; }
        public DateTime UpdatedUtc { get; set; }
    }

    /// <summary>
    /// Purge bookkeeping kept as holons (ledger kinds HolonPurge, HolonPurgeAudit, AvatarVersionPurge) in the environment's one
    /// database: HolonPurge (one small record per holon: schedule, hold, purged), HolonPurgeAudit (insert-only, no content) and
    /// AvatarVersionPurge (the per-avatar choice). The worker reads only HolonPurge, filtered on (Status, PurgeAfterUtc), and never
    /// the purged holons themselves. Every read-modify-write is one transaction with a revision check, so a legal hold set while
    /// the worker marks a holon purged (or a schedule refresh) is never overwritten by the other writer.
    /// </summary>
    public sealed class MongoHolonPurgeStore : IHolonPurgeStore
    {
        private readonly LedgerStore _ledger;
        public MongoHolonPurgeStore(LedgerStore ledger) { _ledger = ledger ?? throw new ArgumentNullException(nameof(ledger)); }

        private static string Key(Guid id) => id.ToString("D");

        public Task<HolonPurgeEntry> GetAsync(Guid holonId, CancellationToken c)
            => _ledger.RunAsync((s, ct) => s.GetAsync(LedgerKinds.HolonPurge, Key(holonId), ct), c);

        /// <summary>The entry to change: the stored one (tracked), or a new one inserted when the unit commits.</summary>
        private static async Task<HolonPurgeEntry> EntryAsync(LedgerSession s, Guid holonId, CancellationToken ct)
            => await s.GetOrCreateAsync(LedgerKinds.HolonPurge, Key(holonId), () => new HolonPurgeEntry { HolonId = holonId }, ct);

        public Task SchedulePendingAsync(HolonPurgeEntry e, CancellationToken c)
            => _ledger.RunAsync(async (s, ct) =>
            {
                // A legal hold already on the holon is kept: only the schedule fields are written.
                var entry = await EntryAsync(s, e.HolonId, ct);
                entry.Status = "pending";
                entry.OwnerAvatarId = e.OwnerAvatarId;
                entry.AppId = e.AppId;
                entry.DeletedDateUtc = e.DeletedDateUtc ?? DateTime.UtcNow;
                entry.PurgeAfterUtc = e.PurgeAfterUtc ?? DateTime.UtcNow;
                entry.CancelReason = null;
                s.Replace(LedgerKinds.HolonPurge, entry);
                return true;
            }, c);

        public Task CancelAsync(Guid holonId, string reason, CancellationToken c)
            => _ledger.RunAsync(async (s, ct) =>
            {
                // Only a pending purge can be cancelled; anything else is left exactly as it is.
                var entry = await s.GetAsync(LedgerKinds.HolonPurge, Key(holonId), ct);
                if (entry == null || entry.Status != "pending") return true;
                entry.Status = "cancelled";
                entry.CancelReason = reason ?? "";
                s.Replace(LedgerKinds.HolonPurge, entry);
                return true;
            }, c);

        public Task SetHoldAsync(Guid holonId, Guid ownerAvatarId, bool hold, string reason, Guid byAvatarId, DateTime nowUtc, CancellationToken c)
            => _ledger.RunAsync(async (s, ct) =>
            {
                var existing = await s.GetAsync(LedgerKinds.HolonPurge, Key(holonId), ct);
                var entry = existing ?? new HolonPurgeEntry { HolonId = holonId, OwnerAvatarId = ownerAvatarId, Status = "none" }; // owner and status only on insert
                entry.Hold = hold;
                entry.HoldReason = reason ?? "";
                entry.HoldByAvatarId = byAvatarId;
                entry.HoldAtUtc = nowUtc;
                if (existing == null) s.Insert(LedgerKinds.HolonPurge, entry); else s.Replace(LedgerKinds.HolonPurge, entry);
                return true;
            }, c);

        public async Task<IReadOnlyList<HolonPurgeEntry>> ListDueAsync(DateTime nowUtc, int limit, CancellationToken c)
        {
            var now = LedgerFields.Ticks(nowUtc);
            var take = Math.Clamp(limit, 1, LedgerSession.DefaultMaximumRows);
            return await _ledger.RunAsync((s, ct) => s.FindAsync(LedgerKinds.HolonPurge,
                row => CosmicQueryMetadata.Value<string>(row, LedgerKeys.Status) == "pending"
                    && CosmicQueryMetadata.Value<long>(row, LedgerKeys.PurgeAfterUtc) > 0
                    && CosmicQueryMetadata.Value<long>(row, LedgerKeys.PurgeAfterUtc) <= now,
                q => q.OrderBy(row => CosmicQueryMetadata.Value<long>(row, LedgerKeys.PurgeAfterUtc))
                      .ThenBy(row => CosmicQueryMetadata.Value<string>(row, LedgerKeys.Id)).Take(take),
                take, false, ct), c);
        }

        public Task MarkPurgedAsync(Guid holonId, Guid ownerAvatarId, DateTime purgedAtUtc, int versionsRemoved, CancellationToken c)
            => _ledger.RunAsync(async (s, ct) =>
            {
                var entry = await EntryAsync(s, holonId, ct);
                entry.Status = "purged";
                entry.PurgedAtUtc = purgedAtUtc;
                entry.VersionsRemoved = versionsRemoved;
                entry.OwnerAvatarId = ownerAvatarId;
                entry.PurgeAfterUtc = null;
                s.Replace(LedgerKinds.HolonPurge, entry);
                return true;
            }, c);

        public Task WriteAuditAsync(HolonPurgeAuditRecord r, CancellationToken c)
            => _ledger.RunAsync((s, ct) =>
            {
                s.Insert(LedgerKinds.HolonPurgeAudit, new HolonPurgeAuditEntry
                {
                    HolonId = r.HolonId, PurgedAtUtc = r.PurgedAtUtc, ByAvatarId = r.ByAvatarId, Trigger = r.Trigger ?? "", AppId = r.AppId,
                    VersionsRemoved = r.VersionsRemoved, StoresPurged = r.StoresPurged ?? new List<string>(), StoresNotPurged = r.StoresNotPurged ?? new List<string>()
                });
                return Task.FromResult(true);
            }, c);

        private static PurgeChoice ToChoice(AvatarPurgeChoiceRecord d) => new PurgeChoice { Enabled = d.Enabled, Days = d.Days };

        public async Task<IReadOnlyDictionary<Guid, PurgeChoice>> ListAvatarChoicesAsync(CancellationToken c)
        {
            var records = new List<AvatarPurgeChoiceRecord>();
            await _ledger.RunAsync(async (s, ct) =>
            {
                records.Clear(); // a re-run starts from scratch
                await foreach (var record in s.StreamAsync(LedgerKinds.AvatarVersionPurge, null,
                    q => q.OrderBy(row => CosmicQueryMetadata.Value<string>(row, LedgerKeys.Id)), 500, ct))
                    records.Add(record);
                return true;
            }, c);
            return records.ToDictionary(d => d.AvatarId, ToChoice);
        }

        public async Task<PurgeChoice> GetAvatarChoiceAsync(Guid avatarId, CancellationToken c)
        {
            var d = await _ledger.RunAsync((s, ct) => s.GetAsync(LedgerKinds.AvatarVersionPurge, Key(avatarId), ct), c);
            return d == null ? new PurgeChoice() : ToChoice(d);
        }

        public Task SetAvatarChoiceAsync(Guid avatarId, PurgeChoice choice, CancellationToken c)
            => _ledger.RunAsync(async (s, ct) =>
            {
                var existing = await s.GetAsync(LedgerKinds.AvatarVersionPurge, Key(avatarId), ct);
                if (choice == null || choice.IsEmpty)
                {
                    if (existing != null) s.Delete(LedgerKinds.AvatarVersionPurge, existing);
                    return true;
                }
                // Fresh document: only the fields the avatar chose are stored; the rest inherit.
                await s.PutAsync(LedgerKinds.AvatarVersionPurge, new AvatarPurgeChoiceRecord
                { AvatarId = avatarId, Enabled = choice.Enabled, Days = choice.Days, UpdatedUtc = DateTime.UtcNow }, ct);
                return true;
            }, c);
    }
}
