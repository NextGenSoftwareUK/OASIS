using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Neo4j.Driver;
using NextGenSoftware.OASIS.API.Core.Configuration;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;
using INode = Neo4j.Driver.INode;

namespace NextGenSoftware.OASIS.API.Providers.Neo4jOASIS;

internal static class NeoDestinationBindings
{
    private const int MaximumReplicaFiles = 128;

    private static string Key(CosmicStorageIdentity source, ProviderType target)
        => source.BindingFingerprint + ":" + target;

    /// <summary>One approval for a server store; one for each file of a per-host store.</summary>
    internal static string FileId(CosmicStorageIdentity source, CosmicStorageIdentity file)
        => HolonReplicationRoutes.IsPerHostStore(file.Authority)
            ? Key(source, file.Authority) + ":" + file.BindingFingerprint : Key(source, file.Authority);

    private static List<string> FileKeys(CosmicStorageIdentity source, IEnumerable<string> fileBindings)
        => PerHostStores.SelectMany(type => (fileBindings ?? Enumerable.Empty<string>())
            .Select(binding => Key(source, type) + ":" + binding)).ToList();

    private static IEnumerable<ProviderType> PerHostStores
        => Enum.GetValues<ProviderType>().Where(HolonReplicationRoutes.IsPerHostStore);

    private static async Task RunAsync(IAsyncTransaction tx, string query, object parameters)
        => await (await tx.RunAsync(query, parameters).ConfigureAwait(false)).ConsumeAsync().ConfigureAwait(false);

    private static async Task<List<INode>> NodesAsync(IAsyncTransaction tx, string query, object parameters)
        => (await (await tx.RunAsync(query, parameters).ConfigureAwait(false)).ToListAsync().ConfigureAwait(false))
            .Select(record => record["d"].As<INode>()).ToList();

    /// <summary>Every enrolled write updates this node, and so does a registration or a mark, so of two that overlap one
    /// waits for the other and then sees it.</summary>
    internal static Task LockSequenceAsync(IAsyncTransaction tx)
        => RunAsync(tx, "MERGE (s:CosmicHolonOutboxSequence {Name:'primary-holon-outbox-v1'}) ON CREATE SET s.Value=0 "
            + "SET s.__cosmicLock=true REMOVE s.__cosmicLock", new { });

    internal static async Task<(HolonReplicationDestinationBinding Binding, bool Recorded)> ReadAsync(
        IAsyncTransaction tx, CosmicStorageIdentity source, ProviderType target)
    {
        var all = await ReadAllAsync(tx, source, target).ConfigureAwait(false);
        return (all.Bindings.FirstOrDefault(), all.Recorded && all.Bindings.Count > 0);
    }

    private static HolonReplicationDestinationBinding Read(INode node, CosmicStorageIdentity source, ProviderType target)
    {
        var binding = HolonDestinationBindingRecord.Read(Text(node, "RecordJson"), Text(node, "RecordDigest"), source, target);
        if (Text(node, "EstablishedOperationId") != binding.EstablishedOperationId.ToString("D"))
            throw new InvalidDataException("Destination establishment identity disagrees with its protected record.");
        return binding;
    }

