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
using Raven.Client.Exceptions;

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
            var identity = await ReadReplicaStorageIdentityAsync(cancellationToken).ConfigureAwait(false);
            using var session = GetStore().OpenAsyncSession();
            session.Advanced.UseOptimisticConcurrency = true;
            var binding = await session.LoadAsync<ReplicaJournalDoc>(ReplicaBindingId, cancellationToken).ConfigureAwait(false);
            if (binding == null)
            {
                try
                {
                    await session.StoreAsync(new ReplicaJournalDoc { Fingerprint = identity.BindingFingerprint },
                        string.Empty, ReplicaBindingId, cancellationToken).ConfigureAwait(false);
                    await session.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                }
                catch (ConcurrencyException)
                {
                    using var retry = GetStore().OpenAsyncSession();
                    binding = await retry.LoadAsync<ReplicaJournalDoc>(ReplicaBindingId, cancellationToken).ConfigureAwait(false);
                    if (binding?.Fingerprint != identity.BindingFingerprint) throw;
                }
            }
            else if (binding.Fingerprint != identity.BindingFingerprint)
            {
                throw new InvalidDataException("RavenDB replica binding belongs to a different database incarnation.");
            }
            return new(identity);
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
