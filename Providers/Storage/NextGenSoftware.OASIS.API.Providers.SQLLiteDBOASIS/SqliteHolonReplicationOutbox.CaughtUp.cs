using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Configuration;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS;

public sealed partial class SqliteHolonReplicationOutbox : IHolonReplicationUnfinishedRecords
{
    private const string CreateCaughtUpTable = "CREATE TABLE IF NOT EXISTS CosmicReplicaCaughtUp (SourceAuthority TEXT PRIMARY KEY NOT NULL, SourceBinding TEXT NOT NULL, TargetBinding TEXT NOT NULL, ConfirmedAtUtcTicks INTEGER NOT NULL, IsComplete INTEGER NOT NULL, Records TEXT NOT NULL)";

    public Task<OASISResult<HolonReplicationUnfinished>> ReadUnfinishedRecordsAsync(CosmicStorageIdentity target,
        int maximumObligations,CancellationToken cancellationToken=default)
        =>Execute(()=>
        {
            ArgumentNullException.ThrowIfNull(target);
            if(maximumObligations<1)throw new ArgumentOutOfRangeException(nameof(maximumObligations));
            using var connection=Open();using var transaction=connection.BeginTransaction(deferred:true);
            ValidateSource(connection,transaction);
            using var command=connection.CreateCommand();command.Transaction=transaction;
            var prefix="hyperdrive-target-v2:"+target.Authority+":";
            command.CommandText="SELECT OperationId,TargetId,SourceId,SourceAuthority,ActorId,PayloadJson,PayloadDigest FROM CosmicHolonOutbox "
                +"WHERE DeliveryState<>'Completed' AND (TargetId=$unbound OR substr(TargetId,1,length($prefix))=$prefix COLLATE BINARY) ORDER BY Sequence";
            command.Parameters.AddWithValue("$unbound",HolonReplicationRoutes.TargetId(target.Authority));
            command.Parameters.AddWithValue("$prefix",prefix);
            var records=new HashSet<Guid>();var complete=true;var mine=0;
            // Obligations for other hosts' files are passed over without using up the limit.
            var others=new HashSet<string>(StringComparer.Ordinal);
            using var rows=command.ExecuteReader();
            while(rows.Read())
            {
                var targetId=rows.GetString(1);
                if(others.Contains(targetId))continue;
                try
                {
                    var route=ValidateFrozenPayload(rows.GetString(5),rows.GetString(6),Guid.ParseExact(rows.GetString(0),"D"),
                        rows.GetString(2),rows.GetString(3),rows.GetString(4),targetId);
                    if(route==null){complete=false;break;}
                    if(route.TargetStorage.BindingFingerprint!=target.BindingFingerprint){others.Add(targetId);continue;}
                    if(++mine>maximumObligations){complete=false;break;}
                    records.UnionWith(HolonDeliveryOrdering.Records(rows.GetString(5),targetId));
                }
                catch(InvalidDataException){complete=false;break;}
            }
            // A change received from another store is not passed on yet, so that replica may not have it.
            if(complete)
            {
                using var probe=connection.CreateCommand();probe.Transaction=transaction;
                probe.CommandText="SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='CosmicReplicaHead'";
                if(Convert.ToInt64(probe.ExecuteScalar())!=0)
                {
                    probe.CommandText="SELECT HolonId FROM CosmicReplicaHead WHERE SourceId<>$from LIMIT $limit";
                    probe.Parameters.AddWithValue("$from",HolonReplicationRouteBinding.NativeSourceId(target));
                    probe.Parameters.AddWithValue("$limit",(long)maximumObligations+1);
                    using var received=probe.ExecuteReader();var count=0;
                    while(received.Read())
                    {
                        if(++count>maximumObligations){complete=false;break;}
                        records.Add(Guid.Parse(received.GetString(0)));
                    }
                }
            }
            return new OASISResult<HolonReplicationUnfinished>(new HolonReplicationUnfinished(records,complete));
        },cancellationToken);

