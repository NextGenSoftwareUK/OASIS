using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.Providers.PinotOASIS;

public partial class PinotOASIS : ICosmicQueryStorageProvider
{
    public static PinotOASIS ForOwnedSandboxQueries(string catalogue)
    {
        var ids = catalogue.Split(',').Select(value => Guid.ParseExact(value, "D")).ToArray();
        if (ids.Length != 3 || ids.Contains(Guid.Empty) || ids.Distinct().Count() != ids.Length)
            throw new ArgumentException("The owned Pinot fixture needs three distinct public record IDs.", nameof(catalogue));

        return new OwnedSandboxReadSource(ids);
    }

    private sealed class OwnedSandboxReadSource : PinotOASIS, ICosmicReadOnlyQueryActivation, IDisposable
    {
        private readonly BoundedPublicKeyValueQuery _query;
        private readonly Guid _probe;

        public OwnedSandboxReadSource(Guid[] ids)
            : base(new PinotKeyValueBackend("http://pinot:8000", "http://pinot:9000", "oasis_sandbox", readOnly: true))
        {
            _probe = ids[0];
            _query = new(QueryProviderType, (id, token) => Backend.GetAsync(RecordKey("holon", id), token),
                maximumConcurrentReads: 2, admittedRecordIds: ids.ToHashSet());
        }

        public override ProviderType QueryProviderType => Core.Enums.ProviderType.PinotOASIS;
        public override CosmicQueryCapabilities QueryCapabilities => BoundedIdentityCqlCompiler.Capabilities;

        public async Task<OASISResult<bool>> ActivateQuerySourceAsync(CancellationToken cancellationToken = default)
        {
            IsProviderActivated = false;
            var result = await _query.VerifyProbeAsync(_probe, cancellationToken);
            IsProviderActivated = !result.IsError && result.Result;
            return result;
        }

        public override Task<OASISResult<bool>> ActivateProviderAsync() => ActivateQuerySourceAsync();

        public override Task<OASISResult<IReadOnlyList<IHolon>>> ExecuteCosmicQueryAsync<T>(
            CosmicQueryPlan<T> plan, int maximumResults = 100,
            CancellationToken cancellationToken = default)
            => _query.ExecuteAsync(plan, maximumResults, IsProviderActivated, IsVersionControlEnabled, cancellationToken);

        public void Dispose() => ((PinotKeyValueBackend)Backend).Dispose();
    }
}
