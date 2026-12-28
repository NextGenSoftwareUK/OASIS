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
using NextGenSoftware.OASIS.API.Core.Security;
using CanonicalHoloOasis = NextGenSoftware.OASIS.API.Providers.HoloOASIS.HoloOASIS;

namespace NextGenSoftware.OASIS.API.Providers.HoloOASIS.Repositories
{
    /// <summary>Reads and writes Holochain entries that hold an id, lookup hashes and one sealed record.</summary>
    internal static class SealedEntry
    {
        internal const string Zome = "oasis";
        internal const string Field = "sealed_record";

        /// <summary>The record exists but may not be used, so another store has to answer.</summary>
        internal sealed class RefusedException : Exception
        {
            internal RefusedException(string message, Exception cause = null) : base(message, cause) { }
        }

        internal static async Task<IList<IRecord>> CallAsync(IHoloNETClientAppAgent client, string function, object value, Type entryType = null)
        {
            var response = await client.CallZomeFunctionAsync(Zome, function, paramsObject: value,
                entryDataObjectTypeReturnedFromZome: entryType).ConfigureAwait(false);
            if (response == null || response.IsError)
                throw new IOException(response?.Message ?? "Holochain returned no response.");
            return response.Records?.Cast<IRecord>().ToList() ?? new List<IRecord>();
        }

        /// <summary>Writes one entry when its turn comes and returns its action hash.</summary>
        internal static async Task<string> WriteAsync(IHoloNETClientAppAgent client, string function, Guid id, object entry)
        {
            if (!await CanonicalHoloOasis.SourceChain.WaitAsync(CanonicalHoloOasis.SourceChainWait).ConfigureAwait(false))
                throw new TimeoutException(CanonicalHoloOasis.SourceChainBusy);
            try
            {
                CanonicalHoloOasis.BeforeWrite?.Invoke(id, false);
                var records = await CallAsync(client, function, entry).ConfigureAwait(false);
                if (records.Count != 1 || string.IsNullOrWhiteSpace(records[0].ActionHash))
                    throw new InvalidDataException("Holochain did not return an action hash.");
                return records[0].ActionHash;
            }
            finally
            {
                CanonicalHoloOasis.SourceChain.Release();
            }
        }

        internal static bool IsOwn(IHoloNETClientAppAgent client, IRecord record)
        {
            var own = client.HoloNETDNA?.AgentPubKey;
            return !string.IsNullOrWhiteSpace(own) && string.Equals(record.Author, own, StringComparison.Ordinal);
        }

        /// <summary>The entry's id, and its sealed value when it has one.</summary>
        internal static (Guid Id, string Sealed) Read(IRecord record)
        {
            if (record.Bytes is not { Length: > 0 } || string.IsNullOrWhiteSpace(record.ActionHash))
                throw new InvalidDataException("Holochain returned an incomplete record.");
            try
            {
                var options = MessagePackSerializerOptions.Standard.WithSecurity(MessagePackSecurity.UntrustedData);
                using var entry = JsonDocument.Parse(MessagePackSerializer.ConvertToJson(record.Bytes, options));
                if (!entry.RootElement.TryGetProperty("id", out var text) || !Guid.TryParse(text.GetString(), out var id) || id == Guid.Empty)
                    throw new RefusedException("the record found has no valid id.");
                if (!entry.RootElement.TryGetProperty(Field, out var value)) return (id, null);
                return (id, value.ValueKind == JsonValueKind.String ? value.GetString() : string.Empty);
            }
            catch (Exception error) when (error is JsonException || error is MessagePackSerializationException || error is InvalidOperationException)
            {
                throw new RefusedException("the record found cannot be read.", error);
            }
        }

        /// <summary>Opens a value only when this node's own agent wrote the entry and sealed it for this type and id.</summary>
        internal static string Open(IHoloNETClientAppAgent client, SharedStoreSealer sealer, string type, IRecord record, Guid id, string value)
        {
            if (!IsOwn(client, record)) throw new RefusedException("this node did not write the record found.");
            if (value == null) throw new RefusedException("the record found is not sealed.");
            try { return sealer.Open(type, id, Field, value); }
            catch (CryptographicException error) { throw new RefusedException("the record found does not open here.", error); }
        }
    }
}
