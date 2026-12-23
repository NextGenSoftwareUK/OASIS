using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription.Ledger;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.DNA;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Seal
{
    /// <summary>
    /// Node-side policy for sealed holon history. Answers from memory only (never the database), so the save path pays nothing.
    /// A save is sealed when the master switch and key are present AND (the holon owner's switch is on OR the calling app's switch is on).
    /// </summary>
    public sealed class HolonSealPolicy : IHolonSealPolicy
    {
        private readonly Func<HolonSealSettings> _settings;
        private readonly HolonSealSwitches _switches = new HolonSealSwitches();

        public HolonSealPolicy(Func<HolonSealSettings> settings) { _settings = settings ?? throw new ArgumentNullException(nameof(settings)); }

        public HolonSealSettings Settings => _settings() ?? new HolonSealSettings();
        public bool MasterEnabled => Settings.Enabled;
        public bool HasKey => SigningKey?.IsUsable == true;
        public bool IsAvailable => MasterEnabled && HasKey;

        public HolonSealKey SigningKey { get { var s = Settings; return new HolonSealKey(s.KeyId, s.Key); } }

        public HolonSealKey FindKey(string keyId)
        {
            var s = Settings;
            if (string.IsNullOrEmpty(keyId)) return null;
            if (string.Equals(keyId, s.KeyId, StringComparison.Ordinal)) return new HolonSealKey(s.KeyId, s.Key);
            return s.RetiredKeys != null && s.RetiredKeys.TryGetValue(keyId, out var secret) ? new HolonSealKey(keyId, secret) : null;
        }

        public bool ShouldSeal(Guid ownerAvatarId, string appId)
        {
            if (!IsAvailable) return false;
            return _switches.IsEnabled(ownerAvatarId, appId);
        }

        public long SwitchRevision => _switches.Revision;
        public bool TryReplaceSwitches(long revision, IEnumerable<Guid> owners, IEnumerable<string> apps)
            => _switches.TryReplace(revision, owners, apps);
        public bool OwnerSwitch(Guid avatarId) => _switches.OwnerEnabled(avatarId);
        public bool AppSwitch(string appId) => _switches.AppEnabled(appId);
        public void SetOwner(Guid avatarId, bool enabled) => _switches.SetOwner(avatarId, enabled);
        public void ReplaceOwners(IEnumerable<Guid> avatars) => _switches.ReplaceOwners(avatars);
        public void ReplaceApps(IEnumerable<string> appIds) => _switches.ReplaceApps(appIds);
    }

    public interface IHolonSealStore
    {
        Task<bool> GetAsync(Guid avatarId, CancellationToken c);
        Task SetAsync(Guid avatarId, bool enabled, CancellationToken c);
        Task<IReadOnlyList<Guid>> ListEnabledAsync(CancellationToken c);
    }

    /// <summary>An avatar's sealed-history switch as stored. No record = off.</summary>
    public sealed class AvatarHolonSealRecord
    {
        public Guid AvatarId { get; set; }
        public bool Enabled { get; set; }
        public DateTime UpdatedUtc { get; set; }
    }

    /// <summary>The per-avatar switch, kept server-side as holons (ledger kind AvatarHolonSeal) in the environment's one database. Default off: no record = off.</summary>
    public sealed class MongoHolonSealStore : IHolonSealStore
    {
        private readonly LedgerStore _ledger;
        public MongoHolonSealStore(LedgerStore ledger) { _ledger = ledger ?? throw new ArgumentNullException(nameof(ledger)); }

        private static string Key(Guid id) => id.ToString("D");

        public async Task<bool> GetAsync(Guid avatarId, CancellationToken c)
        {
            var d = await _ledger.RunAsync((s, ct) => s.GetAsync(LedgerKinds.AvatarHolonSeal, Key(avatarId), ct), c);
            return d != null && d.Enabled;
        }

        public Task SetAsync(Guid avatarId, bool enabled, CancellationToken c)
            => _ledger.RunAsync(async (s, ct) =>
            {
                await s.PutAsync(LedgerKinds.AvatarHolonSeal, new AvatarHolonSealRecord { AvatarId = avatarId, Enabled = enabled, UpdatedUtc = DateTime.UtcNow }, ct);
                return true;
            }, c);

        public async Task<IReadOnlyList<Guid>> ListEnabledAsync(CancellationToken c)
        {
            var enabled = new List<Guid>();
            await _ledger.RunAsync(async (s, ct) =>
            {
                enabled.Clear(); // a re-run starts from scratch
                await foreach (var record in s.StreamAsync(LedgerKinds.AvatarHolonSeal,
                    row => CosmicQueryMetadata.Value<bool>(row, LedgerKeys.Enabled),
                    q => q.OrderBy(row => CosmicQueryMetadata.Value<string>(row, LedgerKeys.Id)), 500, ct))
                    enabled.Add(record.AvatarId);
                return true;
            }, c);
            return enabled;
        }
    }
}
