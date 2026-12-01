using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Neo4j.Driver;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.Providers.Neo4jOASIS;

public partial class Neo4jOASIS
{
    private sealed class NeoConcreteMutation
    {
        private readonly IAsyncTransaction transaction;
        private readonly NeoConcreteTypeStorage storage;
        private readonly CosmicConcreteTypeWriteCapture capture;
        private bool consumed;
        internal CosmicConcreteTypeWriteCapture Capture => capture;

        internal NeoConcreteMutation(IAsyncTransaction transaction, NeoConcreteTypeStorage storage, CosmicConcreteTypeWriteCapture capture)
        {
            this.transaction = transaction ?? throw new ArgumentNullException(nameof(transaction));
            this.storage = storage ?? throw new ArgumentNullException(nameof(storage));
            this.capture = capture ?? throw new ArgumentNullException(nameof(capture));
            if (!storage.OwnsTransaction(transaction))
                throw new InvalidOperationException("The concrete write capture must come from the graph transaction.");
        }

        internal Task ApplyAsync(IAsyncTransaction owner, IReadOnlyCollection<Guid> selected, bool hardDelete)
        {
            if (!ReferenceEquals(owner, transaction) || consumed)
                throw new InvalidOperationException("The concrete payload selection belongs to one graph write transaction.");
            consumed = true;
            return storage.ApplySelectedPayloadsAsync(capture, selected, hardDelete);
        }

        internal bool Contains(Guid id) => capture.Routes.ContainsKey(id);

        internal async Task<Holon> ReadLockedBeforeImageAsync(IAsyncTransaction owner, Guid id)
        {
            if (!ReferenceEquals(owner, transaction) || consumed || !capture.Routes.TryGetValue(id, out var expected))
                throw new InvalidOperationException("The selected concrete before-image belongs to the held graph transaction.");
            var parameters = new Dictionary<string, object>();
            var query = storage.HydratedSource(capture.Catalog, "selected", parameters, selectedId: id)
                + "RETURN selected LIMIT 2";
            var cursor = await owner.RunAsync(query, parameters).ConfigureAwait(false);
            var rows = await cursor.ToListAsync().ConfigureAwait(false);
            if (rows.Count != 1)
                throw new InvalidDataException("The locked concrete locator has no unique full before-image.");
            var before = ReadHolonNode(rows[0]["selected"].As<Neo4j.Driver.INode>());
            var marker = CosmicConcreteTypeRoute.ReadFrom(before);
            if (before.Id != id || marker.IsError || !expected.SameRoute(marker.Result))
                throw new InvalidDataException("The locked concrete before-image differs from the selected route.", marker.Exception);
            return before;
        }
    }

    private static NeoConcreteMutation BindConcreteMutation(IAsyncTransaction transaction, NeoConcreteReadOwner observed,
        CosmicConcreteTypeWriteCapture requested)
    {
        ArgumentNullException.ThrowIfNull(observed);
        ArgumentNullException.ThrowIfNull(requested);
        if (observed.Catalog == null
            || observed.Catalog.StorageIdentity.BindingFingerprint != requested.Catalog.StorageIdentity.BindingFingerprint)
            throw new InvalidOperationException("The proposed concrete write belongs to another native database.");

        var routes = requested.Routes.ToDictionary(entry => entry.Key, entry => observed.Catalog.Resolve(entry.Value));
        var actual = new CosmicConcreteTypeWriteCapture(observed.Catalog, routes);
        if (actual.Fingerprint != requested.Fingerprint)
            throw new InvalidOperationException("The observed concrete routes differ from the requested write capture.");
        return new NeoConcreteMutation(transaction, observed.Storage, actual);
    }

    private static bool IsConcreteConditionalRequest(ConditionalHolonWriteRequest request)
        => request?.Write.ConcreteTypes != null || request != null
           && request.Operation != ConditionalHolonOperation.Save
           && request.Roots.Any(root => root.MetaData?.ContainsKey(CosmicConcreteTypeRoute.MetadataKey) == true);

    private static ConditionalHolonWriteRequest BindConditionalRequestCapture(ConditionalHolonWriteRequest request,
        CosmicConcreteTypeWriteCapture capture)
    {
        if (ReferenceEquals(request.Write.ConcreteTypes, capture)) return request;
        var write = new ConditionalHolonWrite(request.Write.OperationId, request.Write.ActorId,
            request.Write.Authority, request.Write.Conditions, request.Write.ReplicationEnrollment, capture);
        return new ConditionalHolonWriteRequest(write, request.Operation, request.Roots, request.SaveChildren,
            request.Recursive, request.MaxChildDepth, request.SubmittedRelationships);
    }

