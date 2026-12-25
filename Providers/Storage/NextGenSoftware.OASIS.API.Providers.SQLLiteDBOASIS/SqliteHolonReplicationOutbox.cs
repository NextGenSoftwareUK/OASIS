using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers.OASISHyperDrive.Synchronization;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS;

/// <summary>Lease-fenced delivery state for the existing atomic SQLite holon outbox. Does not initialize a database.</summary>
public sealed partial class SqliteHolonReplicationOutbox : IPerRecordDeliveryOutbox, IHolonReplicationLineageInventoryOutbox, IHolonReplicationDestinationCatalogue
{
    /// <summary>0 (the default) claims strictly in sequence; see HolonDeliveryOrdering.MayPassHeldHead.</summary>
    public long PerRecordDeliveryFromSequence { get; set; }

    private readonly string _connectionString;
    private readonly IHyperDriveClock _clock;
    private readonly CosmicStorageIdentity _expectedSource;
    public SqliteHolonReplicationOutbox(string connectionString,IHyperDriveClock clock=null)
        : this(connectionString, clock, null) { }

    /// <summary>Pins every read and mutation to the expected native source in its own transaction.</summary>
    public SqliteHolonReplicationOutbox(string connectionString, IHyperDriveClock clock, CosmicStorageIdentity expectedSource)
    {
        if(string.IsNullOrWhiteSpace(connectionString))throw new ArgumentException("An existing SQLite connection is required.",nameof(connectionString));
        var builder=new SqliteConnectionStringBuilder(connectionString);
        if(string.IsNullOrWhiteSpace(builder.DataSource) || builder.DataSource==":memory:" || builder.Mode==SqliteOpenMode.Memory || builder.Mode==SqliteOpenMode.ReadOnly)
            throw new ArgumentException("A durable writable SQLite database is required.",nameof(connectionString));
        if (expectedSource != null && expectedSource.Authority != ProviderType.SQLLiteDBOASIS)
            throw new ArgumentException("The expected outbox source must be SQLite.", nameof(expectedSource));
        _expectedSource = expectedSource;
        builder.Mode=SqliteOpenMode.ReadWrite;
        _connectionString=builder.ToString();_clock=clock ?? new SystemHyperDriveClock();
    }

    public Task<OASISResult<HolonDeliveryClaim>> ClaimNextAsync(string targetId,string workerId,TimeSpan leaseDuration,CancellationToken cancellationToken=default)
        =>Execute(()=>Claim(targetId,workerId,leaseDuration,cancellationToken),cancellationToken);

