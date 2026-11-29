using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using NextGenSoftware.OASIS.API.Core.Holons;
using System.Threading.Tasks;
using Neo4j.Driver;
using INode = Neo4j.Driver.INode;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;

namespace NextGenSoftware.OASIS.API.Providers.Neo4jOASIS;

// Physical primitives only; no provider registration or capability enrollment.
// The caller supplies its already-held SDK transaction and its actual identity.
internal sealed class NeoConcreteTypeStorage
{
    internal const string CatalogLabel="CosmicConcreteTypeCatalog";
    internal const string PayloadRelationship="HAS_CONCRETE_PAYLOAD";
    private readonly IAsyncTransaction runner;
    internal bool OwnsTransaction(IAsyncTransaction owner) => ReferenceEquals(runner, owner);
    private readonly CosmicStorageIdentity identity;
    private readonly Action check;
    private string validatedCatalogFingerprint;
    internal NeoConcreteTypeStorage(IAsyncTransaction runner,CosmicStorageIdentity identity,Action check)
    {this.runner=runner??throw new ArgumentNullException(nameof(runner));this.identity=identity??throw new ArgumentNullException(nameof(identity));this.check=check??throw new ArgumentNullException(nameof(check));}
    private static string Q(string value)=>"`"+value.Replace("`","``")+"`";
    private static void Alias(string value)
    {if(string.IsNullOrEmpty(value)||value.Length>64||!char.IsLetter(value[0])||value.Any(c=>!char.IsLetterOrDigit(c)&&c!='_'))throw new ArgumentException("A captured native alias is required.");}
    private void Bound(CosmicConcreteTypeCatalog catalog)
    {if(catalog==null||catalog.StorageIdentity.BindingFingerprint!=identity.BindingFingerprint)throw new InvalidDataException("The concrete layout belongs to another actual native store.");}
    private async Task<List<IRecord>> Rows(string cypher,IDictionary<string,object> parameters=null)
    {
        check();var cursor=await runner.RunAsync(cypher,parameters??new Dictionary<string,object>()).ConfigureAwait(false);
        var rows=await cursor.ToListAsync().ConfigureAwait(false);check();return rows;
    }
    internal async Task<CosmicConcreteTypeCatalog> ReadCatalogAsync()
    {
        var rows=await Rows("MATCH (c:"+CatalogLabel+") RETURN c LIMIT 65").ConfigureAwait(false);
        if(rows.Count>64)throw new InvalidDataException("The native concrete catalog exceeds its manifest bound.");
        var manifests=new List<CosmicConcreteTypeManifest>();long bytes=0;
        foreach(var row in rows)
        {
            var node=row["c"].As<INode>();
            if(node.Properties.Count!=4||node.Labels.Count!=1||node.Labels[0]!=CatalogLabel
                ||!node.Properties.TryGetValue("StorageBinding",out var binding)||binding is not string stored||stored!=identity.BindingFingerprint
                ||!node.Properties.TryGetValue("ManifestJson",out var value)||value is not string encoded)
                throw new InvalidDataException("A native concrete catalog entry is malformed or belongs to another store.");
            bytes=checked(bytes+Encoding.UTF8.GetByteCount(encoded));if(bytes>8388608)throw new InvalidDataException("The native concrete catalog exceeds its payload bound.");
            var parsed=CosmicConcreteTypeManifest.Parse(encoded);
            if(parsed.IsError||parsed.Result==null||!node.Properties.TryGetValue("Root",out var root)||root is not string name||name!=parsed.Result.RootContractIdentity
                ||!node.Properties.TryGetValue("ManifestFingerprint",out var fingerprint)||fingerprint is not string digest||digest!=parsed.Result.Fingerprint
                ||parsed.Result.ToJson()!=encoded)throw new InvalidDataException("A native concrete manifest is not canonical.");
            manifests.Add(parsed.Result);
        }
        return new CosmicConcreteTypeCatalog(identity,manifests);
    }
    internal static string PartitionConstraintName(CosmicConcreteTypePartition partition)
        =>"cosmic_concrete_id_"+partition.Name.Substring(4);
    // The explicit host executes these in a schema-only transaction before the
    // data registration below. A missing/mismatched constraint is an error;
    // ordinary reads, writes and replica delivery never manufacture schema.
    internal static IReadOnlyList<string> RegistrationSchemaCommands(CosmicConcreteTypeManifest manifest)
    {
        if(manifest==null)throw new ArgumentNullException(nameof(manifest));
        var commands=new List<string>{"CREATE CONSTRAINT cosmic_concrete_catalog_root IF NOT EXISTS FOR (c:"+CatalogLabel+") REQUIRE c.Root IS UNIQUE",
            "CREATE CONSTRAINT cosmic_concrete_registry_key IF NOT EXISTS FOR (r:CosmicConcreteTypeRegistry) REQUIRE r.Key IS UNIQUE"};
        commands.AddRange(manifest.Partitions.Select(part=>"CREATE CONSTRAINT "+Q(PartitionConstraintName(part))+" IF NOT EXISTS FOR (v:"+Q(part.Name)+") REQUIRE v.Id IS UNIQUE"));
        return commands.AsReadOnly();
    }
    internal async Task<CosmicConcreteTypeRegistration> RegisterAfterSchemaAsync(CosmicConcreteTypeManifest manifest)
    {
        if(manifest==null)throw new ArgumentNullException(nameof(manifest));
        var expected=new Dictionary<string,(string Label,string Property)>(StringComparer.Ordinal){
            ["cosmic_concrete_catalog_root"]=(CatalogLabel,"Root"),["cosmic_concrete_registry_key"]=("CosmicConcreteTypeRegistry","Key")};
        foreach(var part in manifest.Partitions)expected.Add(PartitionConstraintName(part),(part.Name,"Id"));
        var constraints=await Rows("SHOW CONSTRAINTS YIELD name,type,entityType,labelsOrTypes,properties WHERE name IN $names RETURN name,type,entityType,labelsOrTypes,properties",
            new Dictionary<string,object>{{"names",expected.Keys.ToArray()}}).ConfigureAwait(false);
        if(constraints.Count!=expected.Count)throw new InvalidDataException("Explicit concrete schema registration has not provisioned all required constraints.");
        foreach(var row in constraints)
        {
            if(!expected.TryGetValue(row["name"].As<string>(),out var shape)||row["entityType"].As<string>()!="NODE"
                ||!new[]{"UNIQUENESS","NODE_KEY"}.Contains(row["type"].As<string>(),StringComparer.Ordinal)
                ||!row["labelsOrTypes"].As<List<string>>().SequenceEqual(new[]{shape.Label},StringComparer.Ordinal)
                ||!row["properties"].As<List<string>>().SequenceEqual(new[]{shape.Property},StringComparer.Ordinal))
                throw new InvalidDataException("An existing concrete schema constraint has a different native contract.");
        }
        // This one native registry row serializes registration across application
        // nodes; two independently captured catalogs cannot publish conflicting
        // root/contract ownership under different root keys.
        var registry=await Rows("MATCH (r:CosmicConcreteTypeRegistry) RETURN r LIMIT 2").ConfigureAwait(false);
        if(registry.Count>1)throw new InvalidDataException("An unrelated native registry namespace cannot be adopted.");
        if(registry.Count==1)
        {
            var node=registry[0]["r"].As<INode>();
            if(node.Labels.Count!=1||node.Labels[0]!="CosmicConcreteTypeRegistry"||node.Properties.Count!=2
                ||!node.Properties.TryGetValue("Key",out var registryKey)||registryKey is not string keyValue||keyValue!="global"
                ||!node.Properties.TryGetValue("Epoch",out var registryEpoch)||registryEpoch is not long storedEpoch||storedEpoch<0)
                throw new InvalidDataException("An unrelated or malformed native registry cannot be adopted.");
        }
        var locked=await Rows("MERGE (r:CosmicConcreteTypeRegistry {Key:'global'}) ON CREATE SET r.Epoch=0 SET r.Epoch=r.Epoch+1 RETURN r.Epoch AS epoch").ConfigureAwait(false);
        if(locked.Count!=1||locked[0]["epoch"] is not long epoch||epoch<1)throw new InvalidDataException("The native concrete registry lock is malformed.");
        var catalog=await ReadCatalogAsync().ConfigureAwait(false);var prior=catalog.Manifests.SingleOrDefault(item=>item.RootContractIdentity==manifest.RootContractIdentity);
        if(prior!=null)
        {
            if(prior.Fingerprint!=manifest.Fingerprint)throw new InvalidOperationException("An enrolled concrete model cannot be silently remapped or migrated.");
            await ValidateIntegrityAsync(catalog).ConfigureAwait(false);return new CosmicConcreteTypeRegistration(catalog,manifest.Fingerprint,false);
        }
        var next=new CosmicConcreteTypeCatalog(identity,catalog.Manifests.Concat(new[]{manifest}));
        foreach(var part in manifest.Partitions)
            await AssertNoRows("MATCH (v:"+Q(part.Name)+")",null,"An existing populated native label cannot be adopted as a concrete model.").ConfigureAwait(false);
        var key=manifest.DiscriminatorMetadataKey;var values=manifest.Partitions.Select(part=>part.DiscriminatorValue).ToArray();
        var query=CosmicQuery<Holon>.Create().Where(row=>values.Contains(CosmicQueryMetadata.Value<string>(row,key)));
        if(query.IsError)throw new InvalidDataException("The existing-row registration domain cannot be captured.");
        var translator=new NeoCqlTranslator();var predicate=string.Join(" AND ",query.Result.Predicates.Select(node=>translator.Translate(node)));
        await AssertNoRows("MATCH (h:Holon) WHERE h.ConcreteRoute IS NULL OPTIONAL MATCH (h)-[p:HAS_CQL_PROJECTION]->(h) WITH h,p WHERE "+predicate,
            translator.Parameters,"Existing flat hierarchy data requires an explicit physical migration; registration never moves it.").ConfigureAwait(false);
        var entry=new Dictionary<string,object>{{"Root",manifest.RootContractIdentity},{"ManifestFingerprint",manifest.Fingerprint},
            {"ManifestJson",manifest.ToJson()},{"StorageBinding",identity.BindingFingerprint}};
        var inserted=await Rows("CREATE (c:"+CatalogLabel+") SET c=$entry RETURN c.Root AS root",new Dictionary<string,object>{{"entry",entry}}).ConfigureAwait(false);
        if(inserted.Count!=1||inserted[0]["root"].As<string>()!=manifest.RootContractIdentity)throw new InvalidDataException("The native concrete catalog registration was not acknowledged.");
        await ValidateIntegrityAsync(next).ConfigureAwait(false);return new CosmicConcreteTypeRegistration(next,manifest.Fingerprint,true);
    }
    private static string Parameter(IDictionary<string,object> parameters,object value)
    {
        var name="concrete"+parameters.Count;
        while(parameters.ContainsKey(name))name+="x";
        parameters.Add(name,value);return "$"+name;
    }
    internal static string RouteMatches(string locator,CosmicConcreteTypeRoute route,IDictionary<string,object> parameters)
    {
        Alias(locator);
        return locator+".ConcreteRoute="+Parameter(parameters,route.Fingerprint)
            +" AND "+locator+".ConcreteManifest="+Parameter(parameters,route.ManifestFingerprint)
            +" AND "+locator+".ConcretePartition="+Parameter(parameters,route.PartitionName)
            +" AND "+locator+".ConcreteContract="+Parameter(parameters,route.ContractIdentity);
    }
    // Binds the full physical node before the existing native projection,
    // predicates, relationship expansion, ordering, count or window execute.
    internal string HydratedSource(CosmicConcreteTypeCatalog catalog,string fullAlias,IDictionary<string,object> parameters,IReadOnlyList<string> carried=null,Guid? selectedId=null)
    {
        Bound(catalog);Alias(fullAlias);if(parameters==null)throw new ArgumentNullException(nameof(parameters));
        if(validatedCatalogFingerprint!=catalog.Fingerprint)throw new InvalidOperationException("Validate the actual held native layout before binding its business source.");
        var carry=carried?.ToArray()??Array.Empty<string>();foreach(var name in carry)Alias(name);
        if(carry.Length>16||carry.Distinct(StringComparer.Ordinal).Count()!=carry.Length||carry.Contains(fullAlias))throw new ArgumentException("A bounded distinct carried native scope is required.");
        var locator=fullAlias+"ConcreteLocator";
        var clauses = selectedId.HasValue
            ? "MATCH ("+locator+":Holon {Id:"+Parameter(parameters,selectedId.Value.ToString("D"))+"}) "
            : "MATCH ("+locator+":Holon) ";
        var candidates=new List<string>();
        for(var index=0;index<catalog.Routes.Count;index++)
        {
            var route=catalog.Routes[index];var payload=fullAlias+"ConcretePayload"+index;
            clauses+="OPTIONAL MATCH ("+locator+")-["+payload+"Link:"+PayloadRelationship+"]->("+payload+":"+Q(route.PartitionName)+") WHERE "
                +RouteMatches(locator,route,parameters)+" AND "+payload+".Id="+locator+".Id ";
            candidates.Add("WHEN "+RouteMatches(locator,route,parameters)+" THEN "+payload);
        }
        clauses+="WITH CASE WHEN "+locator+".ConcreteRoute IS NULL THEN "+locator+" "+string.Join(" ",candidates)+" ELSE null END AS "+fullAlias+(carry.Length==0?"":","+string.Join(",",carry))+" ";
        if(clauses.Length>1048576)throw new InvalidDataException("The native concrete source exceeds its translation bound.");
        return clauses;
    }
    private async Task AssertNoRows(string cypher,IDictionary<string,object> parameters,string message)
    {
        var rows=await Rows(cypher+" RETURN 1 AS invalid LIMIT 1",parameters).ConfigureAwait(false);
        if(rows.Count!=0)throw new InvalidDataException(message);
    }
    internal async Task ValidateIntegrityAsync(CosmicConcreteTypeCatalog catalog)
    {
        validatedCatalogFingerprint=null;Bound(catalog);var parameters=new Dictionary<string,object>();
        var known=catalog.Routes.Count==0?"false":string.Join(" OR ",catalog.Routes.Select(route=>"("+RouteMatches("g",route,parameters)+")"));
        await AssertNoRows("MATCH (g:Holon) WHERE any(key IN keys(g) WHERE key IN ['ConcreteRoute','ConcreteManifest','ConcretePartition','ConcreteContract']) AND NOT ("+known+")",parameters,
            "A global identity locator has an unknown concrete route.").ConfigureAwait(false);
        await AssertNoRows("MATCH (g:Holon) WHERE g.ConcreteRoute IS NOT NULL AND (size(labels(g))<>1 OR any(key IN keys(g) WHERE NOT key IN "
            +"['Id','ProviderKey','ProviderRevisionId','ParentHolonId','HolonType','CreatedByAvatarId','ModifiedByAvatarId','DeletedByAvatarId','IsPublic','IsActive','IsDeleted','Version','VersionId','PreviousVersionId','ConcreteRoute','ConcreteManifest','ConcretePartition','ConcreteContract']))",null,
            "A concrete locator duplicates business payload or has an unsupported physical label.").ConfigureAwait(false);
        await AssertNoRows("MATCH (g:Holon)-[:HAS_CQL_PROJECTION]->(g) WHERE g.ConcreteRoute IS NOT NULL",null,
            "A concrete locator must not duplicate its full payload projection.").ConfigureAwait(false);
        long records=0,upperBoundBytes=0;
        foreach(var route in catalog.Routes)
        {
            var label=Q(route.PartitionName);var p=new Dictionary<string,object>();var match=RouteMatches("g",route,p);
            var payloadMatch=RouteMatches("v",route,p);
            var measured=await Rows("MATCH (v:"+label+") WITH v LIMIT 10001 RETURN count(v) AS n,coalesce(sum(4*size(coalesce(v.SnapshotJson,''))),0) AS bytes").ConfigureAwait(false);
            if(measured.Count!=1)throw new InvalidDataException("The native concrete payload measurement is invalid.");
            records=checked(records+measured[0]["n"].As<long>());upperBoundBytes=checked(upperBoundBytes+measured[0]["bytes"].As<long>());
            if(records>10000||upperBoundBytes>67108864)throw new InvalidDataException("Concrete integrity proof exceeds its record/payload work bound.");
            await AssertNoRows("MATCH (v:"+label+") OPTIONAL MATCH (v)-[p:HAS_CQL_PROJECTION]->(v) "
                +"WITH v,collect(p) AS ps WITH v,ps,head(ps) AS p WHERE v:Holon OR size(labels(v))<>1 OR v.SnapshotJson IS NULL "
                +"OR size(ps)<>1 OR NOT coalesce(p.SchemaVersion=$schema AND p.f_Id=toLower(v.Id) "
                +"AND p.f_HasChildManifest IN [true,false] AND p.f_ChildIds IS NOT NULL AND coalesce(p.ProviderRevisionId,'')=coalesce(v.ProviderRevisionId,''),false)",
                new Dictionary<string,object>{{"schema",NeoCqlProjection.SchemaVersion}},"A full concrete node has an invalid native projection or duplicates the global business namespace.").ConfigureAwait(false);
            // All aliases are native graph identities; no client-side record
            // join or filtered view stands in for an actual physical label.
            await AssertNoRows("MATCH (v:"+label+") OPTIONAL MATCH (g:Holon)-[e:"+PayloadRelationship+"]->(v) "
                +"WITH v,collect(g) AS owners,count(e) AS links WHERE links<>1 OR size(owners)<>1 "
                +"OR NOT coalesce("+payloadMatch+" AND head(owners).ConcreteRoute=v.ConcreteRoute "
                +"AND head(owners).ConcreteManifest=v.ConcreteManifest AND head(owners).ConcretePartition=v.ConcretePartition "
                +"AND head(owners).ConcreteContract=v.ConcreteContract AND head(owners).Id=v.Id "
                +"AND head(owners).ProviderRevisionId=v.ProviderRevisionId,false)",p,
                "A full concrete payload has no unique matching global identity owner.").ConfigureAwait(false);
            var labelParameter=Parameter(p,route.PartitionName);
            await AssertNoRows("MATCH (g:Holon) WHERE "+match+" OPTIONAL MATCH (g)-[e:"+PayloadRelationship+"]->(v) "
                +"WITH g,collect(v) AS payloads,count(e) AS links WHERE links<>1 OR size(payloads)<>1 OR NOT coalesce(g.ProviderKey=g.Id,false) OR NOT "+labelParameter+" IN labels(head(payloads))"
                +" OR NOT coalesce(head(payloads).Id=g.Id AND head(payloads).ProviderRevisionId=g.ProviderRevisionId,false)",p,
                "A concrete global identity locator has no unique complete physical payload.").ConfigureAwait(false);
        }
        check();validatedCatalogFingerprint=catalog.Fingerprint;
    }
    internal async Task ApplySelectedPayloadsAsync(CosmicConcreteTypeWriteCapture capture, IReadOnlyCollection<Guid> selected, bool hardDelete)
    {
        ArgumentNullException.ThrowIfNull(capture);
        ArgumentNullException.ThrowIfNull(selected);
        if (validatedCatalogFingerprint != capture.Catalog.Fingerprint || selected.Count == 0
            || selected.Count > CosmicConcreteTypeWriteCapture.MaximumRoutes
            || selected.Distinct().Count() != selected.Count
            || capture.Routes.Keys.Any(id => !selected.Contains(id)))
            throw new InvalidDataException("The held graph write does not match its validated concrete payload selection.");
        try
        {
            foreach (var id in selected.Where(capture.Routes.ContainsKey).OrderBy(id => id))
            {
                if (hardDelete) await DeletePayloadAsync(capture, id).ConfigureAwait(false);
                else await MoveWrittenPayloadAsync(capture, id).ConfigureAwait(false);
            }
        }
        finally { validatedCatalogFingerprint = null; }
    }