    private static async Task<NeoAtomicHolonWrite> PrepareConcreteConditionalWriteAsync(
        IAsyncTransaction transaction, Uri endpoint, ConditionalHolonWriteRequest request, HolonReplicationEnrollment enrollment,
        ConditionalHolonPropertyWriteRequest propertyWrite, CosmicStorageIdentity expected, CancellationToken token)
    {
        var requested = request.Write.ConcreteTypes;
        if (propertyWrite != null && !ReferenceEquals(propertyWrite.WriteRequest, request))
            throw new ArgumentException("Property selections belong to another write.", nameof(propertyWrite));
        var owner = await CaptureConcreteReadOwnerAsync(transaction, endpoint, (IEnumerable<CosmicConcreteTypeManifest>)requested?.Catalog.Manifests ?? Array.Empty<CosmicConcreteTypeManifest>(),
            token.ThrowIfCancellationRequested, token).ConfigureAwait(false);
        if (requested == null)
        {
            if (request.Operation == ConditionalHolonOperation.Save || propertyWrite != null)
                throw new ArgumentException("The write requires a captured concrete selection.", nameof(request));
            var receipt = await transaction.RunAsync(
                "MATCH (r:CosmicWriteReceipt {OperationId:$operation}) WHERE r.ResultJson IS NOT NULL "
                + "RETURN r.ConcreteTypes AS capture LIMIT 2", new { operation = request.Write.OperationId.ToString("D") })
                .ConfigureAwait(false);
            var rows = await receipt.ToListAsync().ConfigureAwait(false);
            if (rows.Count == 0)
                requested = await ObserveConcreteDeleteRoutesAsync(transaction, owner, request, token).ConfigureAwait(false);
            else
            {
                if (rows.Count != 1 || rows[0]["capture"] is not string rawCapture)
                    throw new InvalidDataException("The committed delete receipt has no valid concrete selection.");
                var parsed = CosmicConcreteTypeWriteCapture.Parse(rawCapture);
                if (parsed.IsError || parsed.Result == null)
                    throw new InvalidDataException("The committed delete receipt has an invalid concrete selection.", parsed.Exception);
                requested = parsed.Result;
            }
            request = BindConditionalRequestCapture(request, requested);
        }
        var mutation = BindConcreteMutation(transaction, owner, requested);
        var authority = Core.Enums.ProviderType.Neo4jOASIS;
        var plan = propertyWrite != null
            ? ConditionalHolonPlan.CreatePropertyWrite(propertyWrite, authority, mutation.Capture)
            : enrollment == null
                ? ConditionalHolonPlan.Create(request, authority, mutation.Capture)
                : ConditionalHolonPlan.CreateReplicating(request, authority, enrollment, mutation.Capture);
        return new NeoAtomicHolonWrite(plan, request.Write.ActorId, token)
        {
            ExpectedStorage = expected ?? mutation.Capture.Catalog.StorageIdentity,
            StorageBindingCodePrefix = "COSMIC_SOURCE_STORAGE_BINDING",
            Ambient = transaction,
            ConcreteMutation = mutation
        };
    }