    private OASISResult<HolonDeliveryClaim> Claim(string targetId,string workerId,TimeSpan leaseDuration,CancellationToken token)
    {
        ValidateIdentity(targetId);ValidateIdentity(workerId);ValidateDuration(leaseDuration);
        using var connection=Open();using var transaction=connection.BeginTransaction(deferred:false);
        ValidateSource(connection, transaction);
        var now=Now();var until=now.Add(leaseDuration);
        var rows=new List<object[]>();
        using(var query=connection.CreateCommand())
        {
            query.Transaction=transaction;
            query.CommandText="SELECT Sequence,OperationId,PayloadJson,PayloadDigest,AttemptCount,DeliveryState,LeaseUntilUtcTicks,NextAttemptUtcTicks,SourceId,SourceAuthority,ActorId FROM CosmicHolonOutbox WHERE TargetId=$target AND DeliveryState<>'Completed' ORDER BY Sequence LIMIT $window";
            query.Parameters.AddWithValue("$target",targetId);query.Parameters.AddWithValue("$window",PerRecordDeliveryFromSequence>0 ? HolonDeliveryOrdering.Window:1);
            using var reader=query.ExecuteReader();
            while(reader.Read()){var values=new object[reader.FieldCount];reader.GetValues(values);rows.Add(values);}
        }
        if(rows.Count==0)return new OASISResult<HolonDeliveryClaim>{Message="No unfinished obligation exists for this target."};
        var perRecord=HolonDeliveryOrdering.MayPassHeldHead((long)rows[0][0],PerRecordDeliveryFromSequence);
        long sequence=0;Guid operation=default;string payload=null;var attempts=0;HashSet<Guid> records=null;
        var blocked=new HashSet<Guid>();var headHeld=false;
        foreach(var row in perRecord ? rows:rows.Take(1))
        {
            var state=(string)row[5];var held=state=="ReconciliationRequired";
            if(!held && state!="Pending" && state!="InFlight")throw new InvalidDataException("Invalid outbox delivery state.");
            // Strict order: a head that is held, leased or not yet due is not even read.
            if(!perRecord && (held || state=="InFlight" && (long)row[6]>now.Ticks || (long)row[7]>now.Ticks)){headHeld=held;break;}
            var candidate=(string)row[2];var id=Guid.Parse((string)row[1]);HashSet<Guid> named;
            // A held obligation that cannot be read might name any record, so nothing passes it.
            try
            {
                ValidateFrozenPayload(candidate,(string)row[3],id,(string)row[8],(string)row[9],(string)row[10],targetId,out _);
                named=HolonDeliveryOrdering.Records(candidate,targetId);
            }
            catch(InvalidDataException)when(held){headHeld|=blocked.Count==0;break;}
            headHeld|=held && blocked.Count==0;
            if(held || state=="InFlight" && (long)row[6]>now.Ticks || (long)row[7]>now.Ticks || named.Overlaps(blocked))
            {blocked.UnionWith(named);continue;}
            var tried=checked((int)(long)row[4]);
            if(tried<0)throw new InvalidDataException("Invalid outbox attempt count.");
            sequence=(long)row[0];operation=id;payload=candidate;attempts=checked(tried+1);records=named;
            break;
        }
        if(records==null)return new OASISResult<HolonDeliveryClaim>{Message=headHeld ? "The oldest target obligation requires reconciliation."
            : "The oldest target obligation is leased or not yet due."};
        SqliteHolonMigrationFence.AssertUnfenced(connection, transaction, records);
        var lease=Guid.NewGuid();using var command=connection.CreateCommand();command.Transaction=transaction;
        command.CommandText="UPDATE CosmicHolonOutbox SET DeliveryState='InFlight',LeaseToken=$lease,LeaseWorkerId=$worker,LeaseUntilUtcTicks=$until,AttemptCount=$attempts WHERE Sequence=$sequence";
        command.Parameters.AddWithValue("$lease",lease.ToString("D"));command.Parameters.AddWithValue("$worker",workerId);
        command.Parameters.AddWithValue("$until",until.Ticks);command.Parameters.AddWithValue("$attempts",attempts);command.Parameters.AddWithValue("$sequence",sequence);
        if(command.ExecuteNonQuery()!=1)throw new InvalidDataException("The selected outbox obligation disappeared.");
        token.ThrowIfCancellationRequested();transaction.Commit();
        return new OASISResult<HolonDeliveryClaim>(new HolonDeliveryClaim(sequence,operation,targetId,workerId,lease,payload,attempts,until));
    }

    public Task<OASISResult<bool>> RenewAsync(HolonDeliveryClaim claim,TimeSpan leaseDuration,CancellationToken cancellationToken=default)
        =>Execute(()=>{
            ValidateClaim(claim);ValidateDuration(leaseDuration);
            using var connection=Open();using var transaction=connection.BeginTransaction(deferred:false);
            ValidateSource(connection, transaction);
            var now=Now();var until=now.Add(leaseDuration);using var command=OwnedCommand(connection,claim,now);command.Transaction=transaction;
            command.CommandText="UPDATE CosmicHolonOutbox SET LeaseUntilUtcTicks=MAX(LeaseUntilUtcTicks,$until) "+command.CommandText;
            command.Parameters.AddWithValue("$until",until.Ticks);
            var result=OwnedResult(command.ExecuteNonQuery());cancellationToken.ThrowIfCancellationRequested();transaction.Commit();return result;
        },cancellationToken);

    public Task<OASISResult<bool>> FinishAsync(HolonDeliveryClaim claim,HolonDeliveryOutcome outcome,string errorCode=null,
        string message=null,DateTime? nextAttemptUtc=null,CancellationToken cancellationToken=default)
        =>FinishCoreAsync(claim,outcome,null,errorCode,message,nextAttemptUtc,cancellationToken);

    public Task<OASISResult<bool>> FinishWithRecoveryAsync(HolonDeliveryClaim claim,HolonDeliveryOutcome outcome,
        HolonDeliveryRecoveryEvidence recoveryEvidence,string errorCode=null,string message=null,DateTime? nextAttemptUtc=null,
        CancellationToken cancellationToken=default)
        =>FinishCoreAsync(claim,outcome,recoveryEvidence ?? throw new ArgumentNullException(nameof(recoveryEvidence)),errorCode,message,nextAttemptUtc,cancellationToken);

