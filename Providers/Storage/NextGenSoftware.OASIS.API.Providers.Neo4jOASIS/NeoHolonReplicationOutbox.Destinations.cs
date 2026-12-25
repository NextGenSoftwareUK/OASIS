using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.Providers.Neo4jOASIS;

public sealed partial class NeoHolonReplicationOutbox : IHolonReplicationDestinationApprover
{
    public async Task<OASISResult<int>> ApproveDestinationsAsync(HolonReplicationEnrollment enrollment,
        CancellationToken cancellationToken = default)
    {
        var approved = await RecordApprovalsAsync(enrollment, cancellationToken).ConfigureAwait(false);
        if (approved.IsError) return approved;
        foreach (var route in enrollment.NativeRoutes.Where(route =>
                     HolonReplicaRefill.IsTracked(route.TargetStorage.Authority)))
            await FillIfEmptyAsync(NeoDestinationBindings.FileId(route.SourceStorage, route.TargetStorage), cancellationToken)
                .ConfigureAwait(false);
        return approved;
    }

    private Task<OASISResult<int>> RecordApprovalsAsync(HolonReplicationEnrollment enrollment,
        CancellationToken cancellationToken)
        => Execute(async tx => {
            var added = await NeoDestinationBindings.ApproveAsync(tx, enrollment, Guid.NewGuid()).ConfigureAwait(false);
            return (new OASISResult<int>(added), added > 0);
        }, () => {
            ArgumentNullException.ThrowIfNull(enrollment);
            if (_expectedSource == null || enrollment.NativeRoutes.Count == 0 || enrollment.NativeRoutes.Any(route =>
                    route.SourceStorage.BindingFingerprint != _expectedSource.BindingFingerprint))
                throw new ArgumentException("Approvals must name this native-bound source.", nameof(enrollment));
        }, cancellationToken);

    public Task<OASISResult<HolonReplicationDestinationBinding>> ReadDestinationBindingAsync(
        ProviderType targetAuthority, CancellationToken cancellationToken = default)
        => Execute(async tx => {
            CosmicConcurrency.ValidateAuthority(targetAuthority);
            if (_expectedSource == null)
                return (new OASISResult<HolonReplicationDestinationBinding> { IsError = true, ErrorCount = 1,
                    ErrorCode = "COSMIC_DESTINATION_CATALOGUE_SOURCE_REQUIRED",
                    Message = "A native-bound source is required to read approved destinations." }, false);
            if (targetAuthority == _expectedSource.Authority)
                throw new ArgumentException("A destination must use a different authority.", nameof(targetAuthority));
            var known = await NeoDestinationBindings.ReadAsync(tx, _expectedSource, targetAuthority).ConfigureAwait(false);
            return (new OASISResult<HolonReplicationDestinationBinding>(known.Binding), false);
        }, () => { }, cancellationToken);
}
