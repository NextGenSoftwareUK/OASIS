using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Neo4j.Driver;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;
namespace NextGenSoftware.OASIS.API.Providers.Neo4jOASIS;
public partial class Neo4jOASIS
{
    // Marker belongs only to this trusted compiler, never external CQL text.
    // Keeping a valid legacy MATCH after it preserves unenrolled compilation.
    private static string ConcreteSourceToken(bool scopeChildren=false)
        =>"/*COSMIC_TPC_SOURCE:h:"+(scopeChildren?"leftInput":"")+"*/MATCH (h:Holon) ";
    private sealed class NeoConcreteReadOwner
    {
        private readonly NeoConcreteTypeStorage storage;
        internal NeoConcreteTypeStorage Storage => storage;
        internal CosmicConcreteTypeCatalog Catalog {get;}
        private static readonly Regex Token=new(@"/\*COSMIC_TPC_SOURCE:h:(leftInput)?\*/MATCH \(h:Holon\) (?<seek>/\*COSMIC_SEEK\*/.*?/\*END_SEEK\*/)?",
            RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(100));
        internal NeoConcreteReadOwner(NeoConcreteTypeStorage storage,CosmicConcreteTypeCatalog catalog)
        {this.storage=storage;Catalog=catalog;}
        internal string Bind(string query,Dictionary<string,object> parameters)
        {
            var bound=Token.Replace(query,match=>Catalog==null?"MATCH (h:Holon) "+match.Groups["seek"].Value:
                storage.HydratedSource(Catalog,"h",parameters,match.Groups[1].Success?new[]{"leftInput"}:null));
            if(bound.Contains("/*COSMIC_TPC_SOURCE:",StringComparison.Ordinal))
                throw new InvalidDataException("A native concrete source token has an unsupported alias scope.");
            if(bound.Length>2097152)throw new NeoCqlLimitException("Concrete native query exceeds its translation work bound.");
            return bound;
        }
        internal OASISResult<T> Complete<T>(OASISResult<T> result)
        {
            if(result!=null&&!result.IsError&&result.IsLoaded&&Catalog!=null&&Catalog.Routes.Count!=0)
            {result.MetaData??=new();result.MetaData[CosmicConcreteTypeRoute.StorageBindingResultKey]=Catalog.StorageIdentity.BindingFingerprint;}
            return result;
        }
    }
    private static IReadOnlyList<CosmicConcreteTypeManifest> ConcreteRequirements<T>(CosmicQuery<T> query,CosmicSetQueryPlan<T> set=null)
        where T:IHolon
    {
        var manifests=new List<CosmicConcreteTypeManifest>(query.ConcreteTypeManifests);
        void Add(CosmicSetQueryPlan<T> plan)
        {
            if(plan==null)return;
            manifests.AddRange(plan.Query.Anchor.ConcreteTypeManifests);manifests.AddRange(plan.Query.RightInput.Anchor.ConcreteTypeManifests);
            Add(plan.LeftSet);Add(plan.RightSet);
        }
        Add(set);return manifests.GroupBy(value=>value.Fingerprint,StringComparer.Ordinal).Select(group=>group.First()).ToArray();
    }
    private static async Task<NeoConcreteReadOwner> CaptureConcreteReadOwnerAsync(IAsyncTransaction transaction,Uri endpoint,
        IEnumerable<CosmicConcreteTypeManifest> required,Action check,CancellationToken token)
    {
        check();token.ThrowIfCancellationRequested();
        var probe=await transaction.RunAsync("MATCH (c:CosmicConcreteTypeCatalog) RETURN count(c) AS n").ConfigureAwait(false);
        var counts=await probe.ToListAsync().ConfigureAwait(false);check();
        if(counts.Count!=1)throw new InvalidDataException("The native concrete catalogue probe is invalid.");
        var needed=required.ToArray();
        if(counts[0]["n"].As<long>()==0)
        {
            var cursor = await transaction.RunAsync(
                "MATCH (h:Holon) WHERE any(key IN keys(h) WHERE key IN $protectedKeys) RETURN 1 AS invalid LIMIT 1",
                new Dictionary<string, object> { ["protectedKeys"] = new[] { "ConcreteRoute", "ConcreteManifest", "ConcretePartition", "ConcreteContract" } })
                .ConfigureAwait(false);
            var unknown=await cursor.ToListAsync().ConfigureAwait(false);check();
            if(unknown.Count!=0||needed.Length!=0)throw new InvalidDataException("A concrete source has no actual enrolled catalogue.");
            return new NeoConcreteReadOwner(null,null);
        }
        if(endpoint==null)throw new InvalidOperationException("This captured native transport has no provable endpoint binding.");
        var metadata=await transaction.RunAsync("CALL db.info() YIELD id,name RETURN id,name").ConfigureAwait(false);
        var identity=ReadStorageIdentity(await metadata.ToListAsync().ConfigureAwait(false),endpoint);check();
        var storage=new NeoConcreteTypeStorage(transaction,identity,check);var catalog=await storage.ReadCatalogAsync().ConfigureAwait(false);
        if(needed.Any(manifest=>!catalog.Manifests.Any(actual=>actual.Fingerprint==manifest.Fingerprint)))
            throw new NotSupportedException("The frozen concrete model is not enrolled in this actual native source.");
        // Actual Neo read-committed owner, never advertised as snapshot isolation.
        // Catalogue/physical refusal precedes all business filtering/window/count.
        await storage.ValidateIntegrityAsync(catalog).ConfigureAwait(false);check();token.ThrowIfCancellationRequested();
        return new NeoConcreteReadOwner(storage,catalog);
    }
}
