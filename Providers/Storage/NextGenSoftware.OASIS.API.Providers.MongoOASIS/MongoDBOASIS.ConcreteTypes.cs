using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using MongoDB.Bson;
using MongoDB.Driver;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;
using NativeRepository = NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.Repositories.HolonRepository;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.IntegrationTests")]

namespace NextGenSoftware.OASIS.API.Providers.MongoDBOASIS;

public partial class MongoDBOASIS : ICosmicConcreteTypeStorageProvider
{
    Task<OASISResult<CosmicConcreteTypeCatalog>> ICosmicConcreteTypeStorageProvider.ReadConcreteTypeCatalogAsync(CancellationToken token)
        => ReadConcreteTypeCatalogAsync(token);

    Task<OASISResult<CosmicConcreteTypeRegistration>> ICosmicConcreteTypeStorageProvider.RegisterConcreteTypeManifestAsync(
        CosmicConcreteTypeManifest manifest, CancellationToken token)
        => RegisterConcreteTypeManifestAsync(manifest, token);

    internal async Task<OASISResult<CosmicConcreteTypeCatalog>> ReadConcreteTypeCatalogAsync(CancellationToken token = default)
    {
        try
        {
            if (!IsProviderActivated || _holonRepository is not NativeRepository repository)
                throw new InvalidOperationException("Activate the native MongoDB catalogue reader.");
            var catalog = await repository.WithinCapturedHolonReadAsync(owner => Task.FromResult(owner.Catalog), token)
                .ConfigureAwait(false);
            return new(catalog) { IsLoaded = true };
        }
        catch (Exception cause)
        {
            return new() { IsError = true, ErrorCount = 1, Exception = cause,
                ErrorCode = cause is OperationCanceledException ? "COSMIC_CONCRETE_CATALOG_CANCELLED" : "COSMIC_CONCRETE_CATALOG_UNAVAILABLE",
                Message = "The native MongoDB concrete catalogue could not be read." };
        }
    }

    internal async Task<OASISResult<CosmicConcreteTypeRegistration>> RegisterConcreteTypeManifestAsync(
        CosmicConcreteTypeManifest manifest, CancellationToken token = default)
    {
        var result = new OASISResult<CosmicConcreteTypeRegistration>();
        IClientSessionHandle session = null;
        var commitAttempted = false;
        var durable = false;
        string sessionId = null;
        long transactionNumber = 0;
        var timeout = TimeSpan.FromSeconds(30);
        var elapsed = Stopwatch.StartNew();
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(timeout);
        AggregateOptions Options()
        {
            deadline.Token.ThrowIfCancellationRequested();
            var remaining = timeout - elapsed.Elapsed;
            if (remaining <= TimeSpan.Zero)
                throw new OperationCanceledException("MongoDB registration exceeded its deadline.", deadline.Token);
            return new AggregateOptions { Collation = Collation.Simple, MaxTime = remaining, BatchSize = 16, AllowDiskUse = false };
        }
        try
        {
            ArgumentNullException.ThrowIfNull(manifest);
            if (!IsProviderActivated || _holonRepository is not NativeRepository repository)
                throw new InvalidOperationException("Activate the native MongoDB schema owner before registration.");
            session = await repository.OpenConcreteSchemaTransactionAsync(deadline.Token).ConfigureAwait(false);
            var registered = await repository.RegisterConcreteManifestWithinTransactionAsync(session, manifest, Options, deadline.Token)
                .ConfigureAwait(false);
            if (registered.SchemaChanged)
            {
                sessionId = session.ServerSession.Id.ToJson();
                transactionNumber = session.WrappedCoreSession.CurrentTransaction.TransactionNumber;
                commitAttempted = true;
                await session.CommitTransactionAsync(deadline.Token).ConfigureAwait(false);
            }
            durable = true;
            result.Result = registered;
            result.IsLoaded = true;
        }
        catch (Exception cause)
        {
            result.IsError = true;
            result.ErrorCount = 1;
            result.Exception = commitAttempted ? new MongoTransactionReconciliationException(sessionId, transactionNumber, cause) : cause;
            result.ErrorCode = commitAttempted ? "COSMIC_CONCRETE_SCHEMA_RECONCILIATION_REQUIRED" : "COSMIC_CONCRETE_SCHEMA_FAILED";
            result.Message = "The native MongoDB catalogue registration did not return an acknowledgement.";
        }
        finally
        {
            if (session != null)
            {
                if (!commitAttempted)
                    try { if (session.IsInTransaction) await session.AbortTransactionAsync(CancellationToken.None).ConfigureAwait(false); }
                    catch (Exception cleanup) { RecordCleanup(cleanup); }
                try { session.Dispose(); }
                catch (Exception cleanup) { RecordCleanup(cleanup); }
            }
        }
        return result;

        void RecordCleanup(Exception cleanup)
        {
            result.Exception = result.Exception == null ? cleanup : new AggregateException(result.Exception, cleanup);
            if (durable) { result.IsWarning = true; result.WarningCount++; }
            else { result.IsError = true; result.ErrorCount = Math.Max(1, result.ErrorCount); }
        }
    }
}