    private static async Task<CosmicConcreteTypeWriteCapture> ObserveConcreteDeleteRoutesAsync(
        IAsyncTransaction transaction, NeoConcreteReadOwner source, ConditionalHolonWriteRequest request,
        CancellationToken token)
    {
        if (source.Catalog == null)
            throw new InvalidDataException("A routed delete requires the held native catalogue.");
        var ids = request.Write.Conditions.Select(item => item.HolonId.ToString("D")).OrderBy(id => id).ToArray();
        var graph = HolonGraphWritePlan.Create(request.Roots, request.SaveChildren, request.Recursive, request.MaxChildDepth, 0);
        var selected = graph.Nodes.ToDictionary(node => node.Snapshot.Id, node => node.Snapshot);
        var cursor = await transaction.RunAsync(
            "UNWIND $ids AS id MATCH (h:Holon {Id:id}) WITH h ORDER BY h.Id "
            + "SET h.__oasisHolonLock=true REMOVE h.__oasisHolonLock RETURN h", new { ids }).ConfigureAwait(false);
        var routes = new Dictionary<Guid, CosmicConcreteTypeRoute>();
        var seen = new HashSet<Guid>();
        foreach (var row in await cursor.ToListAsync().ConfigureAwait(false))
        {
            token.ThrowIfCancellationRequested();
            var node = row["h"].As<Neo4j.Driver.INode>();
            if (!Guid.TryParseExact(node["Id"].As<string>(), "D", out var id)
                || !selected.TryGetValue(id, out var proposal) || !seen.Add(id))
                throw new InvalidDataException("The locked delete identities differ from the requested graph.");
            if (!IsConcreteLocator(node))
                continue;

            var before = await ReadConcreteLocatorAsync(transaction, source, node, token).ConfigureAwait(false);
            var actual = CosmicConcreteTypeRoute.ReadFrom(before);
            var submitted = CosmicConcreteTypeRoute.ReadFrom(proposal);
            if (actual.IsError || actual.Result == null || submitted.IsError
                || submitted.Result != null && !actual.Result.SameRoute(submitted.Result))
                throw new InvalidDataException("The requested delete route disagrees with the locked native payload.");
            routes.Add(id, source.Catalog.Resolve(actual.Result));
        }

        if (routes.Count == 0)
            throw new InvalidDataException("The selected concrete payload has no current native route.");
        return new CosmicConcreteTypeWriteCapture(source.Catalog, routes);
    }

    private static ConditionalHolonWriteRequest FreezeConcreteWriteRequest(ConditionalHolonWriteRequest request)
    {
        var graph = HolonGraphWritePlan.Create(request.Roots, request.SaveChildren, request.Recursive, request.MaxChildDepth, 0);
        var snapshots = graph.Nodes.ToDictionary(node => node.Snapshot.Id, node => node.Snapshot);
        if (!snapshots.Keys.ToHashSet().SetEquals(request.Write.Conditions.Select(condition => condition.HolonId)))
            throw new InvalidDataException("The frozen graph differs from the conditional write identities.");

        foreach (var node in graph.Nodes.Where(node => node.SelectsChildren))
            node.Snapshot.Children = node.SelectedChildIds.Select(id => (IHolon)snapshots[id]).ToList();
        var roots = graph.Roots.Select(root => (IHolon)snapshots[root.Id]).ToArray();
        return new ConditionalHolonWriteRequest(request.Write, request.Operation, roots, request.SaveChildren,
            request.Recursive, request.MaxChildDepth, request.SubmittedRelationships);
    }

    private async Task<OASISResult<IEnumerable<IHolon>>> ExecuteConcreteConditionalAsync(
        ConditionalHolonWriteRequest request, HolonReplicationEnrollment enrollment,
        ConditionalHolonPropertyWriteRequest propertyWrite, CosmicStorageIdentity expected, CancellationToken token)
    {
        if (propertyWrite != null && !ReferenceEquals(propertyWrite.WriteRequest, request))
            throw new ArgumentException("Property selections belong to another write.", nameof(propertyWrite));
        var frozen = FreezeConcreteWriteRequest(request);
        var frozenProperty = propertyWrite == null ? null : new ConditionalHolonPropertyWriteRequest(frozen, propertyWrite.Selections);
        return await RunConcreteWriteOwnerAsync(frozen.Write.OperationId, frozen.Roots, frozen.SaveChildren, frozen.Recursive,
            frozen.MaxChildDepth, (transaction, endpoint, deadline) => PrepareConcreteConditionalWriteAsync(
                transaction, endpoint, frozen, enrollment, frozenProperty, expected, deadline), token).ConfigureAwait(false);
    }

