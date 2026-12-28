using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using NextGenSoftware.OASIS.API.Core.Configuration;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS.Persistence.Context;
using NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS.Persistence.Repositories;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS;

public partial class SQLLiteDBOASIS : IHolonReplicaRecordListing, IHolonReplicaRefillTarget
{
    // A background worker must not share the context that requests use: a context serves one operation at a time.
    public IHolonReplicaRefillSession OpenRefillSession()
        =>new RefillSession(new DataContext(_ownConnectionString),()=>IsVersionControlEnabled);

    private sealed class RefillSession(DataContext context,Func<bool> versionControlEnabled) : IHolonReplicaRefillSession
    {
        private readonly HolonRepository _holons=new(context,versionControlEnabled);
        public Task<OASISResult<IHolon>> LoadHolonAsync(Guid id)=>_holons.LoadHolonAsync(id,loadChildren:false);
        public Task<OASISResult<IEnumerable<IHolon>>> InitializeAsync(CommittedHolonReplicaRequest request,
            CosmicStorageIdentity expectedStorage,CancellationToken cancellationToken=default)
        {
            ArgumentNullException.ThrowIfNull(expectedStorage);
            return Task.FromResult(_holons.InitializeCommittedHolonReplica(request,cancellationToken,expectedStorage));
        }
        public Task<OASISResult<IEnumerable<IHolon>>> RefreshAsync(CommittedHolonReplicaRequest request,
            CosmicStorageIdentity expectedStorage,Guid replacesVersionId,CancellationToken cancellationToken=default)
            =>Task.FromResult(_holons.RefreshCommittedHolonReplica(request,expectedStorage,replacesVersionId,cancellationToken));
        public void Dispose()=>context.Dispose();
    }

    // Its own read-only connection: a background worker must not share the context that requests use.
    public async Task<IReadOnlyList<Guid>> ReadHolonIdsAfterAsync(Guid after,int take,CancellationToken cancellationToken=default)
    {
        var settings=new SqliteConnectionStringBuilder(_ownConnectionString) { Mode=SqliteOpenMode.ReadOnly, Pooling=false };
        using var connection=new SqliteConnection(settings.ToString());
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        using var command=connection.CreateCommand();
        command.CommandText="SELECT Id FROM Holon WHERE Id>$after ORDER BY Id LIMIT $take";
        command.Parameters.AddWithValue("$after",after==Guid.Empty ? string.Empty : after.ToString());
        command.Parameters.AddWithValue("$take",take);
        var ids=new List<Guid>();
        using var reader=await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while(await reader.ReadAsync(cancellationToken).ConfigureAwait(false))ids.Add(Guid.Parse(reader.GetString(0)));
        return ids;
    }
}
