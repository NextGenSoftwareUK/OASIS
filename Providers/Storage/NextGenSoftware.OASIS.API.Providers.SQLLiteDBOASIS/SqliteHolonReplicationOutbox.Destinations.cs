using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Configuration;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS;

public sealed partial class SqliteHolonReplicationOutbox : IHolonReplicationDestinationApprover
{
    public Task<OASISResult<int>> ApproveDestinationsAsync(HolonReplicationEnrollment enrollment,
        CancellationToken cancellationToken=default)
        =>Execute(()=>
        {
            ArgumentNullException.ThrowIfNull(enrollment);
            if(_expectedSource==null || enrollment.NativeRoutes.Count==0 || enrollment.NativeRoutes.Any(route=>
                    route.SourceStorage.BindingFingerprint!=_expectedSource.BindingFingerprint))
                throw new ArgumentException("Approvals must name this native-bound source.",nameof(enrollment));
            using var connection=Open();using var transaction=connection.BeginTransaction(deferred:false);
            ValidateSource(connection,transaction);
            var added=SqliteDestinationBindings.Approve(connection,transaction,enrollment,Guid.NewGuid());
            cancellationToken.ThrowIfCancellationRequested();transaction.Commit();
            return new OASISResult<int>(added);
        },cancellationToken);

    public Task<OASISResult<HolonReplicationDestinationBinding>> ReadDestinationBindingAsync(ProviderType targetAuthority,
        CancellationToken cancellationToken=default)
        =>Execute(()=>
        {
            CosmicConcurrency.ValidateAuthority(targetAuthority);
            if(_expectedSource==null)
                return new OASISResult<HolonReplicationDestinationBinding> {IsError=true,ErrorCount=1,
                    ErrorCode="COSMIC_DESTINATION_CATALOGUE_SOURCE_REQUIRED",Message="A native-bound source is required to read approved destinations."};
            if(targetAuthority==_expectedSource.Authority)throw new ArgumentException("A destination must use a different authority.",nameof(targetAuthority));
            using var connection=Open();using var transaction=connection.BeginTransaction(deferred:true);
            ValidateSource(connection,transaction);
            return new OASISResult<HolonReplicationDestinationBinding>(SqliteDestinationBindings.Read(connection,transaction,
                _expectedSource,targetAuthority,out _));
        },cancellationToken);
}
