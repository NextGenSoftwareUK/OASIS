using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS.Persistence.Repositories;

public partial class HolonRepository
{
    public Task<OASISResult<ConditionalHolonWriteOutcome>> ReadConditionalHolonPropertyWriteOutcomeAsync(
        ConditionalHolonPropertyWriteRequest original, CancellationToken cancellationToken = default)
        => ReadOutcomeAsync(original?.WriteRequest, null, false, cancellationToken, propertyWrite: original);

    public Task<OASISResult<ConditionalHolonWriteOutcome>> ReadConditionalHolonWriteOutcomeAsync(
        ConditionalHolonWriteRequest original, CancellationToken cancellationToken = default)
        => ReadOutcomeAsync(original, null, false, cancellationToken);

    public Task<OASISResult<ConditionalHolonWriteOutcome>> ReadBoundConditionalHolonWriteOutcomeAsync(
        ConditionalHolonWriteRequest original, CosmicStorageIdentity expectedSource,
        CancellationToken cancellationToken = default)
        => ReadOutcomeAsync(original, expectedSource, true, cancellationToken);

    public Task<OASISResult<ConditionalHolonWriteOutcome>> ReadConditionalHolonReceiptEvidenceAsync(
        ConditionalHolonReceiptEvidenceRequest request, CancellationToken cancellationToken = default)
        => ReadOutcomeAsync(request?.Original, request?.ExpectedSource, true, cancellationToken, request);

