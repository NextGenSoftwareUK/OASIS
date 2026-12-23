using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Serialization;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage
{
    // Secondary index keys, so filtered lookups read only matching records:
    //   index-meta/{hash(key,value)}/{holonId}, index-owner/{avatarId}/{holonId},
    //   index-token/{kind}/{hash(token)}/{avatarId}, index-state/{holon|avatar} (the index-complete marker).
    // Values are hashed so no metadata, token or wallet key appears in a key name. A save writes new entries before the
    // record, so an entry can be stale but never missing; every lookup re-reads the record and re-checks it.
    public abstract partial class KeyValueStorageProviderBase
    {
        private readonly ConcurrentDictionary<string, bool> _completeIndexes = new ConcurrentDictionary<string, bool>();
        private readonly SemaphoreSlim _indexBuild = new SemaphoreSlim(1, 1);

        private string IndexStateKey(string family) => $"{KeyPrefix}index-state/{family}";

        private static string IndexHash(string value)
        {
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(value)), 0, 16).Replace("-", "").ToLowerInvariant();
        }

        private string MetaIndexPrefix(string key, string value)
            => $"{KeyPrefix}index-meta/{IndexHash(key + "\0" + (value == null ? "null" : "=" + value))}/";

        private string OwnerIndexPrefix(Guid avatarId) => $"{KeyPrefix}index-owner/{avatarId:N}/";

        private string TokenIndexPrefix(string kind, string token) => $"{KeyPrefix}index-token/{kind}/{IndexHash(token)}/";

        private HashSet<string> HolonIndexKeys(IHolon holon)
        {
            var keys = new HashSet<string>(StringComparer.Ordinal);
            if (holon == null || Backend.IsReadOnly) return keys;
            // Index the value as a later read will see it, not as the caller's runtime type.
            var stored = OasisJson.Deserialize<IHolon>(OasisJson.Serialize(holon));
            var id = stored.Id.ToString("N");
            if (stored.CreatedByAvatarId != Guid.Empty) keys.Add(OwnerIndexPrefix(stored.CreatedByAvatarId) + id);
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

        private async Task DeleteIndexEntriesAsync(IEnumerable<string> keys)
        {
            foreach (var key in keys) await Backend.DeleteAsync(key);
        }

        /// <summary>
        /// Writes the index entries for every stored avatar and holon and marks the indexes complete. A store written before
        /// indexes existed is built this way once, automatically, by the first lookup that needs an index. Run it again after
        /// any writer of an older version has saved to the store. It reads every record and writes one key per indexed value.
        /// </summary>
        public async Task<OASISResult<bool>> RebuildSecondaryIndexesAsync()
        {
            try
            {
                if (Backend.IsReadOnly) return Fail<bool>("This store is read-only and keeps no secondary indexes.");
                var unreadable = await BuildHolonIndexAsync();
                await BuildAvatarIndexAsync();
                if (unreadable.Count > 0)
                    return Fail<bool>($"{unreadable.Count} holon records could not be read, so the holon index is not complete.");
                return Ok(true, $"{Name} secondary indexes rebuilt.");
            }
            catch (Exception ex) { return Fail<bool>($"Error rebuilding secondary indexes: {ex.Message}", ex); }
        }

        // Returns the records that could not be read. The marker is written only when there are none.
        private async Task<IReadOnlyList<string>> BuildHolonIndexAsync()
        {
            var keys = await Backend.ListKeysAsync($"{KeyPrefix}holon/");
            var failures = new List<string>();
            var holons = await ReadAllAsync<IHolon>(keys, continueOnError: true, failures: failures);
            foreach (var holon in holons) await PutIndexEntriesAsync(HolonIndexKeys(holon));
            if (failures.Count == 0)
            {
                await MarkIndexCompleteAsync("holon");
                return Array.Empty<string>();
            }
            var read = new HashSet<Guid>(holons.Select(holon => holon.Id));
            return keys.Where(key => !read.Contains(IdFromKey(key))).ToList();
        }

        // Credential lookups have no partial result, so an unreadable avatar fails the build.
        private async Task BuildAvatarIndexAsync()
        {
            var keys = await Backend.ListKeysAsync($"{KeyPrefix}avatar/");
            foreach (var avatar in await ReadAllAsync<IAvatar>(keys)) await PutIndexEntriesAsync(AvatarIndexKeys(avatar));
            await MarkIndexCompleteAsync("avatar");
        }

        private async Task MarkIndexCompleteAsync(string family)
        {
            await Backend.PutAsync(IndexStateKey(family), "1");
            _completeIndexes[family] = true;
        }

        private async Task<IReadOnlyList<string>> EnsureIndexAsync(string family)
        {
            if (_completeIndexes.ContainsKey(family)) return Array.Empty<string>();
            await _indexBuild.WaitAsync();
            try
            {
                if (_completeIndexes.ContainsKey(family)) return Array.Empty<string>();
                if (await Backend.GetAsync(IndexStateKey(family)) != null)
                {
                    _completeIndexes[family] = true;
                    return Array.Empty<string>();
                }
                if (family == "holon") return await BuildHolonIndexAsync();
                await BuildAvatarIndexAsync();
                return Array.Empty<string>();
            }
            finally { _indexBuild.Release(); }
        }

        private async Task<IEnumerable<string>> IndexedHolonKeysAsync(IReadOnlyList<string> prefixes, bool all)
        {
            var unreadable = await EnsureIndexAsync("holon");
            HashSet<Guid> selected = null;
            foreach (var prefix in prefixes)
            {
                var ids = (await Backend.ListKeysAsync(prefix)).Select(IdFromKey);
                if (selected == null) selected = new HashSet<Guid>(ids);
                else if (all) selected.IntersectWith(ids);
                else selected.UnionWith(ids);
            }
            // Records the build could not read may match, so they are read too and reported as partial results.
            return (selected ?? new HashSet<Guid>()).OrderBy(id => id).Select(HolonKey).Union(unreadable).ToList();
        }

        private async Task<OASISResult<IEnumerable<IAvatar>>> LoadCredentialCandidatesAsync(string kind, string token, int version)
        {
            // A read-only store has no index to consult; its whole (externally maintained) collection is the source.
            if (Backend.IsReadOnly) return await LoadAvatarsForCredentialSelectionAsync(version);
            await EnsureIndexAsync("avatar");
            var keys = (await Backend.ListKeysAsync(TokenIndexPrefix(kind, token))).Select(key => AvatarKey(IdFromKey(key)));
            var avatars = await ReadAllAsync<IAvatar>(keys, version);
            return Ok<IEnumerable<IAvatar>>(avatars, loadedCount: avatars.Count);
        }
    }
}
