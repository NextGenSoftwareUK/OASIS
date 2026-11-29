using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS.Persistence.Repositories;

namespace NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS;
public partial class SQLLiteDBOASIS
{
    // External files may be uploaded copies: their original physical binding
    // cannot grant any authority here. Pure manifest parsing is used only to
    // EXCLUDE declared owned storage from raw-source admission, never to allow
    // a Holon read/write, adopt a partition or reconstruct an OASIS identity.
    private static async Task<HashSet<string>> ConcreteOwnedNativeSourcesAsync(SqliteConnection connection,
        SqliteTransaction transaction,CancellationToken token)
    {
        var owned=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using var budget=new SqliteCqlReadBudget(connection,token,deadline:NativeImportOptions.ReadTimeout);
        using(var exists=connection.CreateCommand())
        {
            exists.Transaction=transaction;
            exists.CommandText="SELECT count(*) FROM sqlite_master WHERE type='table' AND name='CosmicConcreteTypeCatalog' COLLATE NOCASE";
            if(Convert.ToInt64(await exists.ExecuteScalarAsync(token).ConfigureAwait(false))==0)return owned;
        }
        owned.Add("CosmicConcreteTypeCatalog");owned.Add("Holon");
        using var command=connection.CreateCommand();command.Transaction=transaction;
        command.CommandText="SELECT Root,ManifestFingerprint,ManifestJson,StorageBinding FROM CosmicConcreteTypeCatalog ORDER BY Root LIMIT 65";
        using var reader=await command.ExecuteReaderAsync(token).ConfigureAwait(false);
        var roots=new HashSet<string>(StringComparer.Ordinal);var count=0;long bytes=0;
        while(await reader.ReadAsync(token).ConfigureAwait(false))
        {
            budget.Check();
            if(++count>CosmicConcreteTypeCatalog.MaximumManifests||reader.IsDBNull(0)||reader.IsDBNull(1)||reader.IsDBNull(2)||reader.IsDBNull(3))
                throw new InvalidOperationException("External concrete ownership metadata is invalid.");
            var json=reader.GetString(2);bytes+=System.Text.Encoding.UTF8.GetByteCount(json);
            if(bytes>8388608)throw new InvalidOperationException("External concrete ownership metadata exceeds its bound.");
            var parsed=CosmicConcreteTypeManifest.Parse(json);
            if(parsed.IsError||parsed.Result==null||parsed.Result.ToJson()!=json||parsed.Result.RootContractIdentity!=reader.GetString(0)
                ||parsed.Result.Fingerprint!=reader.GetString(1)||!roots.Add(parsed.Result.RootContractIdentity)
                ||reader.GetString(3).Length!=64||reader.GetString(3).Any(character=>!Uri.IsHexDigit(character)))
                throw new InvalidOperationException("External concrete ownership metadata is not canonical.");
            foreach(var partition in parsed.Result.Partitions)
                if(!owned.Add(partition.Name))throw new InvalidOperationException("External concrete ownership metadata repeats a physical source.");
            if(owned.Count>CosmicConcreteTypeCatalog.MaximumPartitions+2)
                throw new InvalidOperationException("External concrete ownership metadata exceeds its partition bound.");
        }
        budget.Check();return owned;
    }
    private static async Task RequireExternalNativeSourceAsync(NativeLease lease,string source,CancellationToken token)
    {
        var owned=await ConcreteOwnedNativeSourcesAsync(lease.Connection,lease.Transaction,token).ConfigureAwait(false);
        if(owned.Contains(source))throw new InvalidOperationException("Managed OASIS concrete storage is not an external application source; use authorized Holon read/export.");
    }
}
