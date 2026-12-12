using System;
using System.IO;
using System.Linq;
using System.Threading;
using Microsoft.Data.Sqlite;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS.Persistence.Repositories;
public partial class HolonRepository
{
    // The caller owns this already-open read-only connection and transaction.
    // No current business snapshot is read to establish historical ACK truth.
    private CosmicConcreteTypeWriteCapture ReadConcreteReplicaTargetCapture(SqliteConnection connection,
        SqliteTransaction transaction,CommittedHolonReplicaRequest original,CosmicStorageIdentity actual,Action check)
    {
        if(original.SourceConcreteTypes==null)return null;
        if(actual==null)throw new InvalidDataException("Tagged receipt recovery requires its actual reviewed target identity.");
        CommittedHolonReplicaPlan.ValidateNativeDestination(original,actual);
        check();
        var storage=new SqliteConcreteTypeStorage(connection,transaction,actual,check);
        var catalog=storage.ReadCatalog();
        var graph=HolonGraphWritePlan.Create(original.Roots,original.SaveChildren,original.Recursive,original.MaxChildDepth,0,
            row=>Context.DataContext.ValidateDeletionUtc(row.DeletedDate));
        var captured=original.SourceConcreteTypes.CaptureReceiver(catalog,graph.Nodes.Select(node=>node.Snapshot));
        if(captured.IsError||!captured.IsLoaded||captured.Result==null)
            throw new InvalidDataException("The historical delivery has no admitted actual target capture.",captured.Exception);
        check();return captured.Result;
    }
}
