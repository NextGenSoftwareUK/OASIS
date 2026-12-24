using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.Providers.MinIOOASIS;

public partial class MinIOOASIS : NextGenSoftware.OASIS.API.Core.Interfaces.IPrivateAccountStore, ICosmicQueryStorageProvider
{
    public ProviderType QueryProviderType => StorageProviderType;
    public CosmicQueryCapabilities QueryCapabilities => BoundedIdentityCqlCompiler.Capabilities;

    public Task<OASISResult<IReadOnlyList<IHolon>>> ExecuteCosmicQueryAsync<T>(
        CosmicQueryPlan<T> plan, int maximumResults = 100,
        CancellationToken cancellationToken = default) where T : IHolon
        => ExecuteBoundedObjectQueryAsync(plan, QueryProviderType, "MinIO", maximumResults, cancellationToken);

    public static MinIOOASIS ForOwnedSandboxQueries(string password, Guid probeId)
        => new OwnedSandboxReadSource(password, probeId);

    private sealed class OwnedSandboxReadSource(string password, Guid probeId) :
        MinIOOASIS("http://minio:9000", "oasisreader", password,
            () => PersistedPrivateKeyValueBackend.ResolveEnvironmentKey("CQL_MINIO_LOCAL_STORAGE_KEY"),
            "oasis-sandbox"), ICosmicReadOnlyQueryActivation
    {
        public async Task<OASISResult<bool>> ActivateQuerySourceAsync(CancellationToken cancellationToken)
        {
            IsProviderActivated = false;
            try
            {
                using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                deadline.CancelAfter(TimeSpan.FromSeconds(15));
                var stored = await Backend.GetAsync(RecordKey("holon", probeId), deadline.Token);
                var record = stored == null ? null : OasisJson.DeserializeStored<Holon>(stored);
                if (record == null || record.Id != probeId || !record.IsPublic || record.IsDeleted)
                    throw new InvalidDataException("The native MinIO teaching record did not match its exact public identity.");

                IsProviderActivated = true;
                return new(true);
            }
            catch (Exception error)
            {
                return new(false)
                {
                    IsError = true,
                    ErrorCount = 1,
                    Exception = error,
                    ErrorCode = cancellationToken.IsCancellationRequested ? "CQL_QUERY_CANCELLED" : "CQL_SOURCE_UNAVAILABLE",
                    Message = "The owned MinIO query source could not be activated."
                };
            }
        }
    }
}
