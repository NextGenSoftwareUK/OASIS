using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Neo4j.Driver;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.Neo4jOASIS;

public partial class Neo4jOASIS
{
    private async Task<OASISResult<IHolon>> DeleteHolonRecordAsync(string field,string value)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var token = deadline.Token;
        var gate = false;
        try
        {
            if(field!="Id" && field!="ProviderKey")throw new ArgumentException("Unknown holon deletion selector.");
            if(string.IsNullOrWhiteSpace(value)||field=="Id"&&(!Guid.TryParse(value,out var id)||id==Guid.Empty))
                throw new ArgumentException("A nonempty holon deletion identity is required.");
            await _lifecycleGate.WaitAsync(token).ConfigureAwait(false);
            gate = true;
            var endpoint = _storageDriverEndpoint;
            return await ExecuteOwnedNeoMutationAsync<IHolon>(async transaction=>
            {
                var found = await (await transaction.RunAsync(
                    "MATCH (h:Holon {" + field + ":$value}) WITH collect(h) AS candidates "
                    + "UNWIND candidates AS h SET h.__oasisHolonLock=true REMOVE h.__oasisHolonLock "
                    + "WITH h WHERE h." + field + "=$value RETURN h", new { value }).ConfigureAwait(false))
                    .ToListAsync().ConfigureAwait(false);
                if(found.Count==0)return(new OASISResult<IHolon>{IsError=true,ErrorCount=1,ErrorCode=OASISResultErrorCodes.RecordNotFound,Message="Holon not found in Neo4j."},false);
                if(found.Count!=1)throw new StorageLifecycleConflictException("Neo4j holon deletion selector is not unique.");

                var node = found[0]["h"].As<Neo4j.Driver.INode>();
                var routed = IsConcreteLocator(node);
                Holon snapshot;
                if (routed)
                {
                    var source = await CaptureConcreteReadOwnerAsync(transaction, endpoint,
                        Array.Empty<CosmicConcreteTypeManifest>(), token.ThrowIfCancellationRequested, token).ConfigureAwait(false);
                    snapshot = await ReadConcreteLocatorAsync(transaction, source, node, token).ConfigureAwait(false);
                    var route = CosmicConcreteTypeRoute.ReadFrom(snapshot);
                    if (route.IsError || route.Result == null)
                        throw new InvalidDataException("The locked concrete payload has no valid route.", route.Exception);
                    var capture = new CosmicConcreteTypeWriteCapture(source.Catalog,
                        new Dictionary<Guid, CosmicConcreteTypeRoute> { [snapshot.Id] = source.Catalog.Resolve(route.Result) });
                    var mutation = new NeoConcreteMutation(transaction, source.Storage, capture);
                    await mutation.ApplyAsync(transaction, new[] { snapshot.Id }, hardDelete: true).ConfigureAwait(false);
                    token.ThrowIfCancellationRequested();
                }
                else
                {
                    snapshot = ReadHolonNode(node);
                }

                var query = "MATCH (h:Holon {Id:$id}) WHERE h." + field + "=$value "
                    + "DETACH DELETE h RETURN 1 AS affected";
                var changed = await (await transaction.RunAsync(query, new { id = snapshot.Id.ToString("D"), value })
                    .ConfigureAwait(false)).ToListAsync().ConfigureAwait(false);
                if(changed.Count==0)throw new StorageLifecycleConflictException("Neo4j holon changed before deletion.");
                if(changed.Count!=1||changed[0]["affected"].As<int>()!=1)throw new InvalidDataException("Neo4j holon deletion acknowledgement is invalid.");
                await(await transaction.RunAsync("MATCH (v:OasisRecordVersion {Kind:'Holon',RecordId:$id}) DETACH DELETE v",new{id=snapshot.Id.ToString()}).ConfigureAwait(false)).ConsumeAsync().ConfigureAwait(false);
                await NeoDestinationBindings.UnfillUnqueuedAsync(transaction).ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                return(new OASISResult<IHolon>{Result=snapshot,IsSaved=true,IsDeleted=true,DeletedCount=1,HasAnyHolonsChanged=true},true);
            }).ConfigureAwait(false);
        }
        catch(Exception cause){return NeoMutationAdmissionFailure<IHolon>(cause);}
        finally { if (gate) _lifecycleGate.Release(); }
    }
}
