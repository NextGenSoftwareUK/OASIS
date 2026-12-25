using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.Core.Serialization;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage
{
    /// <summary>
    /// Read-only native CQL over an explicit catalogue of public records on a keyless HTTPS API. Each catalogue key has a
    /// stable holon id; a query reads only the requested records and returns none if any read fails. Writes are refused.
    /// </summary>
    public abstract class PublicRecordQuerySource : KeyValueStorageProviderBase,
        ICosmicQueryStorageProvider, ICosmicReadOnlyQueryActivation, IDisposable
    {
        private const int MaximumKeys = 32;
        private const int MaximumResponseBytes = 1048576;
        private readonly CatalogueBackend catalogue;
        private readonly HttpClient client;
        private readonly Guid owner;
        private readonly string sourceName;
        private bool disposed;

        protected PublicRecordQuerySource(global::NextGenSoftware.OASIS.API.Core.Enums.ProviderType provider, Guid sourceOwner,
            string sourceName, IEnumerable<string> keys, HttpMessageHandler handler)
            : this(new CatalogueBackend(), sourceName)
        {
            var captured = keys?.Take(MaximumKeys + 1).ToArray() ?? throw new ArgumentNullException(nameof(keys));
            if (sourceOwner == Guid.Empty || captured.Length is < 1 or > MaximumKeys ||
                captured.Any(string.IsNullOrWhiteSpace) || captured.Distinct(StringComparer.Ordinal).Count() != captured.Length)
                throw new ArgumentException("An explicit owner and 1 to 32 distinct catalogue keys are required.");
            owner = sourceOwner;
            this.sourceName = sourceName;
            ProviderName = provider.ToString();
            ProviderDescription = "Public " + sourceName + " records";
            ProviderType = new EnumValue<global::NextGenSoftware.OASIS.API.Core.Enums.ProviderType>(provider);
            ProviderCategory = new EnumValue<global::NextGenSoftware.OASIS.API.Core.Enums.ProviderCategory>(
                global::NextGenSoftware.OASIS.API.Core.Enums.ProviderCategory.StorageAndNetwork);
            client = new HttpClient(handler ?? NativeConnectionGuard.CreateGuardedHttpHandler());
            catalogue.Keys = captured.ToDictionary(key => RecordKey("holon", LogicalId(key)), key => key);
            catalogue.Read = LoadRecordAsync;
        }

        private PublicRecordQuerySource(CatalogueBackend backend, string sourceName) : base(backend, sourceName + "/")
            => catalogue = backend;

        public global::NextGenSoftware.OASIS.API.Core.Enums.ProviderType QueryProviderType => ProviderType.Value;
        public CosmicQueryCapabilities QueryCapabilities => BoundedIdentityCqlCompiler.Capabilities;

        /// <summary>The holon id under which a catalogue key is returned.</summary>
        public Guid LogicalId(string key) => NativeRecordHolonMapper.StableHolonId(owner, ProviderType.Value, sourceName, key);

        /// <summary>Reads one public record. Throw if the endpoint does not return exactly the record asked for.</summary>
        protected abstract Task<IReadOnlyDictionary<string, object>> ReadRecordAsync(string key, CancellationToken cancellationToken);

        /// <summary>Sends one request and parses a bounded JSON response.</summary>
        protected async Task<JsonDocument> SendJsonAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            using (request)
            using (var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken))
            {
                response.EnsureSuccessStatusCode();
                using var body = await response.Content.ReadAsStreamAsync(cancellationToken);
                using var bounded = new MemoryStream();
                var buffer = new byte[8192];
                int count;
                while ((count = await body.ReadAsync(buffer, 0, buffer.Length, cancellationToken)) != 0)
                {
                    if (bounded.Length + count > MaximumResponseBytes) throw new InvalidDataException("Public response budget exceeded.");
                    bounded.Write(buffer, 0, count);
                }
                return JsonDocument.Parse(bounded.ToArray(), new JsonDocumentOptions { MaxDepth = 32 });
            }
        }

        /// <summary>Activation reads the first catalogue record, proving the endpoint answers.</summary>
        public async Task<OASISResult<bool>> ActivateQuerySourceAsync(CancellationToken cancellationToken)
        {
            try
            {
                if (disposed) throw new ObjectDisposedException(GetType().Name);
                await LoadRecordAsync(catalogue.Keys.Values.First(), cancellationToken);
                IsProviderActivated = true;
                return new OASISResult<bool>(true);
            }
            catch (Exception error)
            {
                IsProviderActivated = false;
                return new OASISResult<bool>
                {
                    IsError = true, ErrorCount = 1, Exception = error,
                    ErrorCode = error is OperationCanceledException ? "CQL_QUERY_CANCELLED" : "CQL_SOURCE_UNAVAILABLE",
                    Message = ProviderName + ": public source activation failed. " + error.Message
                };
            }
        }

        public Task<OASISResult<IReadOnlyList<IHolon>>> ExecuteCosmicQueryAsync<T>(CosmicQueryPlan<T> plan,
            int maximumResults = 100, CancellationToken cancellationToken = default) where T : IHolon
            => ExecutePublicIdentityQueryAsync(plan, maximumResults, cancellationToken);

        private async Task<string> LoadRecordAsync(string key, CancellationToken cancellationToken)
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            deadline.CancelAfter(TimeSpan.FromSeconds(20));
            var fields = new Dictionary<string, object>();
            foreach (var field in await ReadRecordAsync(key, deadline.Token)) fields[field.Key] = field.Value;
            if (!fields.ContainsKey("name")) fields["name"] = key;
            var mapped = NativeRecordHolonMapper.CreateHolon(owner, ProviderType.Value,
                new NativeRecord(sourceName, key, fields), NativeDataMapping.ForSource(sourceName));
            if (mapped.IsError) throw new InvalidDataException(mapped.ErrorCode);
            var holon = mapped.Result;
            holon.CreatedByAvatarId = owner;
            holon.IsPublic = true;
            holon.IsActive = true;
            holon.Children = Array.Empty<IHolon>();
            holon.ProviderUniqueStorageKey[ProviderType.Value] = key;
            return StoredRecordJson.Serialize<IHolon>(holon);
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            IsProviderActivated = false;
            client.Dispose();
        }

        private sealed class CatalogueBackend : IKeyValueBackend
        {
            public bool IsReadOnly => true;
            public Dictionary<string, string> Keys;
            public Func<string, CancellationToken, Task<string>> Read;

            public Task<string> GetAsync(string key, CancellationToken token = default)
                => Keys.TryGetValue(key, out var record) ? Read(record, token) : Task.FromResult<string>(null);

            public Task<IReadOnlyList<string>> ListKeysAsync(string prefix, CancellationToken token = default)
                => Task.FromResult<IReadOnlyList<string>>(Keys.Keys.Where(key => key.StartsWith(prefix, StringComparison.Ordinal)).ToArray());

            // Provider activation through the base class proves the endpoint answers, like query-source activation.
            public Task VerifyAsync(CancellationToken token = default) => Read(Keys.Values.First(), token);

            public Task PutAsync(string key, string value, CancellationToken token = default)
                => Task.FromException(new NotSupportedException("This public source is read-only."));

            public Task DeleteAsync(string key, CancellationToken token = default)
                => Task.FromException(new NotSupportedException("This public source is read-only."));
        }
    }
}
