using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading.Tasks;
using MessagePack;
using NextGenSoftware.Holochain.HoloNET.Client;
using NextGenSoftware.Holochain.HoloNET.Client.Interfaces;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Security;
using NextGenSoftware.OASIS.API.Core.Serialization;
using NextGenSoftware.OASIS.API.Providers.HoloOASIS.Helpers;
using NextGenSoftware.OASIS.Common;
using CanonicalHoloOasis = NextGenSoftware.OASIS.API.Providers.HoloOASIS.HoloOASIS;

namespace NextGenSoftware.OASIS.API.Providers.HoloOASIS.Repositories
{
    /// <summary>
    /// Avatars and avatar details. An entry holds the record's id, a lookup hash of its username and email, and the whole
    /// record sealed. A record is read only when this node's own agent wrote it and it opens for exactly that id.
    /// </summary>
    internal sealed class SealedAccountRepository<T> where T : class, IHolonBase
    {
        private const string Zome = "oasis";
        private const string SealedField = "sealed_record";
        internal const string Refused = "HOLO_ACCOUNT_REFUSED";

        private readonly IHoloNETClientAppAgent _client;
        private readonly Func<SharedStoreSealer> _sealer;
        private readonly string _type;              // names the record inside the seal and in messages
        private readonly string _function;          // avatar or avatar_detail in the zome's function names
        private readonly Func<T, string> _username;
        private readonly Func<T, string> _email;

        internal SealedAccountRepository(IHoloNETClientAppAgent client, Func<SharedStoreSealer> sealer, string type,
            string function, Func<T, string> username, Func<T, string> email)
        {
            _client = client;
            _sealer = sealer;
            _type = type;
            _function = function;
            _username = username;
            _email = email;
        }

        internal async Task<OASISResult<T>> SaveAsync(T record)
        {
            var result = new OASISResult<T>();
            var locked = false;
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

                locked = await CanonicalHoloOasis.SourceChain.WaitAsync(CanonicalHoloOasis.SourceChainWait).ConfigureAwait(false);
                if (!locked) throw new TimeoutException(CanonicalHoloOasis.SourceChainBusy);
                CanonicalHoloOasis.BeforeWrite?.Invoke(record.Id, false);
                var response = await _client.CallZomeFunctionAsync(Zome, "create_entry_" + _function, paramsObject: entry).ConfigureAwait(false);
                if (response == null || response.IsError)
                    throw new IOException(response?.Message ?? "Holochain returned no response.");
                if (response.Records?.Count != 1 || string.IsNullOrWhiteSpace(response.Records[0].ActionHash))
                    throw new InvalidDataException("Holochain did not return an action hash.");

                record.ProviderUniqueStorageKey ??= new Dictionary<ProviderType, string>();
                record.ProviderUniqueStorageKey[ProviderType.HoloOASIS] = response.Records[0].ActionHash;
                result.Result = record;
                result.IsSaved = true;
                result.SavedCount = 1;
            }
            catch (Exception error)
            {
                OASISErrorHandling.HandleError(ref result, $"HoloOASIS did not save {_type} {record?.Id}: {error.Message}", error);
            }
            finally
            {
                if (locked) CanonicalHoloOasis.SourceChain.Release();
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
                    catch (RefusedException) { }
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
                if (error is RefusedException) result.ErrorCode = Refused;
            }
            return result;
        }

        // An old name still leads to the account's id, so the newest record decides whether the name is current.
        private async Task<T> FindAsync(SharedStoreSealer sealer, string field, string value, Func<T, string> read)
        {
            var wanted = Normalise(value);
            RefusedException refused = null;
            foreach (var hash in Hashes(sealer, field, value))
            {
                try
                {
                    var named = await ReadOneAsync(sealer, $"get_{_function}_by_{field}", hash).ConfigureAwait(false);
                    var newest = named == null ? null : await NewestAsync(sealer, named.Id).ConfigureAwait(false);
                    if (newest != null && Normalise(read(newest)) == wanted) return newest;
                }
                catch (RefusedException error) { refused = error; }
            }
            return refused == null ? null : throw refused;
        }

        private async Task<T> NewestAsync(SharedStoreSealer sealer, Guid id)
        {
            var record = await ReadOneAsync(sealer, $"get_{_function}_by_id", id.ToString("D")).ConfigureAwait(false);
            if (record != null && record.Id != id) throw new RefusedException("the record found is for another id.");
            return record;
        }

        private async Task<T> ReadOneAsync(SharedStoreSealer sealer, string function, object value)
        {
            var records = await CallAsync(function, value).ConfigureAwait(false);
            if (records.Count > 1) throw new InvalidDataException("Holochain returned more than one record.");
            return records.Count == 0 ? null : Open(sealer, records[0]);
        }

        private async Task<IList<IRecord>> CallAsync(string function, object value)
        {
            var response = await _client.CallZomeFunctionAsync(Zome, function, paramsObject: value).ConfigureAwait(false);
            if (response == null || response.IsError)
                throw new IOException(response?.Message ?? "Holochain returned no response.");
            return response.Records?.Cast<IRecord>().ToList() ?? new List<IRecord>();
        }

        private T Open(SharedStoreSealer sealer, IRecord record)
        {
            var own = _client.HoloNETDNA?.AgentPubKey;
            if (string.IsNullOrWhiteSpace(own) || !string.Equals(record.Author, own, StringComparison.Ordinal))
                throw new RefusedException("this node did not write the record found.");
            if (record.Bytes is not { Length: > 0 } || string.IsNullOrWhiteSpace(record.ActionHash))
                throw new InvalidDataException("Holochain returned an incomplete record.");

            T opened;
            try
            {
                var options = MessagePackSerializerOptions.Standard.WithSecurity(MessagePackSecurity.UntrustedData);
                using var entry = JsonDocument.Parse(MessagePackSerializer.ConvertToJson(record.Bytes, options));
                if (!entry.RootElement.TryGetProperty("id", out var idText) || !Guid.TryParse(idText.GetString(), out var id) ||
                    !entry.RootElement.TryGetProperty(SealedField, out var value) || value.ValueKind != JsonValueKind.String)
                    throw new RefusedException("the record found is not sealed.");
                opened = StoredRecordJson.DeserializeStored<T>(sealer.Open(_type, id, SealedField, value.GetString()));
                if (opened == null || opened.Id != id) throw new RefusedException("the record found is for another id.");
            }
            catch (Exception error) when (error is CryptographicException || error is JsonException ||
                error is MessagePackSerializationException || error is InvalidOperationException)
            {
                throw new RefusedException("the record found does not open here.", error);
            }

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

        private sealed class RefusedException : Exception
        {
            internal RefusedException(string message, Exception cause = null) : base(message, cause) { }
        }
    }
}
