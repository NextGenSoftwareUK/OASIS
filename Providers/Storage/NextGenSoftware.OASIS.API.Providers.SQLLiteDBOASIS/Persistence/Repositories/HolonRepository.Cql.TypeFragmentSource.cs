using System;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;

namespace NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS.Persistence.Repositories;

public partial class HolonRepository
{
    private static bool RequireTypeFragmentSource<T>(CosmicQuery<T> query) where T:IHolon
    {
        if(query?.Model?.UsesTypeFragments!=true)return false;
        if(query.GraphOptions!=null || query.IndexedSource!=null || query.Model.HasQueryFilters
            || query.Predicates.Any(predicate=>!TypeFragmentRootLocal(predicate)))
            throw new NotSupportedException("SQLite type fragments do not admit graph, indexed, relationship or application/tenant-filter sources.");
        if(query.ReadAccess==null)throw new NotSupportedException("SQLite type fragments require a captured owner/public policy.");
        var owner=CosmicQueryReadAccess.OwnerOrPublic(query.ReadAccess.ActorId);
        if(owner.IsError || !query.ReadAccess.SamePolicy(owner.Result))
            throw new NotSupportedException("SQLite type fragments do not admit catalogue, shared or inherited read policies.");
        if(!query.Model.TryGetDiscriminator(typeof(T),out _,out _))
            throw new NotSupportedException("SQLite type fragments require a declared hierarchy contract.");
        return true;
    }

    private static bool RequireTypeFragmentSetSources<T>(CosmicSetQueryPlan<T> plan) where T:IHolon
    {
        if(plan==null)return false;
        var required=RequireTypeFragmentSource(plan.Query.Anchor) | RequireTypeFragmentSource(plan.Query.RightInput.Anchor);
        return required | RequireTypeFragmentSetSources(plan.LeftSet) | RequireTypeFragmentSetSources(plan.RightSet);
    }

    private async Task ValidateTypeFragmentSetSourcesAsync<T>(CosmicSetQueryPlan<T> plan,Action check,CancellationToken token) where T:IHolon
    {
        if(plan==null)return;
        await ValidateTypeFragmentSourceAsync(plan.Query.Anchor,check,token).ConfigureAwait(false);
        await ValidateTypeFragmentSourceAsync(plan.Query.RightInput.Anchor,check,token).ConfigureAwait(false);
        await ValidateTypeFragmentSetSourcesAsync(plan.LeftSet,check,token).ConfigureAwait(false);
        await ValidateTypeFragmentSetSourcesAsync(plan.RightSet,check,token).ConfigureAwait(false);
    }
    private static bool TypeFragmentRootLocal(CosmicQueryPredicate predicate)=>predicate switch
    {
        CosmicQueryLogical logical=>TypeFragmentRootLocal(logical.Left)&&TypeFragmentRootLocal(logical.Right),
        CosmicQueryNot not=>TypeFragmentRootLocal(not.Operand),
        CosmicQueryBoolean or CosmicQueryComparison or CosmicQueryFieldComparison or CosmicQueryMembership
            or CosmicQueryMetadataTest or CosmicQueryMetadataContains or CosmicQueryStringMatch or CosmicQueryLike
            or CosmicQueryStringLength or CosmicQueryStringTransform or CosmicQueryFullText
            or CosmicQueryFunctionComparison=>true,
        _=>false
    };

