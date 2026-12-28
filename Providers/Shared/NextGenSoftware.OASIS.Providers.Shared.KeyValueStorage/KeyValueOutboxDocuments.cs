using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;

namespace NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage
{
    /// <summary>The unfinished obligations of every target and the next sequence: one key, so each queue change is conditional on it.</summary>
    internal sealed class KeyValueOutboxIndex
    {
        public long Next { get; set; } = 1;
        public SortedDictionary<string, List<long>> Targets { get; } = new(StringComparer.Ordinal);
    }

    /// <summary>One delivery obligation. The payload is frozen when enrolled; only the delivery state changes. Times are UTC ticks.</summary>
    internal sealed class KeyValueOutboxEntry
    {
        public long Sequence { get; set; }
        public Guid Operation { get; set; }
        public string Target { get; set; }
        public string Source { get; set; }
        public string Authority { get; set; }
        public Guid Actor { get; set; }
        public string Payload { get; set; }
        public string Digest { get; set; }
        public string State { get; set; }
        public int Attempts { get; set; }
        public Guid Lease { get; set; }
        public string Worker { get; set; }
        public long LeaseUntil { get; set; }
        public long NextAttempt { get; set; }
        public string ErrorCode { get; set; }
        public string Message { get; set; }
        public long CompletedAt { get; set; }
        public string Evidence { get; set; }
        public string EvidenceDigest { get; set; }
    }

    internal static class KeyValueOutboxDocuments
    {
        /// <summary>How often a queue change is retried when another one moved the index or entry first.</summary>
        internal const int Attempts = 64;

        private static readonly JsonSerializerSettings Settings = new() { DateParseHandling = DateParseHandling.None };

        internal static string IndexKey(string keyPrefix) => keyPrefix + "outbox/index";
        internal static string EntryKey(string keyPrefix, long sequence) => $"{keyPrefix}outbox/entry/{sequence:D19}";
        internal static string PayloadDigest(string payload) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(payload)));
        internal static string Write<T>(T document) => JsonConvert.SerializeObject(document, Settings);

        internal static async Task<(KeyValueOutboxIndex Index, KeyValueObservation Observation)> ReadIndexAsync(
            IAtomicKeyValueBackend store, string keyPrefix, CancellationToken token)
        {
            var observed = await store.ReadObservedAsync(IndexKey(keyPrefix), token);
            if (observed == null) return (new KeyValueOutboxIndex(), null);
            var index = Read<KeyValueOutboxIndex>(observed.Value);
            if (index.Next < 1) throw new InvalidDataException("The outbox index is invalid.");
            return (index, observed);
        }

        internal static async Task<(KeyValueOutboxEntry Entry, KeyValueObservation Observation)> ReadEntryAsync(
            IAtomicKeyValueBackend store, string keyPrefix, long sequence, CancellationToken token)
        {
            var observed = await store.ReadObservedAsync(EntryKey(keyPrefix, sequence), token);
            if (observed == null) return (null, null);
            var entry = Read<KeyValueOutboxEntry>(observed.Value);
            if (entry.Sequence != sequence || entry.Operation == Guid.Empty || entry.Attempts < 0)
                throw new InvalidDataException("A stored outbox obligation is invalid.");
            return (entry, observed);
        }

        private static T Read<T>(string json) where T : class
        {
            try
            {
                return JsonConvert.DeserializeObject<T>(json, Settings) ?? throw new InvalidDataException("An outbox document is empty.");
            }
            catch (JsonException cause) { throw new InvalidDataException("An outbox document is malformed.", cause); }
        }
    }
}
