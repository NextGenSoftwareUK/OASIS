using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.Providers.MongoDBOASIS;

public partial class MongoDBOASIS : IConditionalHolonPropertyStorageProvider,IBoundAtomicHolonReplicationStorageProvider
{
    public OASISResult<IEnumerable<IHolon>> ExecuteReplicatingHolonWrite(ConditionalHolonWriteRequest request,HolonReplicationEnrollment enrollment)
        =>ExecuteReplicatingHolonWriteAsync(request,enrollment).GetAwaiter().GetResult();

    public Task<OASISResult<IEnumerable<IHolon>>> ExecuteReplicatingHolonWriteAsync(ConditionalHolonWriteRequest request,
        HolonReplicationEnrollment enrollment,CancellationToken cancellationToken=default)
        =>enrollment==null ? Task.FromResult(new OASISResult<IEnumerable<IHolon>>{IsError=true,ErrorCount=1,
            ErrorCode="COSMIC_REPLICATION_ENROLLMENT_REQUIRED",Message="Atomic replication requires explicit enrollment."})
            :ExecuteConditionalCoreAsync(request,enrollment,cancellationToken);

    public OASISResult<IEnumerable<IHolon>> ExecuteConditionalHolonPropertyWrite(ConditionalHolonPropertyWriteRequest request)
        =>ExecuteConditionalHolonPropertyWriteAsync(request).GetAwaiter().GetResult();
    public Task<OASISResult<IEnumerable<IHolon>>> ExecuteConditionalHolonPropertyWriteAsync(
        ConditionalHolonPropertyWriteRequest request,CancellationToken cancellationToken=default)
        =>ExecuteConditionalCoreAsync(request?.WriteRequest,request?.WriteRequest.Write.ReplicationEnrollment,cancellationToken,request);

    public OASISResult<IEnumerable<IHolon>> ExecuteConditionalHolonWrite(ConditionalHolonWriteRequest request)
        => ExecuteConditionalHolonWriteAsync(request).GetAwaiter().GetResult();

    public Task<OASISResult<IEnumerable<IHolon>>> ExecuteConditionalHolonWriteAsync(
        ConditionalHolonWriteRequest request, CancellationToken cancellationToken = default)
        =>ExecuteConditionalCoreAsync(request,request?.Write.ReplicationEnrollment,cancellationToken);

    private Task<OASISResult<IEnumerable<IHolon>>> ExecuteConditionalCoreAsync(ConditionalHolonWriteRequest request,
        HolonReplicationEnrollment enrollment,CancellationToken cancellationToken,ConditionalHolonPropertyWriteRequest propertyWrite=null,CosmicStorageIdentity expectedSource=null)
        =>ExecuteConcreteConditionalOwnerAsync(request,enrollment,cancellationToken,propertyWrite,expectedSource);

}
