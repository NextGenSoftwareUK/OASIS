using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MongoDB.Bson;
using MongoDB.Driver;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;
using NativeRepository=NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.Repositories.HolonRepository;

namespace NextGenSoftware.OASIS.API.Providers.MongoDBOASIS;

public partial class MongoDBOASIS
{
    private async Task<OASISResult<ConditionalHolonWriteOutcome>> ReadConcreteConditionalOutcomeAsync(
        ConditionalHolonWriteRequest original,CosmicStorageIdentity expectedSource,bool requireBinding,CancellationToken cancellationToken,
        ConditionalHolonReceiptEvidenceRequest evidenceRequest,ConditionalHolonPropertyWriteRequest propertyWrite)
    {
        var result=new OASISResult<ConditionalHolonWriteOutcome>();IClientSessionHandle session=null;
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);deadline.CancelAfter(TimeSpan.FromSeconds(30));
        var clock=System.Diagnostics.Stopwatch.StartNew();
        AggregateOptions Options()
        {
            deadline.Token.ThrowIfCancellationRequested();var remaining=TimeSpan.FromSeconds(30)-clock.Elapsed;
            if(remaining<=TimeSpan.Zero)throw new Repositories.MongoCqlGraphTimeoutException();
            return new AggregateOptions{Collation=Collation.Simple,MaxTime=TimeSpan.FromMilliseconds(Math.Ceiling(remaining.TotalMilliseconds)),BatchSize=16,AllowDiskUse=false};
        }
        try
        {
            if(original==null)throw new ArgumentNullException(nameof(original));
            if(requireBinding&&expectedSource==null)throw new ArgumentNullException(nameof(expectedSource));
            if(propertyWrite!=null&&!ReferenceEquals(propertyWrite.WriteRequest,original))throw new ArgumentException("Selected status intent belongs to another original request.");
            var enrolled=original.Write.ReplicationEnrollment?.SourceStorageIdentity;
            if(expectedSource!=null&&(expectedSource.Authority!=Core.Enums.ProviderType.MongoDBOASIS
                ||enrolled!=null&&enrolled.BindingFingerprint!=expectedSource.BindingFingerprint))
                throw new InvalidDataException("The original status request changed its source binding.");
            expectedSource??=enrolled;
            if(!IsProviderActivated||_holonRepository is not NativeRepository repository)throw new InvalidOperationException("Activate the native Mongo repository before status reads.");
            var input=NativeRepository.CaptureConcreteConditionalInput(original);
            // This is the supplied logical observation input, deliberately not
            // today's row or the provider's normalized native receipt hash.
            var logicalFingerprint=ConditionalHolonPlan.ObservationFingerprint(input.Request);
            session=await repository.OpenHeldTransactionAsync(deadline.Token).ConfigureAwait(false);
            var observed=await repository.ObserveConcreteConditionalAsync(input,session,Options,deadline.Token).ConfigureAwait(false);
            if(expectedSource!=null&&observed.Source.Catalog.StorageIdentity.BindingFingerprint!=expectedSource.BindingFingerprint)
                throw new InvalidDataException("The receipt is observed on another physical source.");
            var request=observed.Request;
            var selected=propertyWrite==null?null:new ConditionalHolonPropertyWriteRequest(request,propertyWrite.Selections);
            var plan=selected!=null?ConditionalHolonPlan.CreatePropertyWrite(selected,Core.Enums.ProviderType.MongoDBOASIS,observed.Capture)
                :request.Write.ReplicationEnrollment==null?ConditionalHolonPlan.Create(request,Core.Enums.ProviderType.MongoDBOASIS,observed.Capture)
                :ConditionalHolonPlan.CreateReplicating(request,Core.Enums.ProviderType.MongoDBOASIS,request.Write.ReplicationEnrollment,observed.Capture);
            HolonCommittedDelta delta=null;ConditionalHolonReceiptEvidence evidence=null;
            var state=ConditionalHolonReceiptState.Absent;
            var receipt=observed.Receipt;
            if(receipt!=null)
            {
                if(!receipt.TryGetValue("Fingerprint",out var fingerprint)||!fingerprint.IsString||fingerprint.AsString!=plan.Fingerprint
                    ||!receipt.TryGetValue("ResultJson",out var json)||!json.IsString)
                    throw new InvalidDataException("The source receipt differs from its original native operation.");
                var roots=ConditionalHolonReceipt.Read(json.AsString,plan,out delta);
                if(evidenceRequest!=null)evidence=ConditionalHolonReceiptEvidenceProjection.Create(evidenceRequest,roots,logicalFingerprint);
                state=ConditionalHolonReceiptState.Committed;
            }
            result.Result=new ConditionalHolonWriteOutcome(plan.OperationId,plan.ActorId,plan.Authority,plan.Operation,state,delta?.SummaryJson,evidence);
            result.IsLoaded=true;
            if(observed.Source.Catalog.Manifests.Count!=0)
            {
                result.MetaData??=new Dictionary<string,string>();
                result.MetaData[CosmicConcreteTypeRoute.StorageBindingResultKey]=observed.Source.Catalog.StorageIdentity.BindingFingerprint;
            }
        }
        catch(Exception cause)
        {
            result.IsError=true;result.ErrorCount=Math.Max(1,result.ErrorCount);result.Exception=cause;
            result.ErrorCode=cause is OperationCanceledException?"COSMIC_OPERATION_STATUS_CANCELLED":"COSMIC_OPERATION_STATUS_UNVERIFIED";
            result.Message="The original source receipt could not be verified; no mutation, repair or replay was attempted.";
        }
        finally
        {
            if(session!=null)
            {
                try{if(session.IsInTransaction)await session.AbortTransactionAsync(CancellationToken.None).ConfigureAwait(false);}
                catch(Exception cleanup){RecordCleanup(cleanup);}
                try{session.Dispose();}catch(Exception cleanup){RecordCleanup(cleanup);}
            }
        }
        return result;

        void RecordCleanup(Exception cleanup)
        {
            result.Exception=result.Exception==null?cleanup:new AggregateException(result.Exception,cleanup);
            if(result.IsLoaded&&!result.IsError){result.IsWarning=true;result.WarningCount++;}
            else{result.IsError=true;result.ErrorCount=Math.Max(1,result.ErrorCount);}
        }
    }
}