    internal static async Task<(IReadOnlyList<HolonReplicationDestinationBinding> Bindings, bool Recorded)> ReadAllAsync(
        IAsyncTransaction tx, CosmicStorageIdentity source, ProviderType target)
    {
        var match = "MATCH (d:CosmicDestinationBinding) WHERE (d.Key=$key OR $perHost AND d.Key STARTS WITH $files) ";
        var parameters = new { key = Key(source, target), files = Key(source, target) + ":",
            perHost = HolonReplicationRoutes.IsPerHostStore(target), limit = (long)MaximumReplicaFiles };
        var rows = await NodesAsync(tx, match + "AND coalesce(d.Retired,false)=false RETURN d "
            + "ORDER BY coalesce(d.LastSeenUtcTicks,0) DESC, d.Key LIMIT $limit", parameters).ConfigureAwait(false);
        if (rows.Count > 0) return (rows.Select(node => Read(node, source, target)).ToArray(), true);
        // Retired files must never come back from the delivery history below.
        if ((await NodesAsync(tx, match + "RETURN d LIMIT 1", parameters).ConfigureAwait(false)).Count > 0)
            return (Array.Empty<HolonReplicationDestinationBinding>(), true);

        var history = await tx.RunAsync(
            "MATCH (o:CosmicHolonOutbox) WHERE o.SourceId=$sourceId AND o.TargetId STARTS WITH $prefix "
            + "RETURN o ORDER BY o.Sequence DESC LIMIT 257",
            new { sourceId = HolonReplicationRouteBinding.NativeSourceId(source), prefix = "hyperdrive-target-v2:" + target + ":" })
            .ConfigureAwait(false);
        var count = 0;
        long bytes = 0;
        while (await history.FetchAsync().ConfigureAwait(false))
        {
            var node = history.Current["o"].As<INode>();
            if (++count > 256 || (bytes += Encoding.UTF8.GetByteCount(Text(node, "PayloadJson"))) > 16L * 1024 * 1024)
                throw new InvalidDataException("Destination history exceeds the bootstrap budget; explicit migration is required.");
            if (!Guid.TryParseExact(Text(node, "OperationId"), "D", out var operation) || operation == Guid.Empty)
                throw new InvalidDataException("Invalid historical destination operation identity.");
            var route = NeoHolonReplicationOutbox.ValidatePayload(node, operation);
            if (route == null) continue;
            if (route.SourceStorage.BindingFingerprint != source.BindingFingerprint || route.TargetStorage.Authority != target)
                throw new InvalidDataException("Historical destination descriptor is outside the native source scope.");
            return (new[] { new HolonReplicationDestinationBinding(route, operation, operation) }, false);
        }
        return (Array.Empty<HolonReplicationDestinationBinding>(), false);
    }

    internal static async Task<int> ApproveAsync(IAsyncTransaction tx, HolonReplicationEnrollment enrollment, Guid operation)
    {
        var added = 0;
        foreach (var proposed in enrollment.NativeRoutes)
        {
            var source = proposed.SourceStorage;
            var target = proposed.TargetStorage.Authority;
            var perHost = HolonReplicationRoutes.IsPerHostStore(target);
            var tracked = HolonReplicaRefill.IsTracked(target);
            var known = await ReadAllAsync(tx, source, target).ConfigureAwait(false);
            var same = known.Bindings.FirstOrDefault(value =>
                value.Route.TargetStorage.BindingFingerprint == proposed.TargetStorage.BindingFingerprint);
            if (!perHost && same == null && known.Bindings.Count > 0) throw new HolonDestinationRebindRequiredException();
            if (known.Recorded && same != null) continue;
            var fileId = FileId(source, proposed.TargetStorage);
            if (perHost && same == null)
            {
                if ((await NodesAsync(tx, "MATCH (d:CosmicDestinationBinding {Key:$id}) RETURN d", new { id = fileId })
                        .ConfigureAwait(false)).Count > 0)
                    continue; // Retired: it is never registered again.
                if (known.Bindings.Count >= MaximumReplicaFiles)
                    throw new InvalidDataException("Too many replica files in use; unused files have not been retired yet.");
            }
            // A new file or tracked store starts incomplete; FillIfEmptyAsync or a refill completes it after this commits.
            if (tracked && same == null) await LockSequenceAsync(tx).ConfigureAwait(false);
            var records = new List<HolonReplicationDestinationBinding>();
            // A destination known only from history keeps its approval when another file is added.
            if (!known.Recorded) records.AddRange(known.Bindings);
            if (same == null) records.Add(new HolonReplicationDestinationBinding(proposed, operation, operation));
            foreach (var binding in records)
            {
                var json = HolonDestinationBindingRecord.Capture(binding);
                var id = FileId(source, binding.Route.TargetStorage);
                var row = new Dictionary<string, object> { ["Key"] = id, ["RecordJson"] = json,
                    ["RecordDigest"] = HolonDestinationBindingRecord.Digest(json),
                    ["EstablishedOperationId"] = binding.EstablishedOperationId.ToString("D") };
                if (tracked)
                {
                    row["Filled"] = false;
                    if (same == null && id == fileId) row["Unchecked"] = true;
                }
                if (perHost) row["LastSeenUtcTicks"] = DateTime.UtcNow.Ticks;
                // The unique native Key prevents concurrent first writers from replacing each other's physical
                // destination. Conflicts abort the entire write.
                await RunAsync(tx, "CREATE (d:CosmicDestinationBinding) SET d=$row", new { row }).ConfigureAwait(false);
                added++;
            }
        }
        return added;
    }

