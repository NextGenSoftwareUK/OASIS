using System;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Neo4j.Driver;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;
namespace NextGenSoftware.OASIS.API.Providers.Neo4jOASIS;
public partial class Neo4jOASIS : ICosmicNativeIndexSchemaProvider
{
    public ProviderType NativeIndexProviderType=>API.Core.Enums.ProviderType.Neo4jOASIS;
    public async Task<OASISResult<CosmicNativeIndexReceipt>> ExecuteNativeModelIndexAsync(CosmicNativeIndexSpecification specification,
        CosmicNativeIndexOperation operation,CancellationToken cancellationToken=default)
    {
        OASISResult<CosmicNativeIndexReceipt> Error(string code,string message,Exception cause=null)=>new(){IsError=true,ErrorCount=1,ErrorCode=code,Message=message,Exception=cause};
        if(specification==null||specification.Provider!=NativeIndexProviderType||!Enum.IsDefined(typeof(CosmicNativeIndexOperation),operation))
            return Error("COSMIC_MODEL_INDEX_INVALID","A matching native model index specification is required.");
        // Verify the descriptor against the existing persisted projection-key owner before opening the SDK session.
        var storedFields=specification.Bindings.SelectMany(field=>field.IsMetadata
            ?new[]{NeoCqlProjection.PathKey(new[]{field.StorageName})+"_kind",NeoCqlProjection.PathKey(new[]{field.StorageName})+"_value"}
            :new[]{"f_"+field.StorageName}).ToArray();
        if(!storedFields.SequenceEqual(specification.Fields,StringComparer.Ordinal))
            return Error("COSMIC_MODEL_INDEX_INVALID","The metadata index does not match the shipping projection path identity.");
        var entered=false;
        try
        {
            await _lifecycleGate.WaitAsync(cancellationToken).ConfigureAwait(false);entered=true;
            if(!IsProviderActivated||_driver==null)return Error("COSMIC_MODEL_INDEX_UNAVAILABLE","The Neo4j provider must be activated.");
            using var session=_driver.AsyncSession(config=>config.WithDefaultAccessMode(AccessMode.Write));
            const string catalog="SHOW INDEXES YIELD name,type,entityType,labelsOrTypes,properties,owningConstraint,state WHERE name=$name RETURN type,entityType,labelsOrTypes,properties,owningConstraint,state";
            string Validate(IReadOnlyList<IRecord> rows)
            {
                if(rows.Count==0)return null;
                if(rows.Count!=1)throw new InvalidOperationException("The native index name is not unique.");
                var row=rows[0];
                if(row["type"].As<string>()!="RANGE"||row["entityType"].As<string>()!="RELATIONSHIP"
                    ||!row["labelsOrTypes"].As<List<string>>().SequenceEqual(new[]{"HAS_CQL_PROJECTION"},StringComparer.Ordinal)
                    ||!row["properties"].As<List<string>>().SequenceEqual(specification.Fields,StringComparer.Ordinal)
                    ||(specification.IsUnique?!string.Equals(row["owningConstraint"] as string,specification.NativeName,StringComparison.Ordinal):row["owningConstraint"]!=null))
                    throw new InvalidOperationException("The reserved index name belongs to a different native schema specification.");
                return row["state"].As<string>();
            }
            const string constraintCatalog="SHOW CONSTRAINTS YIELD name,type,entityType,labelsOrTypes,properties,ownedIndex WHERE name=$name RETURN type,entityType,labelsOrTypes,properties,ownedIndex";
            async Task<string> Read(IAsyncTransaction owner)
            {
                var indexes=await(await owner.RunAsync(catalog,new{name=specification.NativeName}).ConfigureAwait(false)).ToListAsync().ConfigureAwait(false);
                if(!specification.IsUnique)return Validate(indexes);
                var constraints=await(await owner.RunAsync(constraintCatalog,new{name=specification.NativeName}).ConfigureAwait(false)).ToListAsync().ConfigureAwait(false);
                if(indexes.Count==0&&constraints.Count==0)return null;
                if(indexes.Count!=1||constraints.Count!=1)
                    throw new InvalidOperationException("The exact uniqueness constraint and backing index must belong to one schema owner.");
                var constraint=constraints[0];
                if(constraint["type"].As<string>()!="RELATIONSHIP_UNIQUENESS"||constraint["entityType"].As<string>()!="RELATIONSHIP"
                    ||!constraint["labelsOrTypes"].As<List<string>>().SequenceEqual(new[]{"HAS_CQL_PROJECTION"},StringComparer.Ordinal)
                    ||!constraint["properties"].As<List<string>>().SequenceEqual(specification.Fields,StringComparer.Ordinal)
                    ||!string.Equals(constraint["ownedIndex"] as string,specification.NativeName,StringComparison.Ordinal))
                    throw new InvalidOperationException("The reserved name belongs to a different native uniqueness constraint.");
                return Validate(indexes);
            }
            cancellationToken.ThrowIfCancellationRequested();
            var changed=false;string state;
            using(var transaction=await session.BeginTransactionAsync(config=>config.WithTimeout(TimeSpan.FromSeconds(30))).ConfigureAwait(false))
            {
                state=await Read(transaction).ConfigureAwait(false);
                if(operation==CosmicNativeIndexOperation.Create&&state==null)
                {
                    var properties=string.Join(",",specification.Fields.Select(binding=>"p.`"+binding+"`"));
                    var required=specification.Fields.Count==1?properties:"("+properties+")";
                    var text=specification.IsUnique
                        ?"CREATE CONSTRAINT `"+specification.NativeName+"` FOR ()-[p:HAS_CQL_PROJECTION]-() REQUIRE "+required+" IS UNIQUE"
                        :"CREATE RANGE INDEX `"+specification.NativeName+"` FOR ()-[p:HAS_CQL_PROJECTION]-() ON ("+properties+")";
                    await(await transaction.RunAsync(text).ConfigureAwait(false)).ConsumeAsync().ConfigureAwait(false);changed=true;
                }
                else if(operation==CosmicNativeIndexOperation.Drop)
                {
                    if(state==null)return Error("COSMIC_MODEL_INDEX_NOT_FOUND","The exact owned native index does not exist.");
                    await(await transaction.RunAsync((specification.IsUnique?"DROP CONSTRAINT `":"DROP INDEX `")+specification.NativeName+"`").ConfigureAwait(false)).ConsumeAsync().ConfigureAwait(false);changed=true;
                }
                cancellationToken.ThrowIfCancellationRequested();
                await transaction.CommitAsync().ConfigureAwait(false);
            }
            // Schema creation may still be POPULATING. Report the actual state, never claim ONLINE or planner usage.
            using(var observed=await session.BeginTransactionAsync(config=>config.WithTimeout(TimeSpan.FromSeconds(30))).ConfigureAwait(false))
            {
                state=await Read(observed).ConfigureAwait(false);
                if(operation==CosmicNativeIndexOperation.Create&&state==null||operation==CosmicNativeIndexOperation.Drop&&state!=null)
                    throw new InvalidOperationException("Neo4j did not publish the expected native schema result.");
                if(operation==CosmicNativeIndexOperation.Create&&state=="FAILED")
                    throw new InvalidOperationException("Neo4j index population failed.");
                await observed.CommitAsync().ConfigureAwait(false);
            }
            return new OASISResult<CosmicNativeIndexReceipt>(new(specification,state!=null,state??"Absent",changed));
        }
        catch(Exception cause){return Error("COSMIC_MODEL_INDEX_FAILED","Neo4j model index operation failed; inspect the native catalog before another operation.",cause);}
        finally{if(entered)_lifecycleGate.Release();}
    }
}
