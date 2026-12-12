using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.Providers.ScuttlebuttOASIS;

public partial class ScuttlebuttOASIS
{
    public static ScuttlebuttOASIS ForOwnedSandboxQueries(string readerToken, string catalogue)
    {
        var ids = catalogue.Split(',').Select(value => Guid.ParseExact(value, "D")).ToArray();
        if (ids.Length != 3 || ids.Contains(Guid.Empty) || ids.Distinct().Count() != ids.Length)
            throw new ArgumentException("The owned Scuttlebutt fixture needs three distinct public record IDs.", nameof(catalogue));

        var key = PersistedPrivateKeyValueBackend.ResolveEnvironmentKey("CQL_SCUTTLEBUTT_LOCAL_STORAGE_KEY");
        var transport = new HttpClientHandler { UseProxy = false };
        try
        {
            return new OwnedSandboxReadSource(readerToken, key, ids, transport);
        }
        catch
        {
            transport.Dispose();
            throw;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }
    }

    private sealed class OwnedSandboxReadSource : ScuttlebuttOASIS, ICosmicQueryStorageProvider,
        ICosmicReadOnlyQueryActivation, IDisposable
    {
        private readonly BoundedPublicKeyValueQuery _query;
        private readonly Guid _probe;
        private readonly HttpClientHandler _transport;

        public OwnedSandboxReadSource(string readerToken, byte[] key, Guid[] ids, HttpClientHandler transport)
            : base(CreateBackend("http://scuttlebutt:18904", readerToken, key, transport))
        {
            _transport = transport;
            _probe = ids[0];
            _query = new(QueryProviderType, (id, token) => Backend.GetAsync(RecordKey("holon", id), token),
                maximumConcurrentReads: 2, admittedRecordIds: ids.ToHashSet());
        }

        public ProviderType QueryProviderType => Core.Enums.ProviderType.ScuttlebuttOASIS;
        public CosmicQueryCapabilities QueryCapabilities => BoundedIdentityCqlCompiler.Capabilities;

        public async Task<OASISResult<bool>> ActivateQuerySourceAsync(CancellationToken cancellationToken = default)
        {
            IsProviderActivated = false;
            var result = await _query.VerifyProbeAsync(_probe, cancellationToken);
            IsProviderActivated = !result.IsError && result.Result;
            return result;
        }

        public override Task<OASISResult<bool>> ActivateProviderAsync() => ActivateQuerySourceAsync();

        public Task<OASISResult<IReadOnlyList<IHolon>>> ExecuteCosmicQueryAsync<T>(
            CosmicQueryPlan<T> plan, int maximumResults = 100,
            CancellationToken cancellationToken = default) where T : IHolon
            => _query.ExecuteAsync(plan, maximumResults, IsProviderActivated, IsVersionControlEnabled, cancellationToken);

        public void Dispose()
        {
            ((IDisposable)Backend).Dispose();
            _transport.Dispose();
        }
    }
}
