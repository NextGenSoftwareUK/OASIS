using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;
using NextGenSoftware.OASIS.API.Core.Configuration;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.MongoDBOASIS;

public sealed partial class MongoHolonReplicationOutbox : IHolonReplicaHostLifecycle
{
    public Task<OASISResult<HolonReplicaFileState>> RenewDestinationAsync(CosmicStorageIdentity target, TimeSpan retireAfter,
        CancellationToken cancellationToken = default)
        => RenewDestinationAsync(target, retireAfter, null, DateTime.UtcNow, cancellationToken);

    public async Task<OASISResult<HolonReplicaFileState>> RenewDestinationAsync(CosmicStorageIdentity target, TimeSpan retireAfter,
        string hostInstanceId, DateTime utcNow, CancellationToken cancellationToken = default)
    {
        // A refill batch updates the same approval document while this runs. A write conflict aborts the transaction
        // before commit, so it is run again; otherwise that pass would write no caught-up mark for the file.
        for (var attempt = 1; ; attempt++)
        {
            var renewed = await Mutate(async session => {
                var state = await MongoDestinationBindings.RenewAsync(_database, session, _expectedSource, target,
                    retireAfter, hostInstanceId, utcNow, cancellationToken).ConfigureAwait(false);
                return (new OASISResult<HolonReplicaFileState>(state), true);
            }, cancellationToken, () => {
                ArgumentNullException.ThrowIfNull(target);
                if (_expectedSource == null || target.Authority == _expectedSource.Authority)
                    throw new ArgumentException("A native-bound source and a different target are required.", nameof(target));
                if (retireAfter < TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(retireAfter));
            }).ConfigureAwait(false);
            if (!renewed.IsError || renewed.ErrorCode != "COSMIC_OUTBOX_CONCURRENT_WRITE" || attempt == 5) return renewed;
            await Task.Delay(TimeSpan.FromMilliseconds(20 * attempt), cancellationToken).ConfigureAwait(false);
        }
    }

    public Task<OASISResult<IReadOnlyList<HolonReplicationDestinationBinding>>> ReadDestinationBindingsAsync(
        ProviderType targetAuthority, CancellationToken cancellationToken = default)
        => Observe(async session => {
            CosmicConcurrency.ValidateAuthority(targetAuthority);
            if (_expectedSource == null || targetAuthority == _expectedSource.Authority)
                throw new ArgumentException("A native-bound source and a different target are required.", nameof(targetAuthority));
            var known = await MongoDestinationBindings.ReadAllAsync(_database, session, _expectedSource,
                targetAuthority, cancellationToken).ConfigureAwait(false);
            return new OASISResult<IReadOnlyList<HolonReplicationDestinationBinding>> { Result = known.Bindings };
        }, cancellationToken);

    public async Task<OASISResult<int>> ApproveDestinationsAsync(HolonReplicationEnrollment enrollment,
        CancellationToken cancellationToken = default)
    {
        var approved = await RecordApprovalsAsync(enrollment, cancellationToken).ConfigureAwait(false);
        if (approved.IsError) return approved;
        foreach (var route in enrollment.NativeRoutes.Where(route =>
                     HolonReplicationRoutes.IsPerHostStore(route.TargetStorage.Authority)))
            await MongoDestinationBindings.FillIfEmptyAsync(_database,
                MongoDestinationBindings.FileId(route.SourceStorage, route.TargetStorage), cancellationToken).ConfigureAwait(false);
        return approved;
    }

    private Task<OASISResult<int>> RecordApprovalsAsync(HolonReplicationEnrollment enrollment,
        CancellationToken cancellationToken)
        => Mutate(async session => {
            var added = await MongoDestinationBindings.ApproveAsync(_database, session, enrollment,
                Guid.NewGuid(), cancellationToken).ConfigureAwait(false);
            return (new OASISResult<int>(added), added > 0);
        }, cancellationToken, () => {
            ArgumentNullException.ThrowIfNull(enrollment);
            if (_expectedSource == null || enrollment.NativeRoutes.Count == 0 || enrollment.NativeRoutes.Any(route =>
                    route.SourceStorage.BindingFingerprint != _expectedSource.BindingFingerprint))
                throw new ArgumentException("Approvals must name this native-bound source.", nameof(enrollment));
        });

    public Task<OASISResult<HolonReplicationDestinationBinding>> ReadDestinationBindingAsync(
        ProviderType targetAuthority, CancellationToken cancellationToken = default)
        => Observe(async session => {
            CosmicConcurrency.ValidateAuthority(targetAuthority);
            if (_expectedSource == null)
                return new OASISResult<HolonReplicationDestinationBinding> { IsError = true, ErrorCount = 1,
                    ErrorCode = "COSMIC_DESTINATION_CATALOGUE_SOURCE_REQUIRED",
                    Message = "A native-bound source is required to read approved destinations." };
            if (targetAuthority == _expectedSource.Authority)
                throw new ArgumentException("A destination must use a different authority.", nameof(targetAuthority));
            var known = await MongoDestinationBindings.ReadAsync(_database, session, _expectedSource,
                targetAuthority, cancellationToken).ConfigureAwait(false);
            return new OASISResult<HolonReplicationDestinationBinding>(known.Binding);
        }, cancellationToken);
}