    private Task<OASISResult<bool>> FinishCoreAsync(HolonDeliveryClaim claim,HolonDeliveryOutcome outcome,
        HolonDeliveryRecoveryEvidence recoveryEvidence,string errorCode,string message,DateTime? nextAttemptUtc,CancellationToken cancellationToken)
        =>Execute(()=>{
            ValidateClaim(claim);
            if(recoveryEvidence?.RequiresNativeReconciliation==true && outcome!=HolonDeliveryOutcome.ReconciliationRequired)
                throw new ArgumentException("Native reconciliation evidence cannot be completed or retried automatically.");
            var evidenceJson=recoveryEvidence==null ? null:HolonRecoveryEvidenceJson.Write(recoveryEvidence);
            using var connection=Open();using var transaction=connection.BeginTransaction(deferred:false);
            ValidateSource(connection, transaction);
            var now=Now();
            if(!Enum.IsDefined(typeof(HolonDeliveryOutcome),outcome))throw new ArgumentException("A defined delivery outcome is required.");
            if(outcome==HolonDeliveryOutcome.Completed && (errorCode!=null || message!=null || nextAttemptUtc!=null)
                || outcome!=HolonDeliveryOutcome.Completed && (string.IsNullOrWhiteSpace(errorCode) || errorCode.Length>128 || message?.Length>4096)
                || outcome==HolonDeliveryOutcome.Retry && (!nextAttemptUtc.HasValue || nextAttemptUtc.Value.Kind!=DateTimeKind.Utc || nextAttemptUtc.Value<=now)
                || outcome==HolonDeliveryOutcome.ReconciliationRequired && nextAttemptUtc.HasValue)
                throw new ArgumentException("Delivery diagnostics and retry time must match the declared outcome.");
            using var command=OwnedCommand(connection,claim,now);command.Transaction=transaction;
            command.CommandText="UPDATE CosmicHolonOutbox SET DeliveryState=$state,LeaseToken='',LeaseWorkerId='',LeaseUntilUtcTicks=0,NextAttemptUtcTicks=$next,LastErrorCode=$code,LastErrorMessage=$message,CompletedAtUtcTicks=$completed,RecoveryEvidenceJson=$evidence,RecoveryEvidenceDigest=$digest "+command.CommandText;
            command.Parameters.AddWithValue("$evidence",(object)evidenceJson ?? DBNull.Value);
            command.Parameters.AddWithValue("$digest",evidenceJson==null ? DBNull.Value:(object)HolonRecoveryEvidenceJson.Digest(evidenceJson));
            command.Parameters.AddWithValue("$state",outcome==HolonDeliveryOutcome.Retry ? "Pending":outcome.ToString());
            command.Parameters.AddWithValue("$next",nextAttemptUtc?.Ticks ?? 0);
            command.Parameters.AddWithValue("$code",(object)errorCode ?? DBNull.Value);command.Parameters.AddWithValue("$message",(object)message ?? DBNull.Value);
            command.Parameters.AddWithValue("$completed",outcome==HolonDeliveryOutcome.Completed ? now.Ticks:0);
            var result=OwnedResult(command.ExecuteNonQuery());cancellationToken.ThrowIfCancellationRequested();transaction.Commit();return result;
        },cancellationToken);

    internal static NextGenSoftware.OASIS.API.Core.Configuration.HolonReplicationRouteBinding ValidateFrozenPayload(string payload,string digest,Guid operation,string source,string authority,string actor,string target)
        => ValidateFrozenPayload(payload,digest,operation,source,authority,actor,target,out _);