    /// <summary>This instance must be bound to the replica store: the binding check shares the write's transaction.</summary>
    internal Task<OASISResult<bool>> ConfirmCaughtUpAsync(HolonReplicationRouteBinding route,DateTime confirmedAtUtc,
        HolonReplicationUnfinished unfinished,CancellationToken cancellationToken)
        =>Execute(()=>
        {
            ArgumentNullException.ThrowIfNull(unfinished);
            if(_expectedSource==null || route.TargetStorage.BindingFingerprint!=_expectedSource.BindingFingerprint)
                throw new ArgumentException("This store is not the route's target.",nameof(route));
            if(confirmedAtUtc.Kind!=DateTimeKind.Utc)
                throw new ArgumentException("A UTC confirmation time is required.",nameof(confirmedAtUtc));
            using var connection=Open();using var transaction=connection.BeginTransaction(deferred:false);
            ValidateSource(connection,transaction);
            using var command=connection.CreateCommand();command.Transaction=transaction;
            command.CommandText=CreateCaughtUpTable+"; INSERT INTO CosmicReplicaCaughtUp(SourceAuthority,SourceBinding,TargetBinding,ConfirmedAtUtcTicks,IsComplete,Records) "
                +"VALUES($authority,$source,$target,$at,$complete,$records) ON CONFLICT(SourceAuthority) DO UPDATE SET SourceBinding=excluded.SourceBinding,"
                +"TargetBinding=excluded.TargetBinding,ConfirmedAtUtcTicks=excluded.ConfirmedAtUtcTicks,IsComplete=excluded.IsComplete,"
                +"Records=excluded.Records WHERE excluded.ConfirmedAtUtcTicks>=CosmicReplicaCaughtUp.ConfirmedAtUtcTicks";
            command.Parameters.AddWithValue("$complete",unfinished.IsComplete ? 1 : 0);
            command.Parameters.AddWithValue("$records",string.Join(",",unfinished.Records.Select(id=>id.ToString("D"))));
            command.Parameters.AddWithValue("$authority",route.SourceStorage.Authority.ToString());
            command.Parameters.AddWithValue("$source",route.SourceStorage.BindingFingerprint);
            command.Parameters.AddWithValue("$target",route.TargetStorage.BindingFingerprint);
            command.Parameters.AddWithValue("$at",confirmedAtUtc.Ticks);
            command.ExecuteNonQuery();
            cancellationToken.ThrowIfCancellationRequested();transaction.Commit();
            return new OASISResult<bool>(true);
        },cancellationToken);

    internal Task<OASISResult<HolonReplicaCaughtUpMark>> ReadCaughtUpMarkAsync(ProviderType sourceAuthority,
        CancellationToken cancellationToken)
        =>Execute(()=>
        {
            using var connection=Open();using var command=connection.CreateCommand();
            command.CommandText="SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='CosmicReplicaCaughtUp'";
            if(Convert.ToInt64(command.ExecuteScalar())!=0)
            {
                command.CommandText="SELECT SourceBinding,TargetBinding,ConfirmedAtUtcTicks,IsComplete,Records FROM CosmicReplicaCaughtUp WHERE SourceAuthority=$authority";
                command.Parameters.AddWithValue("$authority",sourceAuthority.ToString());
                using var reader=command.ExecuteReader();
                if(reader.Read())
                    return new OASISResult<HolonReplicaCaughtUpMark>(new HolonReplicaCaughtUpMark(sourceAuthority,reader.GetString(0),
                        reader.GetString(1),new DateTime(reader.GetInt64(2),DateTimeKind.Utc),new HolonReplicationUnfinished(
                            reader.GetString(4).Split(',',StringSplitOptions.RemoveEmptyEntries).Select(Guid.Parse),reader.GetInt64(3)==1)));
            }
            return new OASISResult<HolonReplicaCaughtUpMark>{Message="This store has no caught-up mark for that source."};
        },cancellationToken);
}
