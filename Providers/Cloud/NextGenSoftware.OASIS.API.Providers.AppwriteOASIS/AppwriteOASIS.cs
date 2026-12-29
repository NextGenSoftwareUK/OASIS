using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Net.Http;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.API.Providers.AppwriteOASIS
{
    /// <summary>
    /// OASIS provider for Appwrite (cloud or self-hosted) over the Databases REST API.
    ///
    /// Avatars, avatar details, holons and their indexes are stored by the shared
    /// <see cref="KeyValueStorageProviderBase"/> as one Appwrite document per key in a single collection.
    ///
    /// Pre-requisites (see the integration fixture script for an automated example):
    ///   1. A Database (databaseId) and a Collection (collectionId) in it with document security off.
    ///   2. Collection attributes: key (string, size 255, required) and value (string, large size, required),
    ///      plus a key index on "key" for prefix listing.
    ///   3. An API key with documents.read, documents.write and collections.read scopes.
    /// </summary>
    public partial class AppwriteOASIS : KeyValueStorageProviderBase, IOASISDBStorageProvider
    {
        public static AppwriteOASIS ForOwnedSandboxQueries(HttpClient http, string readerKey, Guid probeId)
            => new OwnedSandboxReadSource(http, readerKey, probeId);

        private sealed class OwnedSandboxReadSource : AppwriteOASIS, ICosmicQueryStorageProvider, ICosmicReadOnlyQueryActivation
        {
            private readonly Guid probeId;
            private readonly BoundedPublicKeyValueQuery query;

            internal OwnedSandboxReadSource(HttpClient http, string readerKey, Guid probeId)
                : base("http://appwrite/v1", "oasisfixture", readerKey, "oasis", "catalogue", http)
            {
                if (probeId == Guid.Empty) throw new ArgumentException("A known native Appwrite record is required.", nameof(probeId));
                this.probeId = probeId;
                query = new(QueryProviderType, (id, ct) => Backend.GetAsync(HolonKey(id), ct), maximumConcurrentReads: 3);
            }

            public ProviderType QueryProviderType => Core.Enums.ProviderType.AppwriteOASIS;
            public CosmicQueryCapabilities QueryCapabilities => BoundedIdentityCqlCompiler.Capabilities;

            public override Task<OASISResult<bool>> ActivateProviderAsync() => ActivateQuerySourceAsync(default);

            public async Task<OASISResult<bool>> ActivateQuerySourceAsync(CancellationToken cancellationToken)
            {
                IsProviderActivated = false;
                var result = await query.VerifyProbeAsync(probeId, cancellationToken);
                IsProviderActivated = !result.IsError && result.Result;
                return result;
            }

            public Task<OASISResult<IReadOnlyList<IHolon>>> ExecuteCosmicQueryAsync<T>(
                CosmicQueryPlan<T> plan, int maximumResults = 100, CancellationToken cancellationToken = default)
                where T : IHolon
                => query.ExecuteAsync(plan, maximumResults, IsProviderActivated, IsVersionControlEnabled, cancellationToken);
        }

        /// <param name="appwriteUrl">API endpoint, e.g. "https://cloud.appwrite.io/v1" or "http://127.0.0.1/v1".</param>
        /// <param name="projectId">Appwrite project ID.</param>
        /// <param name="apiKey">Appwrite API key with document scopes.</param>
        /// <param name="databaseId">Database containing the OASIS collection.</param>
        /// <param name="collectionId">Collection holding one document per OASIS key.</param>
        public AppwriteOASIS(string appwriteUrl, string projectId, string apiKey, string databaseId, string collectionId = "oasis")
            : this(appwriteUrl, projectId, apiKey, databaseId, collectionId, new NextGenSoftware.OASIS.Providers.Shared.ProviderHttpClient()) { }

        public AppwriteOASIS(string appwriteUrl, string projectId, string apiKey, string databaseId, string collectionId, HttpClient httpClient)
            : base(new AppwriteDocumentBackend(appwriteUrl, projectId, apiKey, databaseId, collectionId, httpClient))
        {
            ProviderName = "AppwriteOASIS";
            ProviderDescription = "Appwrite provider: OASIS avatars and holons as Appwrite documents (Databases REST API).";
            ProviderType = new EnumValue<ProviderType>(Core.Enums.ProviderType.AppwriteOASIS);
            ProviderCategory = new EnumValue<ProviderCategory>(Core.Enums.ProviderCategory.StorageLocalAndNetwork);
        }
    }
}
