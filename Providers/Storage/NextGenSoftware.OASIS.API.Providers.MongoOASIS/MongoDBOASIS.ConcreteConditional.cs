using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MongoDB.Bson;
using MongoDB.Driver;
using NextGenSoftware.Logging;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;
using NativeRepository=NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.Repositories.HolonRepository;

namespace NextGenSoftware.OASIS.API.Providers.MongoDBOASIS;

public partial class MongoDBOASIS
{
    private async Task<OASISResult<IEnumerable<IHolon>>> ExecuteConcreteConditionalOwnerAsync(ConditionalHolonWriteRequest request,
        HolonReplicationEnrollment enrollment,CancellationToken cancellationToken,ConditionalHolonPropertyWriteRequest propertyWrite,
        CosmicStorageIdentity expectedSource)
    {
        var result=new OASISResult<IEnumerable<IHolon>>();IClientSessionHandle session=null;
        var commitAttempted=false;var durableAcknowledgement=false;string sessionId=null;long transactionNumber=0;
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);deadline.CancelAfter(TimeSpan.FromSeconds(30));
        var phase = "validate-write";
        var clock=System.Diagnostics.Stopwatch.StartNew();
        AggregateOptions Options()
        {
            deadline.Token.ThrowIfCancellationRequested();var remaining=TimeSpan.FromSeconds(30)-clock.Elapsed;
            if(remaining<=TimeSpan.Zero)throw new Repositories.MongoCqlGraphTimeoutException();
            return new AggregateOptions{Collation=Collation.Simple,MaxTime=TimeSpan.FromMilliseconds(Math.Ceiling(remaining.TotalMilliseconds)),BatchSize=16,AllowDiskUse=false};
        }
        try
        {
            // A cancelled caller is reported as cancelled, before any admission outcome.
            cancellationToken.ThrowIfCancellationRequested();
            if(request==null)throw new ArgumentNullException(nameof(request));
            if(!IsProviderActivated||_holonRepository is not NativeRepository repository)
                throw new InvalidOperationException("Activate the native MongoDB repository before conditional writes.");
            if(propertyWrite!=null&&!ReferenceEquals(propertyWrite.WriteRequest,request))
                throw new ArgumentException("Selected property intent belongs to another request.");
            var input=NativeRepository.CaptureConcreteConditionalInput(request);
            phase = "open-transaction";
            session=await repository.OpenHeldTransactionAsync(deadline.Token).ConfigureAwait(false);
            phase = "observe-write";
            var observed=await repository.ObserveConcreteConditionalAsync(input,session,Options,deadline.Token).ConfigureAwait(false);
            phase = "plan-write";
            var normalized=observed.Request;
            var selected=propertyWrite==null?null:new ConditionalHolonPropertyWriteRequest(normalized,propertyWrite.Selections);
            var plan=selected!=null?ConditionalHolonPlan.CreatePropertyWrite(selected,Core.Enums.ProviderType.MongoDBOASIS,observed.Capture)
                :enrollment==null?ConditionalHolonPlan.Create(normalized,Core.Enums.ProviderType.MongoDBOASIS,observed.Capture)
                :ConditionalHolonPlan.CreateReplicating(normalized,Core.Enums.ProviderType.MongoDBOASIS,enrollment,observed.Capture);
            phase = "save-graph";
            result=await SaveGraphsAtomicAsync(normalized.Roots,normalized.SaveChildren,normalized.Recursive,normalized.MaxChildDepth,0,
                plan,normalized.Write.ActorId,deadline.Token,expectedStorage:expectedSource??enrollment?.SourceStorageIdentity,
                ambient:session,concreteObservation:observed).ConfigureAwait(false);
            if(result==null)throw new InvalidOperationException("The native write owner returned no outcome.");
            if(result.IsError)
            {
                if(session.IsInTransaction)await session.AbortTransactionAsync(CancellationToken.None).ConfigureAwait(false);
                return result;
            }
            if(observed.IsReplay)
            {
                // Existing receipt is the acknowledgement. Admission/fence touches
                // are aborted, never committed as another copy of the mutation.
                durableAcknowledgement=true;
                if(session.IsInTransaction)await session.AbortTransactionAsync(CancellationToken.None).ConfigureAwait(false);
                return result;
            }
            sessionId=session.ServerSession.Id.ToJson();transactionNumber=session.WrappedCoreSession.CurrentTransaction.TransactionNumber;
            commitAttempted=true;await session.CommitTransactionAsync(deadline.Token).ConfigureAwait(false);
            durableAcknowledgement=true;
        }
        catch(Exception cause)
        {
            if(durableAcknowledgement)
            {
                result.IsWarning=true;result.WarningCount++;result.Exception=cause;
                result.Message="Mongo committed receipt was verified, but read-owner cleanup failed.";
            }
            else
            {
                result.IsError=true;result.ErrorCount=Math.Max(1,result.ErrorCount);result.IsSaved=false;result.IsDeleted=false;
                result.HasAnyHolonsChanged=false;result.SavedCount=0;result.DeletedCount=0;result.Result=null;
                result.ErrorCode=commitAttempted?"COSMIC_WRITE_RECONCILIATION_REQUIRED"
                    :cause is OperationCanceledException?"COSMIC_CONDITIONAL_WRITE_CANCELLED":"COSMIC_CONDITIONAL_WRITE_INVALID";
                result.Exception=commitAttempted?new MongoTransactionReconciliationException(sessionId,transactionNumber,cause):cause;
                result.Message=commitAttempted?"Mongo commit outcome requires reconciliation; no retry was attempted.":"Mongo conditional native admission failed.";
                if(!commitAttempted&&session?.IsInTransaction==true)
                    try{await session.AbortTransactionAsync(CancellationToken.None).ConfigureAwait(false);}
                    catch(Exception abort){result.ErrorCode="COSMIC_WRITE_RECONCILIATION_REQUIRED";result.Exception=new AggregateException(cause,abort);}
                if (!commitAttempted && cause is not OperationCanceledException)
                {
                    var diagnostic = $"Mongo conditional native admission failed at {phase}: {cause.GetType().Name}.";
                    if (cause is MongoCommandException command)
                    {
                        // Only emit known command names, never command arguments or exception text.
                        var commandName = command.Command is { ElementCount: > 0 } requestCommand
                            ? requestCommand.GetElement(0).Name switch
                            {
                                "find" when requestCommand.Contains("collectionUUID") => "find with collection UUID",
                                "find" => "find",
                                "aggregate" => "aggregate",
                                "getMore" => "getMore",
                                "listCollections" => "listCollections",
                                _ => "other"
                            }
                            : "unknown";
                        diagnostic = $"Mongo conditional native admission failed at {phase}: {cause.GetType().Name}, server code {command.Code}, command {commandName}.";
                    }
                    // OASIS's own validators (ArgumentException) describe the rejected input and carry no
                    // connection or command data, so their text is safe to show. Driver and server
                    // exceptions are summarised by type and code only.
                    if (cause is ArgumentException argument && !string.IsNullOrWhiteSpace(argument.Message))
                        diagnostic += " " + argument.Message;
                    result.Message = diagnostic;
                    try { LoggingManager.Log(diagnostic, LogType.Error); }
                    catch { /* A logging failure must preserve the native write outcome. */ }
                }
            }
        }
        finally
        {
            try{session?.Dispose();}
            catch(Exception cleanup)
            {
                result.Exception=result.Exception==null?cleanup:new AggregateException(result.Exception,cleanup);
                if(durableAcknowledgement){result.IsWarning=true;result.WarningCount++;}
                else{result.IsError=true;result.ErrorCount=Math.Max(1,result.ErrorCount);}
            }
        }
        return result;
    }
}