    private Task<OASISResult<ConditionalHolonWriteOutcome>> ReadOutcomeAsync(
        ConditionalHolonWriteRequest original, CosmicStorageIdentity expectedSource, bool requireBinding,
        CancellationToken cancellationToken, ConditionalHolonReceiptEvidenceRequest evidenceRequest = null,
        ConditionalHolonPropertyWriteRequest propertyWrite = null)
    {
        var result = new OASISResult<ConditionalHolonWriteOutcome>();
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (requireBinding && expectedSource == null)
                throw new ArgumentNullException(nameof(expectedSource));
            if(propertyWrite!=null && !ReferenceEquals(propertyWrite.WriteRequest,original))
                throw new ArgumentException("Selected status intent belongs to another base request.");
            var enrolledSource = original?.Write.ReplicationEnrollment?.SourceStorageIdentity;
            if (expectedSource != null && (expectedSource.Authority != Core.Enums.ProviderType.SQLLiteDBOASIS
                || enrolledSource != null && enrolledSource.BindingFingerprint != expectedSource.BindingFingerprint))
                throw new InvalidDataException("The requested source does not match the original operation binding.");
            var concreteSource=original?.Write.ConcreteTypes?.Catalog.StorageIdentity;
            if(concreteSource!=null&&enrolledSource!=null&&concreteSource.BindingFingerprint!=enrolledSource.BindingFingerprint)
                throw new InvalidDataException("Concrete and replication captures name different native source stores.");
            if(concreteSource!=null&&expectedSource!=null&&concreteSource.BindingFingerprint!=expectedSource.BindingFingerprint)
                throw new InvalidDataException("The requested recovery source differs from the captured concrete native store.");
            expectedSource ??= enrolledSource??concreteSource;
            var plan = propertyWrite!=null ? ConditionalHolonPlan.CreatePropertyWrite(propertyWrite,Core.Enums.ProviderType.SQLLiteDBOASIS)
                : original?.Write.ReplicationEnrollment == null
                ? ConditionalHolonPlan.Create(original, Core.Enums.ProviderType.SQLLiteDBOASIS)
                : ConditionalHolonPlan.CreateReplicating(original, Core.Enums.ProviderType.SQLLiteDBOASIS, original.Write.ReplicationEnrollment);
            var graph = PrepareGraph(original.Roots, original.SaveChildren, original.Recursive, original.MaxChildDepth);
            string fingerprint=null;
            var source = _dbContext.Database.GetDbConnection();
            var settings = new SqliteConnectionStringBuilder(source.ConnectionString);
            // A separate read-only file connection cannot observe the writer
            // context's uncommitted receipt or create a missing database.
            if (settings.Mode == SqliteOpenMode.Memory || settings.DataSource == ":memory:")
                throw new InvalidOperationException("Durable operation recovery requires a file-backed SQLite authority.");
            settings.Mode = SqliteOpenMode.ReadOnly;
            settings.Pooling = false;
            using var connection = new SqliteConnection(settings.ToString());
            connection.Open();
            using var bindingTransaction=connection.BeginTransaction(deferred:true);
            using var budget=new SqliteCqlReadBudget(connection,cancellationToken);
            CosmicConcreteTypeCatalog recoveryCatalog=null;
            CosmicConcreteTypeCatalog ReadRecoveryCatalog()
            {
                if(recoveryCatalog!=null)return recoveryCatalog;
                budget.Check();
                var identity=SqliteStorageIdentity.Read(connection,bindingTransaction);
                var owner=new SqliteConcreteTypeStorage(connection,bindingTransaction,identity,budget.Check);
                // Read catalogue/schema only. Do not reread later business rows
                // or make acknowledgement truth depend on newer payload state.
                recoveryCatalog=owner.ReadCatalog();budget.Check();return recoveryCatalog;
            }
            if(expectedSource!=null && SqliteStorageIdentity.Read(connection,bindingTransaction).BindingFingerprint!=expectedSource.BindingFingerprint)
                throw new InvalidDataException("The native source does not match the original operation binding.");
            using var command = connection.CreateCommand();
            command.Transaction=bindingTransaction;
            command.CommandText = "SELECT RequestHash, ResultJson FROM CosmicWriteReceipt WHERE OperationId = $id LIMIT 2";
            command.Parameters.AddWithValue("$id", plan.OperationId.ToString("D"));
            string storedHash=null,storedJson=null;
            using(var reader=command.ExecuteReader())
            {
                if(reader.Read())
                {
                    if(reader.IsDBNull(0)||reader.IsDBNull(1))throw new InvalidDataException("The conditional receipt is incomplete.");
                    storedHash=reader.GetString(0);storedJson=reader.GetString(1);
                    if(reader.Read())throw new InvalidDataException("Conditional receipt identity is not unique.");
                }
            }
            HolonCommittedDelta delta=null;
            ConditionalHolonReceiptEvidence evidence=null;
            var state=ConditionalHolonReceiptState.Absent;
            if(storedJson!=null)
            {
                var capture=ReadConcreteReceiptCapture(storedJson,original);
                if(capture!=null)original=CaptureConcreteConditionalIntent(original,graph,ReadRecoveryCatalog,null,capture);
                fingerprint=ConditionalFingerprint(original,graph,propertyWrite);
                if(original.Write.ReplicationEnrollment!=null)fingerprint=ReplicationFingerprint(fingerprint,original.Write.ReplicationEnrollment);
                if(storedHash!=fingerprint)throw new InvalidDataException("Receipt is not bound to the original conditional intent.");
                var verifiedRoots=ReadConditionalReceipt(storedJson,original,graph,fingerprint,out delta,propertyWrite);
                if(evidenceRequest!=null)evidence=ConditionalHolonReceiptEvidenceProjection.Create(evidenceRequest,verifiedRoots);
                state=ConditionalHolonReceiptState.Committed;
            }
            budget.Check();
            cancellationToken.ThrowIfCancellationRequested();
            result.Result = new ConditionalHolonWriteOutcome(plan.OperationId, plan.ActorId, plan.Authority,
                plan.Operation, state, delta?.SummaryJson, evidence);
            result.IsLoaded = true;
        }
        catch (Exception cause)
        {
            result.IsError = true;
            result.ErrorCount = 1;
            result.ErrorCode = cause is OperationCanceledException ? "COSMIC_OPERATION_STATUS_CANCELLED" : "COSMIC_OPERATION_STATUS_UNVERIFIED";
            result.Message = "The original conditional operation receipt could not be verified.";
            result.Exception = cause;
        }
        return Task.FromResult(result);
    }
}
