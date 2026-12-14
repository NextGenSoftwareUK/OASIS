using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.Common;
using Raven.Client.Documents.Operations;

namespace NextGenSoftware.OASIS.API.Providers.RavenDBOASIS;

public partial class RavenDBOASIS : ICosmicStorageIdentityProvider
{
    public async Task<OASISResult<CosmicStorageIdentity>> CaptureStorageIdentityAsync(
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!IsProviderActivated || ProviderType.Value != Core.Enums.ProviderType.RavenDBOASIS)
            return new() { IsError = true, ErrorCount = 1, ErrorCode = "COSMIC_STORAGE_IDENTITY_NOT_READY",
                Message = "Activate RavenDB before enrolling its database for replication." };

        try
        {
            return new(await ReadReplicaStorageIdentityAsync(cancellationToken).ConfigureAwait(false));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception cause)
        {
            return new() { IsError = true, ErrorCount = 1, ErrorCode = "COSMIC_STORAGE_IDENTITY_CAPTURE_FAILED",
                Message = "The RavenDB store identity could not be captured.", Exception = cause };
        }
    }

    private async Task<CosmicStorageIdentity> ReadReplicaStorageIdentityAsync(CancellationToken cancellationToken)
    {
        var store = GetStore();
        var statistics = await store.Maintenance.ForDatabase(_database)
            .SendAsync(new GetStatisticsOperation(), cancellationToken).ConfigureAwait(false);
        // RavenDB's database ID identifies the native database incarnation, not just its name.
        if (string.IsNullOrWhiteSpace(statistics.DatabaseId))
            throw new InvalidDataException("RavenDB did not return its native database ID.");

        var endpoints = store.Urls.Select(url => new Uri(url).GetLeftPart(UriPartial.Authority))
            .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(url => url, StringComparer.OrdinalIgnoreCase);
        var resource = _database.ToLowerInvariant() + "\n" + string.Join("\n", endpoints);
        var fingerprint = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(resource)));
        return new(Core.Enums.ProviderType.RavenDBOASIS, fingerprint, statistics.DatabaseId);
    }
}
