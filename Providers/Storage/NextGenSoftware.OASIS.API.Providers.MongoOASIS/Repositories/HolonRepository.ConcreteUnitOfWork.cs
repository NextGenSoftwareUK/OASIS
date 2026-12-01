using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MongoDB.Bson;
using MongoDB.Driver;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;

namespace NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.Repositories;

public partial class HolonRepository
{
    internal sealed class ConcreteUnitOfWorkInput
    {
        internal readonly ConditionalHolonUnitOfWorkRequest Request;
        internal readonly IReadOnlyDictionary<Guid,ConcreteConditionalInput> Parts;
        internal ConcreteUnitOfWorkInput(ConditionalHolonUnitOfWorkRequest request,IDictionary<Guid,ConcreteConditionalInput> parts)
        {Request=request;Parts=new System.Collections.ObjectModel.ReadOnlyDictionary<Guid,ConcreteConditionalInput>(new Dictionary<Guid,ConcreteConditionalInput>(parts));}
    }
    internal static ConcreteUnitOfWorkInput CaptureConcreteUnitOfWorkInput(ConditionalHolonUnitOfWorkRequest request)
    {
        if(request==null)throw new ArgumentNullException(nameof(request));
        var (save,delete)=request.CreatePartRequests();var parts=new Dictionary<Guid,ConcreteConditionalInput>();
        foreach(var part in new[]{save,delete}.Where(part=>part!=null))parts.Add(part.Write.OperationId,CaptureConcreteConditionalInput(part));
        var records=parts.Values.SelectMany(part=>part.Request.Roots).ToDictionary(row=>row.Id);
        var frozen=new ConditionalHolonUnitOfWorkRequest(request.Write,request.Entries.Select(entry=>
            new ConditionalHolonUnitOfWorkEntry(records[entry.Holon.Id],entry.Operation)),request.SubmittedRelationships,request.UniqueKeys);
        return new ConcreteUnitOfWorkInput(frozen,parts);
    }
    internal sealed class ConcreteUnitOfWorkObservation
    {
        internal readonly ConditionalHolonUnitOfWorkRequest Request;
        internal readonly IReadOnlyDictionary<Guid,ConcreteWriteObservation> Parts;
        internal ConcreteUnitOfWorkObservation(ConditionalHolonUnitOfWorkRequest request,IDictionary<Guid,ConcreteWriteObservation> parts)
        {Request=request;Parts=new System.Collections.ObjectModel.ReadOnlyDictionary<Guid,ConcreteWriteObservation>(new Dictionary<Guid,ConcreteWriteObservation>(parts));}
    }

    internal async Task<ConcreteUnitOfWorkObservation> ObserveConcreteUnitOfWorkAsync(ConcreteUnitOfWorkInput input,
        IClientSessionHandle session,bool parentReceiptExists,Func<AggregateOptions> options,CancellationToken token)
    {
        if(input==null)throw new ArgumentNullException(nameof(input));
        var request=input.Request;
        var parts=new Dictionary<Guid,ConcreteWriteObservation>();
        foreach(var part in input.Parts.Values)
        {
            var observation=await ObserveConcreteConditionalAsync(part,session,options,token).ConfigureAwait(false);
            // Native parent and both part receipts commit atomically. A lone part
            // is another/corrupt operation, never permission to repair the parent.
            if(!parentReceiptExists&&observation.IsReplay)
                throw new InvalidDataException("A unit-of-work part receipt exists without its atomic parent acknowledgement.");
            parts.Add(part.Request.Write.OperationId,observation);
        }
        var routes=new Dictionary<Guid,CosmicConcreteTypeRoute>();CosmicConcreteTypeCatalog catalog=null;
        foreach(var part in parts.Values.Where(part=>part.Capture!=null))
        {
            catalog??=part.Source.Catalog;
            if(catalog.StorageIdentity.BindingFingerprint!=part.Source.Catalog.StorageIdentity.BindingFingerprint)
                throw new InvalidDataException("Unit-of-work halves do not belong to one physical native store.");
            foreach(var pair in part.Capture.Routes)routes.Add(pair.Key,catalog.Resolve(pair.Value));
        }
        if(routes.Count==0)
        {
            if(request.Write.ConcreteTypes!=null)throw new InvalidDataException("A unit-of-work concrete capture disappeared.");
            return new ConcreteUnitOfWorkObservation(request,parts);
        }
        var capture=new CosmicConcreteTypeWriteCapture(catalog,routes);
        if(request.Write.ConcreteTypes!=null&&request.Write.ConcreteTypes.Fingerprint!=capture.Fingerprint)
            throw new InvalidDataException("The native unit-of-work capture differs from its original selected route intent.");
        var normalized=parts.Values.SelectMany(part=>part.Request.Roots).ToDictionary(row=>row.Id);
        var entries=request.Entries.Select(entry=>new ConditionalHolonUnitOfWorkEntry(normalized[entry.Holon.Id],entry.Operation)).ToArray();
        var write=new ConditionalHolonWrite(request.Write.OperationId,request.Write.ActorId,request.Write.Authority,
            request.Write.Conditions,request.Write.ReplicationEnrollment,capture);
        return new ConcreteUnitOfWorkObservation(new ConditionalHolonUnitOfWorkRequest(write,entries,request.SubmittedRelationships,request.UniqueKeys),parts);
    }
}