    private async Task<OASISResult<IEnumerable<IHolon>>> RunConcreteWriteOwnerAsync(Guid operationId,
        IEnumerable<IHolon> roots, bool saveChildren, bool recursive, int maxChildDepth,
        Func<IAsyncTransaction, Uri, CancellationToken, Task<NeoAtomicHolonWrite>> prepare, CancellationToken token)
    {
        var duration = TimeSpan.FromSeconds(30);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(duration);
        await _lifecycleGate.WaitAsync(deadline.Token).ConfigureAwait(false);
        IAsyncSession session = null;
        IAsyncTransaction transaction = null;
        NeoAtomicHolonWrite write = null;
        OASISResult<IEnumerable<IHolon>> result = null;
        Exception failure = null;
        try
        {
            if (!IsProviderActivated || _driver == null || _storageDriverEndpoint == null)
                throw new InvalidOperationException("Activate the native Neo4j writer with a captured endpoint.");
            var endpoint = _storageDriverEndpoint;
            session = _driver.AsyncSession(config => config.WithDefaultAccessMode(AccessMode.Write));
            transaction = await session.BeginTransactionAsync(config => config.WithTimeout(duration)
                .WithMetadata(new Dictionary<string, object> { ["COSMIC.OperationId"] = operationId.ToString("D") }))
                .ConfigureAwait(false);
            write = await prepare(transaction, endpoint, deadline.Token).ConfigureAwait(false);
            result = await ExecutePreparedConcreteWriteAsync(write, roots, saveChildren, recursive, maxChildDepth).ConfigureAwait(false);
        }
        catch (Exception cause) { failure = cause; }
        finally
        {
            foreach (var resource in new IAsyncDisposable[] { transaction, session })
                if (resource != null)
                    try { await resource.DisposeAsync().ConfigureAwait(false); }
                    catch (Exception cleanup) { failure = failure == null ? cleanup : new AggregateException(failure, cleanup); }
            _lifecycleGate.Release();
        }
        if (failure == null) return result;
        if (write != null)
            return ConditionalNeoFailure(result ?? new OASISResult<IEnumerable<IHolon>>(), write, failure);
        throw failure;
    }

    private static async Task<NeoAtomicHolonWrite> PrepareConcreteReplicaWriteAsync(
        IAsyncTransaction transaction, Uri endpoint, CommittedHolonReplicaRequest request, bool initialize,
        CosmicStorageIdentity expectedStorage, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(expectedStorage);
        CommittedHolonReplicaPlan.ValidateNativeDestination(request, expectedStorage);
        var owner = await CaptureConcreteReadOwnerAsync(transaction, endpoint,
            Array.Empty<CosmicConcreteTypeManifest>(), token.ThrowIfCancellationRequested, token).ConfigureAwait(false);
        if (owner.Catalog == null || owner.Catalog.StorageIdentity.BindingFingerprint != expectedStorage.BindingFingerprint)
            throw new InvalidDataException("The held Neo4j catalogue does not match the required native receiver.");

        var graph = HolonGraphWritePlan.Create(request.Roots, request.SaveChildren, request.Recursive, request.MaxChildDepth, 0);
        var target = request.SourceConcreteTypes.CaptureReceiver(owner.Catalog, graph.Nodes.Select(node => node.Snapshot));
        if (target.IsError || !target.IsLoaded || target.Result == null)
            throw new InvalidDataException("The concrete replica is not admitted by the held Neo4j target.", target.Exception);
        var authority = Core.Enums.ProviderType.Neo4jOASIS;
        var plan = initialize
            ? CommittedHolonReplicaPlan.CreateInitialBaseline(request, authority, null, target.Result)
            : CommittedHolonReplicaPlan.Create(request, authority, null, target.Result);
        return new NeoAtomicHolonWrite(plan, request.ActorId, token)
        {
            ExpectedStorage = expectedStorage,
            Ambient = transaction,
            ConcreteMutation = new NeoConcreteMutation(transaction, owner.Storage, target.Result)
        };
    }

    private async Task<OASISResult<IEnumerable<IHolon>>> ExecutePreparedConcreteWriteAsync(
        NeoAtomicHolonWrite write, IEnumerable<IHolon> roots, bool saveChildren, bool recursive, int maxChildDepth)
    {
        var result = new OASISResult<IEnumerable<IHolon>>();
        try
        {
            result = await SaveHolonSnapshotsAsync(roots, saveChildren, recursive, maxChildDepth, 0, write).ConfigureAwait(false);
            if (result.IsError || write.AmbientReplayed)
            {
                write.KnownCommitted = !result.IsError && write.AmbientReplayed;
                try { await write.Ambient.RollbackAsync().ConfigureAwait(false); }
                catch { write.RollbackFailed = true; throw; }
                return result;
            }

            write.Cancellation.ThrowIfCancellationRequested();
            write.CommitDispatched = true;
            await write.Ambient.CommitAsync().ConfigureAwait(false);
            write.KnownCommitted = true;
            return result;
        }
        catch (Exception failure)
        {
            if (!write.CommitDispatched && !write.KnownCommitted && !write.RollbackFailed)
            {
                try { await write.Ambient.RollbackAsync().ConfigureAwait(false); }
                catch (Exception rollback)
                {
                    write.RollbackFailed = true;
                    failure = new AggregateException(failure, rollback);
                }
            }
            return ConditionalNeoFailure(result, write, failure);
        }
    }
}
