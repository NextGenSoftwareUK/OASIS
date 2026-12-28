using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using NextGenSoftware.Holochain.HoloNET.Client;
using NextGenSoftware.Holochain.HoloNET.Client.Interfaces;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Security;
using NextGenSoftware.OASIS.API.Core.Serialization;
using NextGenSoftware.OASIS.API.Providers.HoloOASIS.Helpers;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.HoloOASIS.Repositories
{
    /// <summary>
    /// Every holon read and save. Public holons are stored readable; all others, and every system record, are stored sealed
    /// (<see cref="SharedStoreSealer.MustSeal"/>). A holon that should have been sealed but is not is never returned.
    /// </summary>
    internal sealed class SealedHolonRepository
    {
        internal const string Refused = "HOLO_HOLON_REFUSED";
        private const string Type = "Holon";
        private const string Parent = "parent_holon_id";

        private readonly IHoloNETClientAppAgent _client;
        private readonly Func<SharedStoreSealer> _sealer;
        private readonly Func<bool> _hasKey;
        private readonly Func<IRecord, bool> _isOwn;
        private readonly GenericRepository _readable;

        internal SealedHolonRepository(IHoloNETClientAppAgent client, Func<SharedStoreSealer> sealer, Func<bool> hasKey, Func<IRecord, bool> isOwn, GenericRepository readable)
        {
            _client = client;
            _sealer = sealer;
            _hasKey = hasKey;
            _isOwn = isOwn;
            _readable = readable;
        }

        internal async Task<OASISResult<IHolon>> SaveAsync(IHolon holon)
        {
            if (!SharedStoreSealer.MustSeal(holon))
                return await _readable.SaveAsync(HcObjectTypeEnum.Holon, holon).ConfigureAwait(false);

            var result = new OASISResult<IHolon>();
            try
            {
                if (holon.Id == Guid.Empty) holon.Id = Guid.NewGuid();
                // Before anything is sent: without a usable key this throws and the save fails.
                var sealer = _sealer();
                var actionHash = await SealedEntry.WriteAsync(_client, "create_entry_holon", holon.Id, new Dictionary<string, object>
                {
                    ["id"] = holon.Id.ToString("D"),
                    [Parent] = ParentHashes(sealer, holon.ParentHolonId)[0],
                    [SealedEntry.Field] = sealer.Seal(Type, holon.Id, SealedEntry.Field, StoredRecordJson.Serialize<IHolon>(holon))
                }).ConfigureAwait(false);

                SetKey(holon, actionHash);
                result.Result = holon;
                result.IsSaved = true;
                result.SavedCount = 1;
            }
            catch (Exception error)
            {
                OASISErrorHandling.HandleError(ref result, $"HoloOASIS did not save holon {holon.Id}: {error.Message}", error);
            }
            return result;
        }

        internal Task<OASISResult<IHolon>> LoadAsync(Guid id, int version) =>
            LoadOneAsync("get_holon_by_id", id.ToString("D"), $"id {id}", version, id);

        /// <summary>The key names one saved action, and that action's record is returned.</summary>
        internal async Task<OASISResult<IHolon>> LoadByActionHashAsync(string providerKey, int version)
        {
            var hash = _client.ConvertHoloHashToBytes(providerKey);
            if (hash is { Length: 39 } && hash[0] == 0x84 && hash[1] == 0x29 && hash[2] == 0x24)
                return await LoadOneAsync("get_entry_holon", hash, "that action hash", version, null).ConfigureAwait(false);

            var result = new OASISResult<IHolon>();
            OASISErrorHandling.HandleError(ref result, "The HoloOASIS holon provider key must be an action hash.");
            return result;
        }

        internal Task<OASISResult<IEnumerable<IHolon>>> LoadAllAsync(HolonType type, bool loadChildren, int version, Func<IHolon, bool> filter = null) =>
            LoadManyAsync(() => SealedEntry.CallAsync(_client, "get_all_holons", null, typeof(HcHolon)), type, loadChildren, version, filter);

        internal Task<OASISResult<IEnumerable<IHolon>>> LoadForParentAsync(Guid parentId, HolonType type, bool loadChildren, int version) =>
            LoadManyAsync(async () =>
            {
                // A readable child is indexed by its parent's id, and a sealed one by the hash of it under the key of the day.
                var values = new List<string> { parentId.ToString("D") };
                if (_hasKey())      // with none, this node has no sealed holons to find; a key that cannot be used fails here
                    values.AddRange(ParentHashes(_sealer(), parentId));
                var records = new List<IRecord>();
                foreach (var value in values)
                    records.AddRange(await SealedEntry.CallAsync(_client, "get_holons_for_parent_by_id", value, typeof(HcHolon)).ConfigureAwait(false));
                return records.OrderBy(record => record.Timestamp).ToList();
            }, type, loadChildren, version, holon => holon.ParentHolonId == parentId);

        private async Task<OASISResult<IHolon>> LoadOneAsync(string function, object value, string what, int version, Guid? id)
        {
            var result = new OASISResult<IHolon>();
            try
            {
                var records = await SealedEntry.CallAsync(_client, function, value, typeof(HcHolon)).ConfigureAwait(false);
                if (records.Count > 1) throw new InvalidDataException("Holochain returned more than one record.");
                // The zome gives only the newest entry for an id. On a node with holons of its own to protect, another agent's
                // readable holon may be standing in front of one of them, so another store has to answer.
                if (id.HasValue && records.Count == 1 && !_isOwn(records[0]) && _hasKey())
                    throw new SealedEntry.RefusedException("this node did not write the record found.");
                var holon = records.Count == 0 ? null : Read(records[0], new Lazy<SharedStoreSealer>(_sealer));
                if (holon != null && id.HasValue && holon.Id != id) throw new SealedEntry.RefusedException("the record found is for another id.");
                if (holon == null || (version > 0 && holon.Version != version))
                {
                    OASISErrorHandling.HandleError(ref result, $"HoloOASIS has no holon with {what}.");
                    result.ErrorCode = OASISResultErrorCodes.RecordNotFound;
                    return result;
                }
                result.Result = holon;
                result.IsLoaded = true;
                result.LoadedCount = 1;
            }
            catch (Exception error)
            {
                OASISErrorHandling.HandleError(ref result, $"HoloOASIS could not load the holon with {what}: {error.Message}", error);
                // Not "not found": the holon may well exist, so another store has to answer.
                if (error is SealedEntry.RefusedException) result.ErrorCode = Refused;
            }
            return result;
        }

        private async Task<OASISResult<IEnumerable<IHolon>>> LoadManyAsync(Func<Task<IList<IRecord>>> read, HolonType type,
            bool loadChildren, int version, Func<IHolon, bool> filter)
        {
            var result = new OASISResult<IEnumerable<IHolon>>();
            try
            {
                if (version != 0) throw new NotSupportedException("This Holochain collection query supports current records.");
                var sealer = new Lazy<SharedStoreSealer>(_sealer);
                if (_hasKey()) _ = sealer.Value;        // a key that cannot be used is an error, not a list with holons missing
                var newest = new Dictionary<Guid, (IHolon Holon, bool Own)>();
                foreach (var record in await read().ConfigureAwait(false))      // oldest first
                {
                    var own = _isOwn(record);
                    var id = Guid.Empty;
                    IHolon holon = null;
                    try
                    {
                        id = SealedEntry.Read(record).Id;
                        holon = Read(record, sealer);
                    }
                    catch (SealedEntry.RefusedException) { /* Left out, so one bad entry cannot stop the others from loading. */ }
                    // Someone else's entry never replaces, or removes, one this node wrote.
                    if (!own && newest.TryGetValue(id, out var current) && current.Own) continue;
                    newest[id] = (holon, own);      // a refused newest record hides the older ones: they are out of date
                }

                result.Result = newest.Values.Select(entry => entry.Holon)
                    .Where(holon => holon != null && (type == HolonType.All || holon.HolonType == type) && (filter == null || filter(holon))).ToList();
                if (!loadChildren)
                    foreach (var holon in result.Result) holon.Children = new List<IHolon>();
                result.IsLoaded = true;
                result.LoadedCount = result.Result.Count();
            }
            catch (Exception error)
            {
                OASISErrorHandling.HandleError(ref result, $"HoloOASIS could not list holons: {error.Message}", error);
            }
            return result;
        }

        private IHolon Read(IRecord record, Lazy<SharedStoreSealer> sealer)
        {
            var (id, value) = SealedEntry.Read(record);
            IHolon holon;
            if (value != null)
            {
                SharedStoreSealer key;
                try { key = sealer.Value; }
                catch (ArgumentException error) { throw new SealedEntry.RefusedException("this node has no key to open the record found.", error); }
                try { holon = StoredRecordJson.DeserializeStored<Holon>(SealedEntry.Open(_isOwn, key, Type, record, id, value)); }
                catch (JsonException error) { throw new SealedEntry.RefusedException("the record found cannot be read.", error); }
                if (holon == null || holon.Id != id) throw new SealedEntry.RefusedException("the record found is for another id.");
            }
            else
            {
                if (!((object)record.EntryDataObject is HcHolon entry)) throw new SealedEntry.RefusedException("the record found is not a holon.");
                entry.Id = id;
                entry.ActionHash = record.ActionHash;
                entry.EntryHash = record.EntryHash;
                try { DataHelper.MapNativeHolonMetadata(record, entry); }
                catch (JsonException error) { throw new SealedEntry.RefusedException("the record found cannot be read.", error); }
                holon = DataHelper.ConvertHcHolonToHolon(entry);
                if (SharedStoreSealer.MustSeal(holon)) throw new SealedEntry.RefusedException("the record found should be sealed and is not.");
            }
            SetKey(holon, record.ActionHash);
            return holon;
        }

        private static void SetKey(IHolon holon, string actionHash)
        {
            holon.ProviderUniqueStorageKey ??= new Dictionary<ProviderType, string>();
            holon.ProviderUniqueStorageKey[ProviderType.HoloOASIS] = actionHash;
        }

        private static IReadOnlyList<string> ParentHashes(SharedStoreSealer sealer, Guid parentId) =>
            sealer.LookupHashes(Type, Parent, parentId.ToString("D", CultureInfo.InvariantCulture));
    }
}
