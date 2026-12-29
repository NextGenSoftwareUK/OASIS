using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Serialization;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage
{
    // Secondary index keys, so filtered lookups read only matching records:
    //   index-meta/{hash(key,value)}/{holonId}, index-owner/{avatarId}/{holonId},
    //   index-token/{kind}/{hash(token)}/{avatarId}, index-type/{holonType}/{holonId} (typed holons only),
    //   index-history/{meta|type|parent}/.../{holonId} (values a holon no longer has but an archived version does),
    //   index-state/{holon-2|avatar} (the index-complete marker).
    // Values are hashed so no metadata, token or wallet key appears in a key name. A save writes new entries before the
    // record, so an entry can be stale but never missing; every lookup re-reads the record and re-checks it.
    public abstract partial class KeyValueStorageProviderBase
    {
        private readonly ConcurrentDictionary<string, bool> _completeIndexes = new ConcurrentDictionary<string, bool>();

        // The holon marker is at revision 2 (type and history entries), so a store indexed before them is indexed again.
        private string IndexStateKey(string family) => $"{KeyPrefix}index-state/{(family == "holon" ? "holon-2" : family)}";

        private static string IndexHash(string value)
        {
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(value)), 0, 16).Replace("-", "").ToLowerInvariant();
        }

        private string MetaIndexPrefix(string key, string value)
            => $"{KeyPrefix}index-meta/{IndexHash(key + "\0" + (value == null ? "null" : "=" + value))}/";

        private string OwnerIndexPrefix(Guid avatarId) => $"{KeyPrefix}index-owner/{avatarId:N}/";

        private string TokenIndexPrefix(string kind, string token) => $"{KeyPrefix}index-token/{kind}/{IndexHash(token)}/";

        private string TypeIndexPrefix(HolonType type) => $"{KeyPrefix}index-type/{(int)type}/";

        // Untyped holons carry no type entry: asking for them, like asking for all holons, reads the collection.
        private static bool IsTypeIndexed(HolonType type) => type != HolonType.Default && type != HolonType.All;

        // The history form of an index-meta/ or index-type/ key or prefix.
        private string HistoryForm(string key) => $"{KeyPrefix}index-history/{key.Substring(KeyPrefix.Length + "index-".Length)}";

        private string ParentHistoryPrefix(Guid parentId) => $"{KeyPrefix}index-history/parent/{parentId:N}/";

        // The history entries a holon needs for a state it had (former) and no longer has (current).
        private IEnumerable<string> HolonHistoryKeys(IHolon former, IHolon current)
        {
            if (former == null || Backend.IsReadOnly) yield break;
            var meta = $"{KeyPrefix}index-meta/";
            var type = $"{KeyPrefix}index-type/";
            foreach (var key in HolonIndexKeys(former).Except(HolonIndexKeys(current)))
                if (key.StartsWith(meta, StringComparison.Ordinal) || key.StartsWith(type, StringComparison.Ordinal))
                    yield return HistoryForm(key);
            if (former.ParentHolonId != Guid.Empty && former.ParentHolonId != current?.ParentHolonId)
                yield return ParentHistoryPrefix(former.ParentHolonId) + former.Id.ToString("N");
        }

        // Every history entry that the archived versions of a holon can have written. Read before the archives are removed. A value
        // that later returned to the current one has an entry too, so archives are not compared with the current record.
        private async Task<HashSet<string>> ArchivedHistoryKeysAsync(string recordKey)
        {
            var keys = new HashSet<string>(StringComparer.Ordinal);
            foreach (var archive in await Backend.ListKeysAsync(VersionPrefix(recordKey)))
                keys.UnionWith(HolonHistoryKeys(await ReadAsync<IHolon>(archive), null));
            return keys;
        }

        private HashSet<string> HolonIndexKeys(IHolon holon)
        {
            var keys = new HashSet<string>(StringComparer.Ordinal);
            if (holon == null || Backend.IsReadOnly) return keys;
            // Index the value as a later read will see it, not as the caller's runtime type.
            var stored = OasisJson.Deserialize<IHolon>(OasisJson.Serialize(holon));
            var id = stored.Id.ToString("N");
            if (stored.CreatedByAvatarId != Guid.Empty) keys.Add(OwnerIndexPrefix(stored.CreatedByAvatarId) + id);
            if (IsTypeIndexed(stored.HolonType)) keys.Add(TypeIndexPrefix(stored.HolonType) + id);
            if (stored.MetaData != null)
                foreach (var pair in stored.MetaData)
                    keys.Add(MetaIndexPrefix(pair.Key, StoredRecordSearch.MetadataValueText(pair.Value)) + id);
            return keys;
        }

        private HashSet<string> AvatarIndexKeys(IAvatar avatar)
        {
            var keys = new HashSet<string>(StringComparer.Ordinal);
            if (avatar == null || Backend.IsReadOnly) return keys;
            var id = avatar.Id.ToString("N");
            void Add(string kind, string token)
            {
                if (!string.IsNullOrWhiteSpace(token)) keys.Add(TokenIndexPrefix(kind, token) + id);
            }
            Add("verify", avatar.VerificationToken);
            Add("reset", avatar.ResetToken);
            if (avatar.RefreshTokens != null)
                foreach (var refresh in avatar.RefreshTokens) Add("refresh", refresh?.Token);
            if (avatar.ProviderWallets != null)
                foreach (var wallets in avatar.ProviderWallets.Values)
                    if (wallets != null)
                        foreach (var wallet in wallets)
                        {
                            Add("public", wallet?.PublicKey);
                            Add("private", wallet?.PrivateKey);
                        }
            return keys;
        }

        // Index entries are derived data, so they are not reported as acknowledged record mutations.
        private async Task PutIndexEntriesAsync(IEnumerable<string> keys)
        {
            foreach (var key in keys) await Backend.PutAsync(key, IdFromKey(key).ToString());
        }

        // A conditional backend never removes a key natively (S3 writes a tombstone), so entries are retired the same way
        // as the records' other links.
        private async Task DeleteIndexEntriesAsync(IEnumerable<string> keys)
        {
            var conditional = Backend as IConditionalKeyValueBackend;
            foreach (var key in keys)
            {
                if (conditional == null) { await Backend.DeleteAsync(key); continue; }
                var observed = await ReadOwnedIndexAsync(conditional, key, IdFromKey(key));
                if (observed != null) await conditional.DeleteUnchangedAsync(key, observed.Revision);
            }
        }

        /// <summary>
        /// Writes the index entries for every stored avatar and holon and marks the indexes complete. Activation does this
        /// once for a store that has no marker. Run it again after any writer of an older version has saved to the store.
        /// It reads every record and writes one key per indexed value.
        /// </summary>
        public async Task<OASISResult<bool>> RebuildSecondaryIndexesAsync()
        {
            try
            {
                if (Backend.IsReadOnly) return Fail<bool>("This store is read-only and keeps no secondary indexes.");
                var unreadable = await BuildIndexAsync<IHolon>("holon", HolonIndexKeys, BuildHolonHistoryAsync)
                    + await BuildIndexAsync<IAvatar>("avatar", AvatarIndexKeys);
                if (unreadable > 0)
                    return Fail<bool>($"{unreadable} records could not be read, so the indexes are not complete.");
                return Ok(true, $"{Name} secondary indexes rebuilt.");
            }
            catch (Exception ex) { return Fail<bool>($"Error rebuilding secondary indexes: {ex.Message}", ex); }
        }

        // Returns how many records could not be read. The marker is written only when there are none; until then lookups
        // of that family read the collection, which reports the unreadable records itself.
        private async Task<int> BuildIndexAsync<T>(string family, Func<T, HashSet<string>> entries,
            Func<List<T>, List<string>, Task> history = null) where T : class, IHolonBase
        {
            var keys = await Backend.ListKeysAsync($"{KeyPrefix}{family}/");
            var failures = new List<string>();
            var records = await ReadAllAsync<T>(keys, continueOnError: true, failures: failures);
            foreach (var record in records)
                await PutIndexEntriesAsync(entries(record));
            if (history != null) await history(records, failures);
            if (failures.Count == 0)
            {
                await Backend.PutAsync(IndexStateKey(family), "1");
                _completeIndexes[family] = true;
            }
            return failures.Count;
        }

        // Indexes the former values and parents held by the archived versions of every stored holon.
        private async Task BuildHolonHistoryAsync(List<IHolon> records, List<string> failures)
        {
            var current = records.ToDictionary(record => record.Id);
            var written = new HashSet<string>(StringComparer.Ordinal);
            foreach (var key in await Backend.ListKeysAsync($"{KeyPrefix}version/holon/"))
            {
                IHolon archive;
                try { archive = await ReadAsync<IHolon>(key); }
                catch (Exception ex) when (ex is not OperationCanceledException && ex is not OutOfMemoryException)
                {
                    failures.Add($"{key} ({ex.GetType().Name})");
                    continue;
                }
                if (archive == null || !current.TryGetValue(archive.Id, out var record)) continue;
                await PutIndexEntriesAsync(HolonHistoryKeys(archive, record).Where(written.Add).ToList());
            }
        }

        // Activation is where the indexes are established; lookups never write. A provider that verifies its store itself
        // instead of calling the base activation must call this.
        protected async Task EnsureSecondaryIndexesAsync()
        {
            if (Backend.IsReadOnly) return;
            await EnsureIndexAsync<IHolon>("holon", HolonIndexKeys, BuildHolonHistoryAsync);
            await EnsureIndexAsync<IAvatar>("avatar", AvatarIndexKeys);
        }

        private async Task EnsureIndexAsync<T>(string family, Func<T, HashSet<string>> entries,
            Func<List<T>, List<string>, Task> history = null) where T : class, IHolonBase
        {
            // A store with no records of a family is complete by construction (every save writes its entries), so
            // activating one writes nothing.
            if (await Backend.GetAsync(IndexStateKey(family)) != null
                || (await Backend.ListKeysAsync($"{KeyPrefix}{family}/")).Count == 0) _completeIndexes[family] = true;
            else await BuildIndexAsync(family, entries, history);
        }

        private bool IsIndexed(string family) => _completeIndexes.ContainsKey(family);

        // A writable store that was never activated has no established index. A filtered lookup then fails rather than
        // silently reading the whole collection. A read-only store keeps no index, and an activated store whose index
        // could not be completed reads the collection so that the unreadable records are reported.
        private string FilteredLookupRefusal(string family)
            => IsIndexed(family) || IsProviderActivated || Backend.IsReadOnly ? null
                : $"{Name} must be activated before a filtered lookup: activation establishes its secondary indexes.";

        // With history, each index-meta/ or index-type/ prefix also yields the holons that only had that value before.
        private async Task<IEnumerable<string>> IndexedHolonKeysAsync(IReadOnlyList<string> prefixes, bool all, bool history = false)
        {
            HashSet<Guid> selected = null;
            foreach (var prefix in prefixes)
            {
                var ids = (await Backend.ListKeysAsync(prefix)).Select(IdFromKey);
                if (history) ids = ids.Concat((await Backend.ListKeysAsync(HistoryForm(prefix))).Select(IdFromKey)).ToList();
                if (selected == null) selected = new HashSet<Guid>(ids);
                else if (all) selected.IntersectWith(ids);
                else selected.UnionWith(ids);
            }
            return (selected ?? new HashSet<Guid>()).OrderBy(id => id).Select(HolonKey).ToList();
        }

        private async Task<OASISResult<IEnumerable<IAvatar>>> LoadCredentialCandidatesAsync(string kind, string token, int version)
        {
            var refusal = FilteredLookupRefusal("avatar");
            if (refusal != null) return Fail<IEnumerable<IAvatar>>(refusal);
            // A read-only store, or one whose index could not be completed, reads the collection.
            if (!IsIndexed("avatar")) return await LoadAvatarsForCredentialSelectionAsync(version);
            var keys = (await Backend.ListKeysAsync(TokenIndexPrefix(kind, token))).Select(key => AvatarKey(IdFromKey(key)));
            var avatars = await ReadAllAsync<IAvatar>(keys, version);
            return Ok<IEnumerable<IAvatar>>(avatars, loadedCount: avatars.Count);
        }
    }
}