    /// <summary>Every destination approved for this source that has not been retired.</summary>
    internal static async Task<IReadOnlyList<HolonReplicationRouteBinding>> ReadApprovedAsync(IAsyncTransaction tx,
        CosmicStorageIdentity source)
    {
        var rows = await NodesAsync(tx, "MATCH (d:CosmicDestinationBinding) WHERE d.Key STARTS WITH $prefix "
            + "AND coalesce(d.Retired,false)=false RETURN d ORDER BY coalesce(d.LastSeenUtcTicks,0) DESC, d.Key LIMIT 256",
            new { prefix = source.BindingFingerprint + ":" }).ConfigureAwait(false);
        return rows.Select(node =>
        {
            var parts = Text(node, "Key").Split(':');
            if (parts.Length < 2 || !Enum.TryParse(parts[1], out ProviderType target))
                throw new InvalidDataException("Invalid native destination approval record.");
            return Read(node, source, target).Route;
        }).ToList();
    }

    // A file being filled has a run id; clearing it makes that run start again.
    private const string Unfill = "SET d.Filled=false REMOVE d.RefillId";
    private const string CompleteOrFilling = "(d.Filled=true OR d.RefillId IS NOT NULL) ";

    /// <summary>A write that does not queue for a tracked file leaves that file incomplete, unless the file is named in
    /// <paramref name="holders"/> as already having the change. Called with the sequence node held.</summary>
    internal static async Task UnfillMissedAsync(IAsyncTransaction tx, HolonReplicationEnrollment enrollment,
        IReadOnlyCollection<string> holders = null)
    {
        foreach (var group in enrollment.NativeRoutes.GroupBy(route => route.SourceStorage.BindingFingerprint))
        {
            var source = group.First().SourceStorage;
            foreach (var target in PerHostStores)
            {
                var queued = FileKeys(source, group.Where(route => route.TargetStorage.Authority == target)
                    .Select(route => route.TargetStorage.BindingFingerprint).Concat(holders ?? Array.Empty<string>()));
                await RunAsync(tx, "MATCH (d:CosmicDestinationBinding) WHERE d.Key STARTS WITH $files AND NOT d.Key IN $queued "
                    + "AND " + CompleteOrFilling + Unfill,
                    new { files = Key(source, target) + ":", queued }).ConfigureAwait(false);
            }
        }
    }

    /// <summary>A write that queues nothing leaves every tracked file incomplete, except those of
    /// <paramref name="source"/> named in <paramref name="holders"/>. A store with no approvals, which replicates to
    /// nothing, is not slowed by it.</summary>
    internal static async Task UnfillUnqueuedAsync(IAsyncTransaction tx, CosmicStorageIdentity source = null,
        IReadOnlyCollection<string> holders = null)
    {
        if ((await NodesAsync(tx, "MATCH (d:CosmicDestinationBinding) RETURN d LIMIT 1", new { }).ConfigureAwait(false))
                .Count == 0) return;
        await LockSequenceAsync(tx).ConfigureAwait(false);
        var except = source == null ? new List<string>() : FileKeys(source, holders);
        await RunAsync(tx, "MATCH (d:CosmicDestinationBinding) WHERE NOT d.Key IN $except AND " + CompleteOrFilling + Unfill,
            new { except }).ConfigureAwait(false);
    }

    private static string Text(INode node, string property)
        => node.Properties.TryGetValue(property, out var value) && value is string text
            ? text : throw new InvalidDataException("Invalid destination identity field: " + property);
}