    // One SQL aggregate validates every authorized runtime root/required segment
    // before business filters or windows. No entity fetch, managed join/filter,
    // authorization catalogue, or context identity map participates in the proof.
    private async Task ValidateTypeFragmentSourceAsync<T>(CosmicQuery<T> query,Action check,
        CancellationToken cancellationToken) where T:IHolon
    {
        if(!RequireTypeFragmentSource(query))return;
        if(_dbContext.Database.CurrentTransaction==null ||
            _dbContext.Database.CurrentTransaction.GetDbTransaction().IsolationLevel!=IsolationLevel.Serializable)
            throw new NotSupportedException("SQLite type-fragment proof requires the downstream serializable read owner.");
        query.Model.TryGetDiscriminator(typeof(T),out var discriminatorKey,out _);
        var native=new CqlSqlTranslator(query.ReadAccess);
        var policy=CosmicQuery<NextGenSoftware.OASIS.API.Core.Holons.Holon>.Create().WithReadAccess(query.ReadAccess);
        if(policy.IsError)throw new NotSupportedException(policy.Message);
        var visible=native.Translate(policy.Result.Predicates.Single());
        var runtimeValues=new List<string>();
        var declarations=new List<string>();
        var maximumSegmentsPerRoot=1;
        foreach(var contract in query.Model.EntityTypes.Where(type=>typeof(T).IsAssignableFrom(type)))
        {
            if(!query.Model.TryGetDiscriminator(contract,out var key,out var value) || key!=discriminatorKey || value==null)
                throw new NotSupportedException("SQLite fragment runtime contracts must share one frozen discriminator key.");
            var runtime=native.Bind(value);runtimeValues.Add(runtime);
            var parts=query.Model.TypeFragments(contract);
            maximumSegmentsPerRoot=Math.Max(maximumSegmentsPerRoot,parts.Count);
            if(parts.Count>CosmicSplitPart.MaximumParts)throw new SqliteCqlResourceException("SQLite type-fragment depth exceeds its contract bound.");
            foreach(var part in parts)
            {
                if(part.TypeIdentityKey==null)throw new NotSupportedException("SQLite fragment requires its frozen type identity key.");
                // Validate exactly the same naming contract used by the renderer.
                CosmicTypeFragmentIdentity.Create(new Guid("00000000-0000-0000-0000-000000000001"),part.TypeIdentityKey);
                declarations.Add("SELECT "+runtime+" AS runtime,"+native.Bind(part.Name)+" AS name,"+native.Bind(part.TypeIdentityKey)+" AS identityKey");
            }
        }
        if(runtimeValues.Count==0)throw new NotSupportedException("SQLite fragment source has no declared runtime contracts.");
        var runtimeKey=native.Bind(discriminatorKey);
        var runtimeRows="SELECT d.value FROM json_each(Holon.MetaDataJson) AS d WHERE d.key COLLATE BINARY="+runtimeKey+" AND d.type='text'";
        var membership="EXISTS ("+runtimeRows+" AND d.value COLLATE BINARY IN ("+string.Join(",",runtimeValues)+"))";
        var maximumRoots=10000/maximumSegmentsPerRoot;
        var rootRows="SELECT Holon.*,("+runtimeRows+" LIMIT 1) AS __runtime,(SELECT count(*) FROM ("+runtimeRows+")) AS __runtimeCount FROM Holon WHERE ("+visible+") AND ("+membership+") LIMIT "+(maximumRoots+1);
        // SQL key expression accepts a native parameter or column. Key format
        // was validated above; this helper emits the same per-nibble addition.
        var identity=SqliteCqlTypeFragmentId.NativeKeyExpression("r.Id","p.identityKey");
        string Bytes(string alias)=>"(1024+"+string.Join("+",CqlStringColumns.Select(property=>
            "coalesce(length(CAST("+alias+".\""+property.Name+"\" AS BLOB)),0)"))+")";
        // The parameter's actor comes from the captured immutable host policy.
        var actor=native.Bind(query.ReadAccess.ActorId.ToString("D"));
        var partVisible="(f.IsPublic=1 OR lower(f.CreatedByAvatarId)="+actor+")";
        var valid="f.Id IS NOT NULL AND ("+SqliteCqlGuid.TextDomain("f.Id")+") AND f.IsActive=1 AND f.Name COLLATE BINARY=q.name AND lower(f.ParentHolonId)=lower(q.rootId) AND "+partVisible;
        var partsSql=declarations.Count==0?"SELECT NULL AS runtime,NULL AS name,NULL AS identityKey WHERE 0":string.Join(" UNION ALL ",declarations);
        var sql="WITH roots AS MATERIALIZED ("+rootRows+"),parts AS ("+partsSql+"),required AS MATERIALIZED (SELECT r.Id AS rootId,p.name,"+identity+" AS expected FROM roots r JOIN parts p ON r.__runtime COLLATE BINARY=p.runtime), candidates AS MATERIALIZED (SELECT q.rootId,q.name,count(f.Id) AS found,coalesce(sum(CASE WHEN "+valid+" THEN 1 ELSE 0 END),0) AS valid,coalesce(sum(CASE WHEN f.Id IS NULL THEN 0 ELSE "+Bytes("f")+" END),0) AS bytes FROM required q LEFT JOIN Holon f ON lower(f.Id)=q.expected GROUP BY q.rootId,q.name) SELECT (SELECT count(*) FROM roots),(SELECT count(*) FROM required),(SELECT count(*) FROM roots WHERE __runtimeCount<>1 OR NOT ("+SqliteCqlGuid.TextDomain("Id")+") OR lower(Id)='00000000-0000-0000-0000-000000000000')+(SELECT count(*) FROM candidates WHERE found<>1 OR valid<>1),coalesce((SELECT sum("+Bytes("roots")+") FROM roots),0)+coalesce((SELECT sum(bytes) FROM candidates),0)";
        check();cancellationToken.ThrowIfCancellationRequested();
        var connection=(SqliteConnection)_dbContext.Database.GetDbConnection();
        using var command=connection.CreateCommand();
        command.Transaction=(SqliteTransaction)_dbContext.Database.CurrentTransaction.GetDbTransaction();
        command.CommandText=ConcreteSql(sql);
        foreach(var parameter in native.Parameters)
            command.Parameters.Add(new SqliteParameter(parameter.ParameterName,parameter.SqliteType){Value=parameter.Value});
        await using var reader=await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        if(!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))throw new InvalidDataException("SQLite type-fragment proof envelope is missing.");
        check();
        if(reader.GetInt64(0)>maximumRoots || reader.GetInt64(1)>10000 || reader.GetInt64(3)>64L*1024*1024)
            throw new SqliteCqlResourceException("SQLite type fragments exceed the 10000-root/segment or 64-MiB complete source budget.");
        if(reader.GetInt64(2)!=0)throw new InvalidDataException("A required SQLite type fragment is missing, duplicate, malformed, inactive, incorrectly named/parented or unreadable.");
        if(await reader.ReadAsync(cancellationToken).ConfigureAwait(false))throw new InvalidDataException("SQLite type-fragment proof returned multiple envelopes.");
        check();
    }
}