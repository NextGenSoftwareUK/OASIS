using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.Providers.TursoOASIS;

public partial class TursoOASIS
{
    public static TursoOASIS ForOwnedSandboxQueries(string readerToken, string catalogue)
    {
        var ids = catalogue.Split(',').Select(value => Guid.ParseExact(value, "D")).ToArray();
        if (ids.Length != 3 || ids.Contains(Guid.Empty) || ids.Distinct().Count() != ids.Length)
            throw new ArgumentException("The owned Turso fixture needs three distinct public record IDs.", nameof(catalogue));

        return new OwnedSandboxReadSource(readerToken, ids);
    }

    private sealed class OwnedSandboxReadSource : TursoOASIS, ICosmicQueryStorageProvider,
        ICosmicReadOnlyQueryActivation, IDisposable
    {
        private readonly BoundedPublicKeyValueQuery _query;
        private readonly Guid _probe;

        public OwnedSandboxReadSource(string readerToken, Guid[] ids)
            : base("http://turso:8080", readerToken, ownedQuery: true)
        {
            _probe = ids[0];
            _query = new(QueryProviderType, ReadHolonAsync, maximumConcurrentReads: 2, admittedRecordIds: ids.ToHashSet());
        }

        public ProviderType QueryProviderType => Core.Enums.ProviderType.TursoOASIS;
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

        private async Task<string> ReadHolonAsync(Guid id, CancellationToken cancellationToken)
        {
            var key = id.ToString("D");
            var reply = await ((TursoOASIS)this).ExecuteSqlAsync(
                "SELECT id, data_json FROM oasis_holons WHERE id = ? AND is_deleted = 0 LIMIT 2",
                new() { Arg(key) }, cancellationToken);
            if (reply.Cols is not { Count: 2 } || reply.Cols[0].Name != "id" || reply.Cols[1].Name != "data_json" ||
                reply.Rows == null || reply.Rows.Count > 1)
                throw new InvalidDataException("The owned Turso read did not return its exact native identity projection.");
            if (reply.Rows.Count == 0) return null;
            var row = reply.Rows[0];
            if (row.Count != 2 || row[0].Type != "text" || row[0].Value != key ||
                row[1].Type != "text" || row[1].Value == null)
                throw new InvalidDataException("The owned Turso row did not match the requested key and canonical value.");
            return row[1].Value;
        }

        public void Dispose() => ((TursoOASIS)this)._http.Dispose();
    }
}
