using System;
using System.Collections.Generic;
using System.Linq;
using MongoDB.Bson;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;

namespace NextGenSoftware.OASIS.API.Providers.MongoDBOASIS;

internal sealed partial class MongoCqlTranslator
{
    // Protected native source; representative provider qualification owns enrollment evidence.
    private List<BsonDocument> CompileTypeFragmentSource<T>(CosmicQuery<T> query) where T:IHolon
    {
        if(query.GraphOptions!=null||query.IndexedSource!=null||query.Model.HasQueryFilters
            ||query.Predicates.Any(predicate=>!IsRootLocal(predicate)))
            throw new NotSupportedException("Type fragments do not yet admit graph, indexed, relationship or application/tenant-filter composition.");
        if(query.ReadAccess==null)
            throw new NotSupportedException("Type fragments require a captured owner/public read policy.");
        var ownerPolicy=CosmicQueryReadAccess.OwnerOrPublic(query.ReadAccess.ActorId);
        if(ownerPolicy.IsError||!query.ReadAccess.SamePolicy(ownerPolicy.Result))
            throw new NotSupportedException("Type fragments do not yet admit catalogue, shared or inherited read policies.");
        var secured=CosmicQuery<Core.Holons.Holon>.Create().WithReadAccess(query.ReadAccess);
        if(secured.IsError)throw new NotSupportedException(secured.Message);
        var visibility=Translate(secured.Result.Predicates.Single(),0);
        if(!query.Model.TryGetDiscriminator(typeof(T),out var discriminatorKey,out _))
            throw new NotSupportedException("A fragment source requires an explicitly declared hierarchy contract.");
        var values=query.Model.EntityTypes.Where(type=>typeof(T).IsAssignableFrom(type))
            .Select(type=>query.Model.TryGetDiscriminator(type,out var key,out var value)&&key==discriminatorKey?value:null)
            .Where(value=>value!=null).Distinct(StringComparer.Ordinal).Select(value=>(BsonValue)new BsonString(value)).ToArray();
        if(values.Length==0)throw new NotSupportedException("A fragment source requires declared discriminator values.");
        var eligible=Op("$and",visibility,Metadata(new[]{discriminatorKey},value=>Op("$in",value,Literal(new BsonArray(values))),"cqltypekind"));
        var contracts=query.Model.EntityTypes.Where(type=>typeof(T).IsAssignableFrom(type)).ToArray();
        var parts=contracts.SelectMany(type=>query.Model.TypeFragments(type)).Distinct().ToArray();
        if(parts.Length>CosmicSplitPart.MaximumParts)throw new MongoCqlLimitException();
        const int maximumFragmentWork=10000;
        var maximumRoots=maximumFragmentWork/Math.Max(1,parts.Length);
        var pipeline=new List<BsonDocument>{
            new("$match",new BsonDocument("$expr",eligible)),
            // The extra root makes an exceeded whole-source budget observable
            // before any business filter or empty/page window can hide it.
            new("$limit",maximumRoots+1),
            new("$set",new BsonDocument{{"__cosmicTypeFragments",new BsonDocument()},
                {"__cosmicTypeFragmentError",Literal(0)},{"__cosmicTypeFragmentBytes",new BsonDocument("$bsonSize","$$ROOT")}})};
        for(var index=0;index<parts.Length;index++)
        {
            var part=parts[index];
            if(part.TypeIdentityKey==null)throw new NotSupportedException("Type-fragment source requires its frozen native identity key.");
            var requiredValues=contracts.Where(type=>query.Model.TypeFragments(type).Contains(part))
                .Select(type=>{query.Model.TryGetDiscriminator(type,out _,out var value);return (BsonValue)new BsonString(value);}).ToArray();
            var required=Metadata(new[]{discriminatorKey},value=>Op("$in",value,Literal(new BsonArray(requiredValues))),"cqltyperequired"+index);
            var alias="__cosmicTypeFragmentCandidates"+index;
            var candidates=new BsonArray{
                new BsonDocument("$match",new BsonDocument("$expr",Op("$and",
                    Op("$ne","$$fragmentId",Literal(BsonNull.Value)),
                    Op("$eq",new BsonDocument("$toLower","$HolonId"),"$$fragmentId")))),
                new BsonDocument("$limit",2),
                new BsonDocument("$set",new BsonDocument("__cosmicTypeFragmentValid",Op("$and",visibility,
                    Op("$eq","$IsActive",Literal(true)),Op("$eq","$Name",Literal(part.Name)),
                    Op("$eq",new BsonDocument("$toLower","$ParentHolonId"),"$$rootId"))))};
            pipeline.Add(new("$lookup",new BsonDocument{{"from","Holon"},
                {"let",new BsonDocument{{"fragmentId",Choose(required,TypeFragmentId("$HolonId",part.TypeIdentityKey),Literal(BsonNull.Value))},
                    {"rootId",new BsonDocument("$toLower","$HolonId")}}},
                {"pipeline",candidates},{"as",alias}}));
            var first=Op("$arrayElemAt","$"+alias,Literal(0));
            var valid=Choose(required,Choose(Op("$eq",new BsonDocument("$size","$"+alias),Literal(1)),
                SingleLet("cqltypepart",first,Op("$eq","$$cqltypepart.__cosmicTypeFragmentValid",Literal(true))),Literal(false)),Literal(true));
            pipeline.Add(new("$set",new BsonDocument{
                {"__cosmicTypeFragmentError",Choose(valid,"$__cosmicTypeFragmentError",Literal(1))},
                {"__cosmicTypeFragments."+part.Name,Choose(Op("$and",required,valid),first,Literal(BsonNull.Value))},
                {"__cosmicTypeFragmentBytes",Op("$add","$__cosmicTypeFragmentBytes",
                    Choose(Op("$and",required,valid),new BsonDocument("$bsonSize",first),Literal(0)))}}));
            pipeline.Add(new("$unset",alias));
        }
        pipeline.Add(new("$set",new BsonDocument("__cosmicTypeFragmentError",
            Choose(Op("$ne","$__cosmicTypeFragmentError",Literal(0)),"$__cosmicTypeFragmentError",
                Choose(Op("$gt","$__cosmicTypeFragmentBytes",Literal(16L*1024*1024)),Literal(2),Literal(0))))));
        var wholeWindow=new BsonDocument("documents",new BsonArray{"unbounded","unbounded"});
        pipeline.Add(new("$setWindowFields",new BsonDocument("output",new BsonDocument{
            {"__cosmicTypeFragmentRootCount",new BsonDocument{{"$count",new BsonDocument()},{"window",wholeWindow}}},
            {"__cosmicTypeFragmentTotalBytes",new BsonDocument{{"$sum","$__cosmicTypeFragmentBytes"},{"window",wholeWindow}}}})));
        pipeline.Add(new("$set",new BsonDocument("__cosmicTypeFragmentError",
            Choose(Op("$ne","$__cosmicTypeFragmentError",Literal(0)),"$__cosmicTypeFragmentError",
                Choose(Op("$or",Op("$gt","$__cosmicTypeFragmentRootCount",Literal(maximumRoots)),
                    Op("$gt","$__cosmicTypeFragmentTotalBytes",Literal(64L*1024*1024))),Literal(2),Literal(0))))));
        var business=CompileRootPredicates(query,new BsonArray())["$expr"];
        // $cond avoids evaluating a business expression on an invalid fragment.
        pipeline.Add(new("$match",new BsonDocument("$expr",Choose(
            Op("$ne","$__cosmicTypeFragmentError",Literal(0)),Literal(true),business))));
        pipeline.Add(new("$replaceRoot",new BsonDocument("newRoot",new BsonDocument{
            {"row","$$ROOT"},{"error","$__cosmicTypeFragmentError"}})));
        return pipeline;
    }
}
