using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Neo4j.Driver;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.Core.Serialization;
using Newtonsoft.Json.Linq;

namespace NextGenSoftware.OASIS.API.Providers.Neo4jOASIS;

public partial class Neo4jOASIS
{
    private static async Task<(Dictionary<Guid, Holon> Before, NeoConcreteMutation Mutation)> CaptureOrdinaryConcreteSaveAsync(
        IAsyncTransaction transaction, Uri endpoint, IReadOnlyCollection<IRecord> lockedRows,
        IReadOnlyCollection<Holon> proposals, CancellationToken token)
    {
        NeoConcreteReadOwner source = null;
        var before = new Dictionary<Guid, Holon>();
        foreach (var row in lockedRows)
        {
            token.ThrowIfCancellationRequested();
            var node = row["h"].As<Neo4j.Driver.INode>();
            Holon record;
            if (IsConcreteLocator(node))
            {
                source ??= await CaptureConcreteReadOwnerAsync(transaction, endpoint, Array.Empty<CosmicConcreteTypeManifest>(),
                    token.ThrowIfCancellationRequested, token).ConfigureAwait(false);
                record = await ReadConcreteLocatorAsync(transaction, source, node, token).ConfigureAwait(false);
            }
            else record = ReadHolonNode(node);
            if (!before.TryAdd(record.Id, record))
                throw new InvalidDataException("The locked graph contains a repeated native identity.");
        }
        var routes = new Dictionary<Guid, CosmicConcreteTypeRoute>();
        foreach (var proposal in proposals)
        {
            before.TryGetValue(proposal.Id, out var observed);
            var route = PreserveOrdinaryConcreteRoute(proposal, observed, source?.Catalog);
            if (route != null) routes.Add(proposal.Id, route);
        }
        var mutation = routes.Count == 0 ? null
            : new NeoConcreteMutation(transaction, source.Storage, new CosmicConcreteTypeWriteCapture(source.Catalog, routes));
        return (before, mutation);
    }

    private static CosmicConcreteTypeRoute PreserveOrdinaryConcreteRoute(Holon proposal, Holon observed,
        CosmicConcreteTypeCatalog catalogue)
    {
        var supplied = CosmicConcreteTypeRoute.ReadFrom(proposal);
        var stored = observed == null ? null : CosmicConcreteTypeRoute.ReadFrom(observed);
        if (supplied.IsError || stored?.IsError == true)
            throw new InvalidDataException("An ordinary save has a malformed concrete route marker.");
        if (stored?.Result == null)
        {
            if (supplied.Result != null)
                throw new InvalidDataException("Ordinary saves cannot introduce a concrete physical route.");
            return null;
        }
        var actual = (catalogue ?? throw new InvalidDataException("A marked record requires its held native catalogue."))
            .Resolve(stored.Result);
        if (observed.Id != proposal.Id || supplied.Result != null && !actual.SameRoute(supplied.Result))
            throw new InvalidDataException("The submitted identity or route differs from the stored concrete record.");

        var manifest = catalogue.Manifests.Single(item => item.Fingerprint == actual.ManifestFingerprint);
        var partition = manifest.Partitions.Single(item => item.Name == actual.PartitionName);
        proposal.MetaData ??= new Dictionary<string, object>();
        var aliases = proposal.MetaData.Keys.Where(key => string.Equals(key, manifest.DiscriminatorMetadataKey,
            StringComparison.OrdinalIgnoreCase)).ToArray();
        if (aliases.Length > 1 || aliases.Length == 1 && aliases[0] != manifest.DiscriminatorMetadataKey)
            throw new InvalidDataException("The submitted concrete discriminator is not canonical.");
        if (proposal.MetaData.TryGetValue(manifest.DiscriminatorMetadataKey, out var value))
        {
            var token = StoredRecordJson.CaptureInputToken(value);
            if (token.Type != JTokenType.String || token.Value<string>() != partition.DiscriminatorValue)
                throw new InvalidDataException("The submitted discriminator differs from the stored concrete route.");
        }
        proposal.MetaData[manifest.DiscriminatorMetadataKey] = partition.DiscriminatorValue;
        proposal.MetaData[CosmicConcreteTypeRoute.MetadataKey] = actual.ToMetadataValue();
        return actual;
    }
}
