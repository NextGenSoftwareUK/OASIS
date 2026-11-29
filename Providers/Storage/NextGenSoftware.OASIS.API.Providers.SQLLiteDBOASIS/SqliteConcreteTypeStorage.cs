using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS.Persistence.Repositories;

namespace NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS;

// Internal native owner only. Public TPC enrollment is intentionally absent until
// every legacy read/write/receipt/outbox caller uses this same physical layout.
internal sealed class SqliteConcreteTypeStorage
{
    private const string CatalogTable="CosmicConcreteTypeCatalog";
    private const string RoutePath="$.\"cosmic.type-concrete.route.v1\"";
    private readonly SqliteConnection connection;
    private readonly SqliteTransaction transaction;
    private readonly CosmicStorageIdentity identity;
    private readonly Action check;
    private sealed record Column(string Name,string Type,long Required,string Default,long Key,long Hidden);
    internal SqliteConcreteTypeStorage(SqliteConnection connection,SqliteTransaction transaction,
        CosmicStorageIdentity identity,Action check)
    {
        this.connection=connection??throw new ArgumentNullException(nameof(connection));
        this.transaction=transaction??throw new ArgumentNullException(nameof(transaction));
        if(connection.State!=ConnectionState.Open||!ReferenceEquals(transaction.Connection,connection))
            throw new InvalidOperationException("Concrete storage requires the existing exact enlisted native owner.");
        this.identity=identity??throw new ArgumentNullException(nameof(identity));
        if(SqliteStorageIdentity.Read(connection,transaction).BindingFingerprint!=identity.BindingFingerprint)
            throw new InvalidDataException("The concrete catalog does not belong to this actual held store.");
        this.check=check??throw new ArgumentNullException(nameof(check));
    }
    private static string Q(string identifier)=>"\""+identifier.Replace("\"","\"\"")+"\"";
    private static string S(string literal)=>"'"+literal.Replace("'","''")+"'";
    private SqliteCommand Command(string sql)
    {check();var command=connection.CreateCommand();command.Transaction=transaction;command.CommandText=sql;return command;}
    private object Scalar(string sql)
    {using var command=Command(sql);var result=command.ExecuteScalar();check();return result;}
    private int Execute(string sql,params(string Name,object Value)[] values)
    {using var command=Command(sql);foreach(var pair in values)command.Parameters.AddWithValue(pair.Name,pair.Value??DBNull.Value);
        var result=command.ExecuteNonQuery();check();return result;}
    private List<Column> Columns(string table)
    {
        using var command=Command("PRAGMA table_xinfo("+Q(table)+")");using var reader=command.ExecuteReader();var result=new List<Column>();
        while(reader.Read())
        {if(result.Count>=256)throw new InvalidDataException("Concrete physical schema exceeds its column bound.");
            result.Add(new Column(reader.GetString(1),reader.GetString(2),reader.GetInt64(3),reader.IsDBNull(4)?null:reader.GetString(4),reader.GetInt64(5),reader.GetInt64(6)));}
        check();return result;
    }
    private bool Exists(string table)
        =>Convert.ToInt64(Scalar("SELECT count(*) FROM sqlite_master WHERE type='table' AND name="+S(table)),CultureInfo.InvariantCulture)==1;
    private static bool PhysicalName(string value)=>value!=null&&value.Length==36&&value.StartsWith("tpc_",StringComparison.Ordinal)
        &&value.Substring(4).All(c=>c>='0'&&c<='9'||c>='a'&&c<='f');
    private void PhysicalSchema(string name,IReadOnlyList<Column> root)
    {
        if(!PhysicalName(name)||!Exists(name)||!Columns(name).SequenceEqual(root))
            throw new InvalidDataException("The enrolled physical concrete table is missing or has a different schema.");
    }
    internal CosmicConcreteTypeCatalog ReadCatalog()
    {
        var manifests=new List<CosmicConcreteTypeManifest>();
        if(Exists(CatalogTable))
        {
            var expected=new[]{new Column("Root","TEXT",1,null,1,0),new Column("ManifestFingerprint","TEXT",1,null,0,0),
                new Column("ManifestJson","TEXT",1,null,0,0),new Column("StorageBinding","TEXT",1,null,0,0)};
            if(!Columns(CatalogTable).SequenceEqual(expected))throw new InvalidDataException("The concrete catalog schema is invalid.");
            using var command=Command("SELECT Root,ManifestFingerprint,ManifestJson,StorageBinding FROM "+Q(CatalogTable)+" ORDER BY Root LIMIT 65");
            using(var reader=command.ExecuteReader())
            {
                long bytes=0;
                while(reader.Read())
                {
                    if(manifests.Count>=CosmicConcreteTypeCatalog.MaximumManifests)throw new InvalidDataException("The native concrete catalog exceeds its manifest bound.");
                    var json=reader.GetString(2);bytes+=Encoding.UTF8.GetByteCount(json);
                    if(bytes>8388608)throw new InvalidDataException("The native concrete catalog exceeds its metadata payload bound.");
                    var parsed=CosmicConcreteTypeManifest.Parse(json);
                    if(parsed.IsError||parsed.Result==null||parsed.Result.RootContractIdentity!=reader.GetString(0)
                        ||parsed.Result.Fingerprint!=reader.GetString(1)||reader.GetString(3)!=identity.BindingFingerprint
                        ||parsed.Result.ToJson()!=json)throw new InvalidDataException("The native concrete catalog entry is not canonical and store-bound.");
                    manifests.Add(parsed.Result);
                }
            }
        }
        var catalog=new CosmicConcreteTypeCatalog(identity,manifests);var root=Columns("Holon");
        if(manifests.Count!=0)ValidateCanonicalIndexDomain();
        foreach(var route in catalog.Routes)PhysicalSchema(route.PartitionName,root);
        // Ownership comes from the exact catalogue, never a naming prefix.
        // Unknown protected canonical locators still fail ValidateIntegrity;
        // every row of every enrolled table is checked for orphan/mismatch.
        check();return catalog;
    }
    internal CosmicConcreteTypeRegistration Register(CosmicConcreteTypeManifest manifest)
    {
        if(manifest==null)throw new ArgumentNullException(nameof(manifest));var catalog=ReadCatalog();
        ValidateCanonicalIndexDomain();
        var prior=catalog.Manifests.SingleOrDefault(item=>item.RootContractIdentity==manifest.RootContractIdentity);
        if(prior!=null)
        {
            if(prior.Fingerprint!=manifest.Fingerprint)throw new InvalidOperationException("An existing concrete hierarchy cannot be silently remapped or backfilled.");
            ValidateIntegrity(catalog);return new CosmicConcreteTypeRegistration(catalog,manifest.Fingerprint,false);
        }
        // Only the explicit operator registration calls DDL. No read/save/replica
        // admission invokes this method or manufactures a missing storage identity.
        var next=new CosmicConcreteTypeCatalog(identity,catalog.Manifests.Concat(new[]{manifest}));
        var values=string.Join(",",manifest.Partitions.Select(part=>S(part.DiscriminatorValue)));
        if(Convert.ToInt64(Scalar("SELECT count(*) FROM (SELECT h.Id FROM Holon AS h WHERE NOT ("+HasMarker("h")+")"
            +" AND EXISTS(SELECT 1 FROM json_each(h.MetaDataJson) AS d WHERE d.key="+S(manifest.DiscriminatorMetadataKey)
            +" AND d.type='text' AND d.value IN ("+values+")) LIMIT 1)"),CultureInfo.InvariantCulture)!=0)
            throw new NotSupportedException("Existing flat hierarchy rows require an explicit physical migration; registration never moves them.");
        var columns=Columns("Holon");
        foreach(var name in new[]{"Name","Description","CustomHolonType"})
            if(columns.Single(column=>column.Name==name).Required!=0)throw new NotSupportedException("Concrete locators require nullable business envelope slots.");
        var ddl=Scalar("SELECT sql FROM sqlite_master WHERE type='table' AND name='Holon'") as string;
        if(ddl==null||ddl.Length>131072)throw new InvalidDataException("The canonical physical table has no bounded native schema.");
        var start=Regex.Match(ddl,"^CREATE\\s+TABLE\\s+(?:IF\\s+NOT\\s+EXISTS\\s+)?(?:\"Holon\"|\\[Holon\\]|Holon)\\s*\\(",
            RegexOptions.IgnoreCase|RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(100));
        if(!start.Success)throw new NotSupportedException("The canonical SQLite table schema cannot be cloned faithfully.");
        if(!Exists(CatalogTable))Execute("CREATE TABLE "+Q(CatalogTable)+" (Root TEXT NOT NULL PRIMARY KEY, ManifestFingerprint TEXT NOT NULL UNIQUE, ManifestJson TEXT NOT NULL, StorageBinding TEXT NOT NULL)");
        foreach(var partition in manifest.Partitions)
        {
            if(Exists(partition.Name))throw new InvalidDataException("Unenrolled physical concrete tables cannot be adopted implicitly.");
            Execute("CREATE TABLE "+Q(partition.Name)+" "+ddl.Substring(start.Length-1));
            PhysicalSchema(partition.Name,columns);
        }
        Execute("INSERT INTO "+Q(CatalogTable)+"(Root,ManifestFingerprint,ManifestJson,StorageBinding) VALUES($root,$fingerprint,$json,$storage)",
            ("$root",manifest.RootContractIdentity),("$fingerprint",manifest.Fingerprint),("$json",manifest.ToJson()),("$storage",identity.BindingFingerprint));
        ValidateIntegrity(next);return new CosmicConcreteTypeRegistration(ReadCatalog(),manifest.Fingerprint,true);
    }
    // A canonical business index would otherwise constrain only redacted
    // locators. Refuse that unsupported profile before any schema mutation.
    // Envelope-only native indexes still observe every global identity.
    internal void ValidateCanonicalIndexDomain()
    {
        var payload=new HashSet<string>(new[]{"Name","Description","CustomHolonType","MetaDataJson","PersistentValueJson"},StringComparer.Ordinal);
        var names=new List<string>();
        using(var command=Command("PRAGMA main.index_list('Holon')"))
        using(var reader=command.ExecuteReader())
            while(reader.Read())
            {
                if(reader.GetInt64(4)!=0)throw new NotSupportedException("Concrete storage does not yet admit partial canonical indexes.");
                names.Add(reader.GetString(1));
                if(names.Count>256)throw new SqliteCqlResourceException("Canonical index admission exceeds its metadata work bound.");
            }
        foreach(var name in names)
        {
            using var command=Command("PRAGMA main.index_xinfo("+Q(name)+")");
            using var reader=command.ExecuteReader();
            while(reader.Read())
            {
                if(reader.GetInt64(5)==0)continue; // auxiliary row identifier
                if(reader.IsDBNull(2)||reader.GetInt64(1)<0||payload.Contains(reader.GetString(2)))
                    throw new NotSupportedException("A canonical business/expression index requires concrete-partition index support before enrollment.");
            }
        }
        check();
    }
    private static string Marker(string alias)=>"json_extract("+alias+".MetaDataJson,"+S(RoutePath)+")";
    private static string HasMarker(string alias)=>"EXISTS(SELECT 1 FROM json_each("+alias+".MetaDataJson) AS routeKey WHERE lower(routeKey.key)="+S(CosmicConcreteTypeRoute.MetadataKey)+")";
    private static string Matches(string alias,CosmicConcreteTypeRoute route)
    {
        var marker=Marker(alias);
        return "coalesce(((SELECT count(*) FROM json_each("+alias+".MetaDataJson) AS routeKey WHERE lower(routeKey.key)="+S(CosmicConcreteTypeRoute.MetadataKey)+")=1"
            +" AND json_type("+alias+".MetaDataJson,"+S(RoutePath)+")='object' AND (SELECT count(*) FROM json_each("+marker+"))=5"
            +" AND json_extract("+marker+",'$.format')=1 AND json_type("+marker+",'$.format')='integer'"
            +" AND json_extract("+marker+",'$.manifest')="+S(route.ManifestFingerprint)
            +" AND json_extract("+marker+",'$.partition')="+S(route.PartitionName)
            +" AND json_extract("+marker+",'$.contract')="+S(route.ContractIdentity)
            +" AND json_extract("+marker+",'$.fingerprint')="+S(route.Fingerprint)+"),0)";
    }
    private static string DiscriminatorMatches(string alias,CosmicConcreteTypeManifest manifest,CosmicConcreteTypeRoute route)
    {
        var part=manifest.Partitions.Single(partition=>partition.Name==route.PartitionName);
        return "(SELECT count(*) FROM json_each("+alias+".MetaDataJson) AS d WHERE d.key="+S(manifest.DiscriminatorMetadataKey)+")=1"
            +" AND EXISTS(SELECT 1 FROM json_each("+alias+".MetaDataJson) AS d WHERE d.key="+S(manifest.DiscriminatorMetadataKey)
            +" AND d.type='text' AND d.value="+S(part.DiscriminatorValue)+")";
    }
    internal string HydratedSource(CosmicConcreteTypeCatalog catalog)
    {
        if(catalog.StorageIdentity.BindingFingerprint!=identity.BindingFingerprint)throw new InvalidDataException("Concrete source catalog belongs to another store.");
        var sources=new List<string>{"SELECT h.* FROM main.Holon AS h WHERE NOT ("+HasMarker("h")+")"};
        sources.AddRange(catalog.Routes.Select(route=>"SELECT p.* FROM "+Q(route.PartitionName)+" AS p JOIN main.Holon AS h ON h.Id=p.Id WHERE "+Matches("h",route)));
        var sql="("+string.Join(" UNION ALL ",sources)+")";
        if(sql.Length>1048576)throw new SqliteCqlResourceException("Concrete native source exceeds its translation budget.");
        return sql;
    }
    // One native source owner shadows only the physical canonical table name.
    // Existing scalar/metadata/relationship SQL consumes hydrated rows BEFORE its
    // predicates, ordering and window; no CQL grammar rewrite or managed join.
    internal string WrapSelect(string sql,CosmicConcreteTypeCatalog catalog)
    {
        if(string.IsNullOrWhiteSpace(sql))throw new ArgumentException("A native selected statement is required.");
        var body=sql.TrimStart();var source=HydratedSource(catalog);
        var comment="";
        foreach(var known in new[]{"/* COSMIC projection */","/* COSMIC entity-stage projection */"})
            if(body.StartsWith(known,StringComparison.Ordinal)){comment=known+" ";body=body.Substring(known.Length).TrimStart();break;}
        var cte="\"Holon\" AS NOT MATERIALIZED "+source+", ";
        if(body.StartsWith("WITH RECURSIVE ",StringComparison.OrdinalIgnoreCase))return comment+"WITH RECURSIVE "+cte+body.Substring(15);
        if(body.StartsWith("WITH ",StringComparison.OrdinalIgnoreCase))return comment+"WITH "+cte+body.Substring(5);
        if(body.StartsWith("SELECT ",StringComparison.OrdinalIgnoreCase))return comment+"WITH \"Holon\" AS NOT MATERIALIZED "+source+" "+body;
        throw new NotSupportedException("Concrete hydration wraps only trusted emitted native SELECT/CTE statements.");
    }
    private string EnvelopeEqual(string left,string right)
    {
        var payload=new HashSet<string>(new[]{"Name","Description","CustomHolonType","MetaDataJson","PersistentValueJson"},StringComparer.Ordinal);
        return string.Join(" AND ",Columns("Holon").Where(column=>!payload.Contains(column.Name)).Select(column=>left+"."+Q(column.Name)+" IS "+right+"."+Q(column.Name)));
    }
    internal void ValidateIntegrity(CosmicConcreteTypeCatalog catalog,IReadOnlyCollection<Guid> sourceIds=null)
    {
        if(sourceIds!=null&&(sourceIds.Count==0||sourceIds.Count>10000||sourceIds.Any(id=>id==Guid.Empty)||sourceIds.Distinct().Count()!=sourceIds.Count))
            throw new ArgumentException("A point integrity domain requires bounded distinct concrete identities.");
        var domain=sourceIds==null?"":" AND Id IN ("+string.Join(",",sourceIds.Select(id=>S(id.ToString("D"))))+")";
        var valid=catalog.Routes.Count==0?"0":string.Join(" OR ",catalog.Routes.Select(route=>"("+Matches("h",route)+")"));
        var rootBad="SELECT count(*) FROM (SELECT h.* FROM Holon AS h WHERE "+HasMarker("h")+domain+" LIMIT 10001) AS h WHERE NOT ("+valid+")"
            +" OR (SELECT count(*) FROM json_each(h.MetaDataJson))<>1 OR h.Name IS NOT NULL OR h.Description IS NOT NULL OR h.CustomHolonType IS NOT NULL OR h.PersistentValueJson<>'{}'";
        if(Convert.ToInt64(Scalar(rootBad),CultureInfo.InvariantCulture)!=0)throw new InvalidDataException("A concrete locator is unknown, malformed or duplicates business data.");
        long records=0,bytes=0;
        foreach(var route in catalog.Routes)
        {
            var manifest=catalog.Manifests.Single(item=>item.Fingerprint==route.ManifestFingerprint);
            var match=Matches("h",route);var part=Q(route.PartitionName);
            var bounded="(SELECT * FROM "+part+(sourceIds==null?"":" WHERE 1=1"+domain)+" LIMIT 10001)";
            var count=Convert.ToInt64(Scalar("SELECT count(*) FROM "+bounded),CultureInfo.InvariantCulture);
            records=checked(records+count);if(count>10000||records>10000)throw new SqliteCqlResourceException("Concrete integrity proof exceeds its10000-record work bound.");
            if(Convert.ToInt64(Scalar("SELECT count(*) FROM "+bounded+" AS p LEFT JOIN Holon AS h ON h.Id=p.Id WHERE h.Id IS NULL OR NOT ("+match+") OR NOT ("+Matches("p",route)+") OR NOT ("+DiscriminatorMatches("p",manifest,route)+") OR NOT ("+EnvelopeEqual("h","p")+")"),CultureInfo.InvariantCulture)!=0)
                throw new InvalidDataException("Concrete native payload/locator identity, parent, permission or revision differs.");
            if(Convert.ToInt64(Scalar("SELECT count(*) FROM (SELECT h.Id FROM Holon AS h WHERE "+match+domain+" LIMIT 10001) AS h LEFT JOIN "+part+" AS p ON p.Id=h.Id WHERE p.Id IS NULL"),CultureInfo.InvariantCulture)!=0)
                throw new InvalidDataException("A concrete locator has no physical full payload.");
            bytes=checked(bytes+Convert.ToInt64(Scalar("SELECT coalesce(sum(length(CAST(MetaDataJson AS BLOB))+length(CAST(PersistentValueJson AS BLOB))+length(CAST(coalesce(Name,'') AS BLOB))+length(CAST(coalesce(Description,'') AS BLOB))+length(CAST(ProviderKeysJson AS BLOB))),0) FROM "+bounded),CultureInfo.InvariantCulture));
            if(bytes>67108864)throw new SqliteCqlResourceException("Concrete integrity proof exceeds its64MiB payload bound.");
        }
        check();
    }
    // Caller has written the complete authorized graph row under this same write
    // reservation. Copy native columns without CLR conversion, then redact only
    // the canonical locator. No full business payload remains there at commit.
    internal string PointSelect(CosmicConcreteTypeCatalog catalog,CosmicConcreteTypeRoute requested)
    {
        var route=catalog.Resolve(requested);
        return "SELECT p.* FROM "+Q(route.PartitionName)+" AS p JOIN main.Holon AS h ON h.Id=p.Id WHERE h.Id={0}";
    }
    internal void MoveWrittenPayload(CosmicConcreteTypeCatalog catalog,Guid id,CosmicConcreteTypeRoute capturedRoute)
    {
        var route=catalog.Resolve(capturedRoute);var columns=Columns("Holon");
        var names=string.Join(",",columns.Select(column=>Q(column.Name)));
        var assignments=string.Join(",",columns.Where(column=>column.Name!="Id").Select(column=>Q(column.Name)+"=excluded."+Q(column.Name)));
        var copied=Execute("INSERT INTO "+Q(route.PartitionName)+"("+names+") SELECT "+string.Join(",",columns.Select(column=>"h."+Q(column.Name)))
            +" FROM Holon AS h WHERE h.Id=$id AND "+Matches("h",route)+" ON CONFLICT(Id) DO UPDATE SET "+assignments,("$id",id.ToString("D")));
        if(copied!=1)throw new InvalidDataException("The full written row does not carry its captured enrolled concrete route.");
        var marker=new JObject{{CosmicConcreteTypeRoute.MetadataKey,route.ToMetadataValue()}}.ToString(Formatting.None);
        if(Execute("UPDATE Holon SET Name=NULL,Description=NULL,CustomHolonType=NULL,MetaDataJson=$route,PersistentValueJson='{}' WHERE Id=$id",
            ("$route",marker),("$id",id.ToString("D")))!=1)throw new InvalidDataException("The concrete global identity locator was not replaced.");
    }
    internal void DeletePayload(CosmicConcreteTypeCatalog catalog,Guid id,CosmicConcreteTypeRoute capturedRoute)
    {
        var route=catalog.Resolve(capturedRoute);
        if(Execute("DELETE FROM "+Q(route.PartitionName)+" WHERE Id=$id",("$id",id.ToString("D")))!=1)
            throw new InvalidDataException("The selected concrete payload was absent during its atomic hard delete.");
    }
}
