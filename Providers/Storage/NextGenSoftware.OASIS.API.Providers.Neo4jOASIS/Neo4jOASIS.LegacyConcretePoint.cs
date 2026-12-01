using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Neo4j.Driver;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Queries;

namespace NextGenSoftware.OASIS.API.Providers.Neo4jOASIS;

public partial class Neo4jOASIS
{
    private sealed class NeoLegacyConcreteReadScope(IAsyncTransaction transaction, Uri endpoint, CancellationToken token)
    {
        private NeoConcreteReadOwner owner;
        internal string StorageBinding => owner?.Catalog?.StorageIdentity.BindingFingerprint;

        internal async Task<Holon> ReadAsync(Neo4j.Driver.INode node)
        {
            token.ThrowIfCancellationRequested();
            if (!IsConcreteLocator(node)) return ReadHolonNode(node);
            owner ??= await CaptureConcreteReadOwnerAsync(transaction, endpoint, Array.Empty<CosmicConcreteTypeManifest>(),
                token.ThrowIfCancellationRequested, token).ConfigureAwait(false);
            return await ReadConcreteLocatorAsync(transaction, owner, node, token).ConfigureAwait(false);
        }
    }

    private static bool IsConcreteLocator(Neo4j.Driver.INode node)
        => node.Properties.ContainsKey("ConcreteRoute") || node.Properties.ContainsKey("ConcreteManifest")
            || node.Properties.ContainsKey("ConcretePartition") || node.Properties.ContainsKey("ConcreteContract");

    private static async Task<Holon> ReadConcreteLocatorAsync(IAsyncTransaction transaction, NeoConcreteReadOwner owner,
        Neo4j.Driver.INode locator, CancellationToken token)
    {
        if (owner.Catalog == null || locator["Id"] is not string rawId || !Guid.TryParseExact(rawId, "D", out var id)
            || locator["ConcreteRoute"] is not string fingerprint)
            throw new InvalidDataException("The selected native concrete locator is malformed.");
        var parameters = new Dictionary<string, object>();
        var query = owner.Storage.HydratedSource(owner.Catalog, "selected", parameters, selectedId: id)
            + "RETURN selected LIMIT 2";
        var rows = await (await transaction.RunAsync(query, parameters).ConfigureAwait(false)).ToListAsync().ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        if (rows.Count != 1 || rows[0]["selected"] is not Neo4j.Driver.INode payload)
            throw new InvalidDataException("The selected native locator has no unique payload.");
        var record = ReadHolonNode(payload);
        var marker = CosmicConcreteTypeRoute.ReadFrom(record);
        if (record.Id != id || marker.IsError || marker.Result?.Fingerprint != fingerprint
            || !Equals(locator["ProviderRevisionId"], payload["ProviderRevisionId"]))
            throw new InvalidDataException("The selected native locator changed or disagrees with its payload.", marker.Exception);
        return record;
    }
}