    private async Task MoveWrittenPayloadAsync(CosmicConcreteTypeWriteCapture capture,Guid id)
    {
        if(capture==null||!capture.Routes.TryGetValue(id,out var requested))throw new InvalidDataException("A trusted selected concrete write capture is required.");
        var catalog=capture.Catalog;Bound(catalog);
        if(validatedCatalogFingerprint!=catalog.Fingerprint)throw new InvalidOperationException("Validate the actual native layout before changing its physical payload.");
        var route=catalog.Resolve(requested);var parameters=new Dictionary<string,object>{{"id",id.ToString("D")},
            {"route",route.Fingerprint},{"manifest",route.ManifestFingerprint},{"partition",route.PartitionName},{"contract",route.ContractIdentity}};
        // The existing conditional owner has already checked/replaced this full
        // authorized row and native projection. Copy native values before the
        // one transaction redacts its canonical identity locator.
        var locator="{Id:g.Id,ProviderKey:g.ProviderKey,ProviderRevisionId:g.ProviderRevisionId,ParentHolonId:p.f_ParentHolonId,HolonType:g.HolonType,"
            +"CreatedByAvatarId:p.f_CreatedByAvatarId,ModifiedByAvatarId:p.f_ModifiedByAvatarId,DeletedByAvatarId:p.f_DeletedByAvatarId,"
            +"IsPublic:p.f_IsPublic,IsActive:p.f_IsActive,IsDeleted:p.f_IsDeleted,Version:p.f_Version,VersionId:p.f_VersionId,PreviousVersionId:p.f_PreviousVersionId,"
            +"ConcreteRoute:$route,ConcreteManifest:$manifest,ConcretePartition:$partition,ConcreteContract:$contract}";
        var rows=await Rows("MATCH (g:Holon {Id:$id})-[p:HAS_CQL_PROJECTION]->(g) WHERE g.SnapshotJson IS NOT NULL "
            +"MERGE (v:"+Q(route.PartitionName)+" {Id:$id}) WITH g,p,v OPTIONAL MATCH (v)-[old:HAS_CQL_PROJECTION]->(v) "
            +"WITH g,p,v,collect(old) AS oldProjections FOREACH (prior IN oldProjections | DELETE prior) "
            +"SET v=properties(g),v.ConcreteRoute=$route,v.ConcreteManifest=$manifest,v.ConcretePartition=$partition,v.ConcreteContract=$contract "
            +"CREATE (v)-[vp:HAS_CQL_PROJECTION]->(v) SET vp=properties(p) "
            +"MERGE (g)-[link:"+PayloadRelationship+"]->(v) SET link.RouteFingerprint=$route "
            +"SET g="+locator+" DELETE p RETURN v.SnapshotJson AS snapshot,v.ProviderRevisionId AS revision",parameters).ConfigureAwait(false);
        if(rows.Count!=1||rows[0]["snapshot"] is not string snapshot||string.IsNullOrEmpty(snapshot))
            throw new InvalidDataException("The authorized complete concrete payload was not atomically moved.");
    }
    private async Task DeletePayloadAsync(CosmicConcreteTypeWriteCapture capture,Guid id)
    {
        if(capture==null||!capture.Routes.TryGetValue(id,out var requested))throw new InvalidDataException("A trusted selected concrete deletion capture is required.");
        Bound(capture.Catalog);if(validatedCatalogFingerprint!=capture.Catalog.Fingerprint)throw new InvalidOperationException("Validate the actual native layout before deleting its physical payload.");
        var route=capture.Catalog.Resolve(requested);var parameters=new Dictionary<string,object>{{"id",id.ToString("D")}};
        var match=RouteMatches("g",route,parameters);
        var rows=await Rows("MATCH (g:Holon {Id:$id})-[link:"+PayloadRelationship+"]->(v:"+Q(route.PartitionName)+") WHERE "+match
            +" OPTIONAL MATCH (v)-[projection:HAS_CQL_PROJECTION]->(v) WITH v,link,collect(projection) AS ps WHERE size(ps)=1 "
            +"FOREACH (p IN ps | DELETE p) DELETE link,v RETURN 1 AS removed",parameters).ConfigureAwait(false);
        if(rows.Count!=1)throw new InvalidDataException("The selected complete concrete payload was absent during its atomic hard deletion.");
    }
}