    private static NextGenSoftware.OASIS.API.Core.Configuration.HolonReplicationRouteBinding ValidateFrozenPayload(string payload,string digest,Guid operation,string source,string authority,string actor,string target,out CommittedHolonReplicaRequest delivery)
    {
        if(Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(payload)))!=digest)
            throw new InvalidDataException("The frozen outbox payload digest differs.");
        delivery=CommittedHolonReplicaPayload.ReadForTarget(payload,target);
        if(delivery.OperationId!=operation || delivery.SourceId!=source || delivery.SourceAuthority!=ProviderType.SQLLiteDBOASIS
            || authority!=ProviderType.SQLLiteDBOASIS.ToString() || delivery.ActorId.ToString("D")!=actor)
            throw new InvalidDataException("The frozen outbox payload disagrees with its enrollment.");
        return delivery.NativeRoutes.SingleOrDefault(route=>route.TargetId == target);
    }

    private static SqliteCommand OwnedCommand(SqliteConnection connection,HolonDeliveryClaim claim,DateTime now)
    {
        var command=connection.CreateCommand();
        command.CommandText="WHERE Sequence=$sequence AND OperationId=$operation AND TargetId=$target AND DeliveryState='InFlight' AND LeaseToken=$lease AND LeaseWorkerId=$worker AND LeaseUntilUtcTicks>$now";
        command.Parameters.AddWithValue("$sequence",claim.Sequence);command.Parameters.AddWithValue("$operation",claim.OperationId.ToString("D"));
        command.Parameters.AddWithValue("$target",claim.TargetId);command.Parameters.AddWithValue("$lease",claim.LeaseToken.ToString("D"));
        command.Parameters.AddWithValue("$worker",claim.WorkerId);command.Parameters.AddWithValue("$now",now.Ticks);return command;
    }
    private static OASISResult<bool> OwnedResult(int count)=>count==1 ? new OASISResult<bool>(true)
        :new OASISResult<bool>{IsError=true,ErrorCount=1,ErrorCode="COSMIC_OUTBOX_LEASE_LOST",Message="The obligation is no longer owned by this unexpired lease."};
    private SqliteConnection Open(){var connection=new SqliteConnection(_connectionString);try{connection.Open();return connection;}catch{connection.Dispose();throw;}}
    private DateTime Now(){var now=_clock.UtcNow;if(now.Kind!=DateTimeKind.Utc)throw new InvalidOperationException("The outbox clock must return UTC.");return now;}
    private static void ValidateDuration(TimeSpan duration){if(duration<=TimeSpan.Zero || duration>TimeSpan.FromHours(1))throw new ArgumentOutOfRangeException(nameof(duration),"A positive lease of at most one hour is required.");}
    private static void ValidateIdentity(string value){if(string.IsNullOrWhiteSpace(value)||value!=value.Trim()||value.Length>256)throw new ArgumentException("A stable identity of at most 256 characters is required.");}
    private static void ValidateClaim(HolonDeliveryClaim claim)
    {
        if(claim==null || claim.Sequence<=0 || claim.OperationId==Guid.Empty || claim.LeaseToken==Guid.Empty)throw new ArgumentException("A valid fenced delivery claim is required.");
        ValidateIdentity(claim.TargetId);ValidateIdentity(claim.WorkerId);
    }
    private sealed class SourceBindingException(string code, string message, Exception cause = null)
        : InvalidOperationException(message, cause)
    {
        internal string Code { get; } = code;
    }

    private void ValidateSource(SqliteConnection connection, SqliteTransaction transaction)
    {
        if (_expectedSource == null) return;
        CosmicStorageIdentity actual;
        try { actual = SqliteStorageIdentity.Read(connection, transaction); }
        catch (Exception cause) when (cause is SqliteException || cause is InvalidDataException)
        {
            throw new SourceBindingException("COSMIC_OUTBOX_SOURCE_STORAGE_BINDING_INVALID",
                "The native outbox source identity cannot be verified; no delivery state was changed.", cause);
        }
        if (actual.BindingFingerprint != _expectedSource.BindingFingerprint)
            throw new SourceBindingException("COSMIC_OUTBOX_SOURCE_STORAGE_BINDING_MISMATCH",
                "The outbox source differs from the enrolled native store; no delivery state was changed.");
    }

    private static Task<OASISResult<T>> Execute<T>(Func<OASISResult<T>> action,CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        try{return Task.FromResult(action());}
        catch(OperationCanceledException)when(token.IsCancellationRequested){throw;}
        catch(Exception error){return Task.FromResult(new OASISResult<T>{IsError=true,ErrorCount=1,ErrorCode=error is SourceBindingException binding ? binding.Code : error is SqliteMigrationFenceException fence ? fence.Code : error is InvalidDataException ? "COSMIC_OUTBOX_CORRUPT":"COSMIC_OUTBOX_OPERATION_FAILED",Message=error.Message,Exception=error});}
    }
}
