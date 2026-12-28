using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using NextGenSoftware.Holochain.HoloNET.Client.Interfaces;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Security;
using NextGenSoftware.OASIS.API.Core.Serialization;
using NextGenSoftware.OASIS.API.Providers.HoloOASIS.Helpers;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.HoloOASIS.Repositories
{
    /// <summary>
    /// Avatars and avatar details. An entry holds the record's id, a lookup hash of its username and email, and the whole
    /// record sealed. A record is read only when this node's own agent wrote it and it opens for exactly that id.
    /// </summary>
    internal sealed class SealedAccountRepository<T> where T : class, IHolonBase
    {
        private const string SealedField = SealedEntry.Field;
        internal const string Refused = "HOLO_ACCOUNT_REFUSED";

        private readonly IHoloNETClientAppAgent _client;
        private readonly Func<SharedStoreSealer> _sealer;
        private readonly Func<IRecord, bool> _isOwn;
        private readonly string _type;              // names the record inside the seal and in messages
        private readonly string _function;          // avatar or avatar_detail in the zome's function names
        private readonly Func<T, string> _username;
        private readonly Func<T, string> _email;

        internal SealedAccountRepository(IHoloNETClientAppAgent client, Func<SharedStoreSealer> sealer, Func<IRecord, bool> isOwn, string type,
            string function, Func<T, string> username, Func<T, string> email)
        {
            _client = client;
            _sealer = sealer;
            _isOwn = isOwn;
            _type = type;
            _function = function;
            _username = username;
            _email = email;
        }

        internal async Task<OASISResult<T>> SaveAsync(T record)
        {
            var result = new OASISResult<T>();
            try
            {
                if (record == null) throw new ArgumentNullException(nameof(record));
                if (record is IAvatar avatar) DataHelper.RequirePublicWallets(avatar.ProviderWallets);
                if (record.Id == Guid.Empty) record.Id = Guid.NewGuid();

                // Before anything is sent: without a usable key this throws and the save fails.
                var sealer = _sealer();
                var entry = new Dictionary<string, object>
                {
                    ["id"] = record.Id.ToString("D"),
                    ["username"] = Hashes(sealer, "username", _username(record))[0],
                    ["email"] = string.IsNullOrWhiteSpace(_email(record)) ? string.Empty : Hashes(sealer, "email", _email(record))[0],
                    [SealedField] = sealer.Seal(_type, record.Id, SealedField, Serialize(record))
                };

                var actionHash = await SealedEntry.WriteAsync(_client, "create_entry_" + _function, record.Id, entry).ConfigureAwait(false);
                record.ProviderUniqueStorageKey ??= new Dictionary<ProviderType, string>();
                record.ProviderUniqueStorageKey[ProviderType.HoloOASIS] = actionHash;
                result.Result = record;
                result.IsSaved = true;
                result.SavedCount = 1;
            }
            catch (Exception error)
            {
                OASISErrorHandling.HandleError(ref result, $"HoloOASIS did not save {_type} {record?.Id}: {error.Message}", error);
            }
            return result;
        }

        internal Task<OASISResult<T>> LoadAsync(Guid id, int version) =>
            ReadAsync($"id {id}", version, sealer => NewestAsync(sealer, id));

        internal Task<OASISResult<T>> LoadByUsernameAsync(string username, int version) =>
            ReadAsync("that username", version, sealer => FindAsync(sealer, "username", username, _username));

        internal Task<OASISResult<T>> LoadByEmailAsync(string email, int version) =>
            ReadAsync("that email", version, sealer => FindAsync(sealer, "email", email, _email));

        /// <summary>The key names one saved action; the newest record of the same account is returned.</summary>
        internal Task<OASISResult<T>> LoadByActionHashAsync(string providerKey, int version) =>
            ReadAsync("that provider key", version, async sealer =>
            {
                var hash = _client.ConvertHoloHashToBytes(providerKey);
                if (hash is not { Length: 39 })
                    throw new ArgumentException("A HoloOASIS provider key must be an action hash.");
                var named = await ReadOneAsync(sealer, "get_entry_" + _function, hash).ConfigureAwait(false);
                return named == null ? null : await NewestAsync(sealer, named.Id).ConfigureAwait(false);
            });

        /// <summary>Every account this node wrote, newest record of each. Records it did not write are left out.</summary>
        internal async Task<OASISResult<IEnumerable<T>>> LoadAllAsync(int version)
        {
            var result = new OASISResult<IEnumerable<T>>();
            try
            {
                if (version != 0) throw new NotSupportedException("This Holochain collection query supports current records.");
                var sealer = _sealer();
                var newest = new Dictionary<Guid, T>();
                foreach (var record in await CallAsync("get_all_" + _function + "s", null).ConfigureAwait(false))
                {
                    try
                    {
                        var opened = Open(sealer, record);
                        newest[opened.Id] = opened;     // the conductor returns linked actions oldest first
                    }
                    catch (SealedEntry.RefusedException) { }
                }
                result.Result = newest.Values.ToList();
                result.IsLoaded = true;
                result.LoadedCount = newest.Count;
            }
            catch (Exception error)
            {
                OASISErrorHandling.HandleError(ref result, $"HoloOASIS could not list {_type} records: {error.Message}", error);
            }
            return result;
        }

        private async Task<OASISResult<T>> ReadAsync(string what, int version, Func<SharedStoreSealer, Task<T>> read)
        {
            var result = new OASISResult<T>();
            try
            {
                var record = await read(_sealer()).ConfigureAwait(false);
                if (record == null || (version > 0 && record.Version != version))
                {
                    OASISErrorHandling.HandleError(ref result, $"HoloOASIS has no {_type} with {what}.");
                    result.ErrorCode = OASISResultErrorCodes.RecordNotFound;
                    return result;
                }
                result.Result = record;
                result.IsLoaded = true;
                result.LoadedCount = 1;
            }
            catch (Exception error)
            {
                OASISErrorHandling.HandleError(ref result, $"HoloOASIS could not load the {_type} with {what}: {error.Message}", error);
                // Not "not found": the account may well exist, so another store has to answer.
                if (error is SealedEntry.RefusedException) result.ErrorCode = Refused;
            }
            return result;
        }

        // An old name still leads to the account's id, so the newest record decides whether the name is current.
        private async Task<T> FindAsync(SharedStoreSealer sealer, string field, string value, Func<T, string> read)
        {
            var wanted = Normalise(value);
            SealedEntry.RefusedException refused = null;
            foreach (var hash in Hashes(sealer, field, value))
            {
                try
                {
                    var named = await ReadOneAsync(sealer, $"get_{_function}_by_{field}", hash).ConfigureAwait(false);
                    var newest = named == null ? null : await NewestAsync(sealer, named.Id).ConfigureAwait(false);
                    if (newest != null && Normalise(read(newest)) == wanted) return newest;
                }
                catch (SealedEntry.RefusedException error) { refused = error; }
            }
            return refused == null ? null : throw refused;
        }

        private async Task<T> NewestAsync(SharedStoreSealer sealer, Guid id)
        {
            var record = await ReadOneAsync(sealer, $"get_{_function}_by_id", id.ToString("D")).ConfigureAwait(false);
            if (record != null && record.Id != id) throw new SealedEntry.RefusedException("the record found is for another id.");
            return record;
        }

        private async Task<T> ReadOneAsync(SharedStoreSealer sealer, string function, object value)
        {
            var records = await CallAsync(function, value).ConfigureAwait(false);
            if (records.Count > 1) throw new InvalidDataException("Holochain returned more than one record.");
            return records.Count == 0 ? null : Open(sealer, records[0]);
        }

        private Task<IList<IRecord>> CallAsync(string function, object value) => SealedEntry.CallAsync(_client, function, value);

        private T Open(SharedStoreSealer sealer, IRecord record)
        {
            var (id, value) = SealedEntry.Read(record);
            T opened;
            try { opened = StoredRecordJson.DeserializeStored<T>(SealedEntry.Open(_isOwn, sealer, _type, record, id, value)); }
            catch (JsonException error) { throw new SealedEntry.RefusedException("the record found cannot be read.", error); }
            if (opened == null || opened.Id != id) throw new SealedEntry.RefusedException("the record found is for another id.");
            opened.ProviderUniqueStorageKey ??= new Dictionary<ProviderType, string>();
            opened.ProviderUniqueStorageKey[ProviderType.HoloOASIS] = record.ActionHash;
            return opened;
        }

        // A session token is only for the caller it was issued to, so it is never stored.
        private static string Serialize(T record)
        {
            var json = Newtonsoft.Json.Linq.JObject.Parse(StoredRecordJson.Serialize<T>(record));
            json.Remove(nameof(IAvatar.JwtToken));
            return json.ToString(Newtonsoft.Json.Formatting.None);
        }

        private IReadOnlyList<string> Hashes(SharedStoreSealer sealer, string field, string value)
        {
            var normalised = Normalise(value);
            if (string.IsNullOrEmpty(normalised)) throw new ArgumentException($"A {field} is required.");
            return sealer.LookupHashes(_type, field, normalised);
        }

        // The same rule the other OASIS stores match usernames and emails by.
        private static string Normalise(string value) => value?.Trim().ToLowerInvariant();
    }
}
