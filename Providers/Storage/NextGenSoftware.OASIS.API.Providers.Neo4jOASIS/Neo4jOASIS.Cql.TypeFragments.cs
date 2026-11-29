using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;

namespace NextGenSoftware.OASIS.API.Providers.Neo4jOASIS;

public partial class Neo4jOASIS
{
    // Integrity and bounded source proof share the same native transaction and source recipe.
    private static NeoCqlSource CompileTypeFragmentCqlSource<T>(CosmicQuery<T> query,
        NeoCqlTranslator translator,string source,string parentPredicate,bool scopeChildren) where T:IHolon
    {
        if(scopeChildren||query.GraphOptions!=null||query.IndexedSource!=null||query.Model.HasQueryFilters
            ||translator.HasRelationship||translator.TraversalClauses.Count!=0)
            throw new NotSupportedException("Type fragments do not yet admit child scopes, graph, indexed, relationship or application/tenant filters.");
        if(query.ReadAccess==null)throw new NotSupportedException("Type fragments require a captured owner/public policy.");
        var owner=CosmicQueryReadAccess.OwnerOrPublic(query.ReadAccess.ActorId);
        if(owner.IsError||!query.ReadAccess.SamePolicy(owner.Result))
            throw new NotSupportedException("Type fragments do not yet admit shared, inherited or catalogue policies.");
        if(!query.Model.TryGetDiscriminator(typeof(T),out var kindKey,out _))
            throw new NotSupportedException("An explicitly declared fragment hierarchy is required.");
        var contracts=query.Model.EntityTypes.Where(type=>typeof(T).IsAssignableFrom(type))
            .Select(type=>new{Type=type,Value=query.Model.TryGetDiscriminator(type,out var key,out var value)&&key==kindKey?value:null})
            .Where(item=>item.Value!=null).ToArray();
        var kindPath=NeoCqlProjection.PathKey(new[]{kindKey});
        var kind="p["+translator.Bind(kindPath+"_value")+"]";
        var kindGuard="p["+translator.Bind(kindPath+"_kind")+"]='string'";
        var secured=CosmicQuery<Core.Holons.Holon>.Create().WithReadAccess(query.ReadAccess);
        if(secured.IsError)throw new NotSupportedException(secured.Message);
        var visible=translator.Translate(secured.Result.Predicates.Single());
        var eligible="("+visible+") AND "+kindGuard+" AND "+kind+" IN "+translator.Bind(contracts.Select(item=>item.Value).ToArray());
        var parts=contracts.SelectMany(item=>query.Model.TypeFragments(item.Type))
            .GroupBy(part=>part.Name,StringComparer.Ordinal).Select(group=>group.First()).ToArray();
        if(parts.Length>64)throw new NotSupportedException("A fragment hierarchy contains at most64 type segments.");
        var maximumRoots=10000/Math.Max(1,parts.Length);
        var text=new StringBuilder(source+"WHERE NOT valid OR ("+eligible+") WITH h,p,valid LIMIT "+(maximumRoots+1)+" ");
        var guards=new List<string>();var carrier=new List<string>();
        var snapshotBytes=new List<string>{"4*coalesce(size(h.SnapshotJson),0)"};
        for(var index=0;index<parts.Length;index++)
        {
            var part=parts[index];
            if(part.TypeIdentityKey==null||part.Name.Any(value=>!(value>='a'&&value<='z'||value>='A'&&value<='Z'||value>='0'&&value<='9'||value=='_')))
                throw new NotSupportedException("A fragment source requires frozen native segment identities.");
            var applies="("+kind+" IN "+translator.Bind(contracts.Where(item=>part.Contract.IsAssignableFrom(item.Type)).Select(item=>item.Value).ToArray())+")";
            var id=translator.TypeFragmentId("h.Id",part.TypeIdentityKey);
            var node="typeFragmentNode"+index;var projections="typeFragmentProjections"+index;var count="typeFragmentCount"+index;
            text.Append("CALL { WITH h,p OPTIONAL MATCH (tf:Holon) WHERE "+applies+" AND toLower(tf.Id)="+id
                +" WITH tf LIMIT 2 WITH collect(tf) AS fragmentNodes WITH fragmentNodes,head(fragmentNodes) AS tf "
                +"OPTIONAL MATCH (tf)-[tp:HAS_CQL_PROJECTION]->(tf) WITH fragmentNodes,tf,tp LIMIT 2 RETURN size(fragmentNodes) AS "+count
                +",tf AS "+node+",collect(tp) AS "+projections+" } ");
            var projection="head("+projections+")";
            var fragmentTranslator=new NeoCqlTranslator(node,"fragmentProjection",translator.Parameters,query.ReadAccess);
            var fragmentVisible=fragmentTranslator.Translate(secured.Result.Predicates.Single());
            var admitted="coalesce("+count+"=1 AND size("+projections+")=1 AND "+node+".SnapshotJson IS NOT NULL "
                +"AND all(fragmentProjection IN "+projections+" WHERE fragmentProjection.SchemaVersion=$schema "
                +"AND fragmentProjection.f_Id=toLower("+node+".Id) AND fragmentProjection.f_Name="+translator.Bind(part.Name)
                +" AND fragmentProjection.f_IsActive=true AND fragmentProjection.f_ParentHolonId=toLower(h.Id) AND fragmentProjection.f_HasChildManifest IN [true,false] "
                +"AND fragmentProjection.f_ChildIds IS NOT NULL AND coalesce(fragmentProjection.ProviderRevisionId,'')=coalesce("+node+".ProviderRevisionId,'') "
                +"AND ("+fragmentVisible+")),false)";
            guards.Add("(NOT "+applies+" OR "+admitted+")");
            snapshotBytes.Add("CASE WHEN "+applies+" THEN 4*coalesce(size("+node+".SnapshotJson),0) ELSE 0 END");
            carrier.Add("`"+part.Name+"`:CASE WHEN "+applies+" THEN "+projection+" ELSE null END");
        }
        var integrity=guards.Count==0?"true":string.Join(" AND ",guards);
        // Retain bounded native node/relationship references, not SnapshotJson payloads.
        // Count and conservative UTF-8 size proof complete before any row map is expanded.
        text.Append("WITH collect({node:h,projection:p,carrier:{"+string.Join(",",carrier)
            +"},valid:valid AND ("+integrity+")}) AS typeFragmentRows,count(*) AS typeFragmentRootCount,"
            +"coalesce(sum("+string.Join("+",snapshotBytes)+"),0) AS typeFragmentTotalBytes "
            +"WITH typeFragmentRows,typeFragmentRootCount<="+maximumRoots
            +" AND typeFragmentTotalBytes<=67108864 AS typeFragmentWithinBudget "
            +"UNWIND CASE WHEN typeFragmentWithinBudget THEN typeFragmentRows ELSE typeFragmentRows[..1] END AS typeFragmentRow "
            +"WITH typeFragmentRow.node AS h,typeFragmentRow.projection AS rootProjection,typeFragmentRow.carrier AS fragmentCarrier,"
            +"typeFragmentWithinBudget,typeFragmentRow.valid AS fragmentValid "
            +"WITH h,CASE WHEN typeFragmentWithinBudget THEN rootProjection{.*,__cosmicTypeFragments:fragmentCarrier} ELSE null END AS p,"
            +"typeFragmentWithinBudget AND fragmentValid AS valid ");
        var protectedSource=text.ToString();
        return new NeoCqlSource{Translator=translator,Source=protectedSource,RequiresSourceValidation=true,
            EligibleSource=protectedSource+"WHERE valid AND ("+parentPredicate+") WITH h,p ",
            DescendantPredicate="true",Cycle="false",TraversalLimit="false"};
    }
}
