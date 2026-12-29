using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MongoDB.Bson;
using MongoDB.Driver;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Queries;
using Xunit;
using Provider=NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.MongoDBOASIS;

namespace NextGenSoftware.OASIS.API.Providers.MongoOASIS.IntegrationTests;

public sealed partial class CosmicCqlNativeTests
{
    [Fact]
    public Task NativeLinqGroupByUsesNativeAggregatesHavingAndPaging()
        =>WithMongoGraph(async fixture=>
        {
            var manager=Manager(fixture.Provider);
            var source=CosmicQuery<Holon>.Create(CosmicQueryScope.Named(ProviderType.MongoDBOASIS).Result);
            var root=CosmicLinq.Create(manager,fixture.Provider,source).Result;
            var left=root.Where(h=>h.Name.StartsWith("L-",System.StringComparison.Ordinal)).OrderBy(h=>h.Name);
            var right=root.Where(h=>h.Name.StartsWith("R-",System.StringComparison.Ordinal)).OrderByDescending(h=>h.Name);

            var grouped=left.GroupBy(h=>h.Description);
            var query=grouped.Select(group=>new{Key=group.Key,Count=group.Count(),Total=group.LongCount(),
                Min=group.Min(h=>h.Version),Max=group.Max(h=>h.Version),Sum=group.Sum(h=>h.Version)});
            var read=await query.OrderBy(row=>row.Key).ToCosmicListAsync();
            if(read.IsError || read.Result.Count!=2 || read.Result[0].Key!="coffee" || read.Result[0].Count!=2
                || read.Result[0].Total!=2 || read.Result[0].Sum!=read.Result[0].Min+read.Result[0].Max
                || read.Result[1].Key!="tea" || read.Result[1].Count!=1 || read.Result[1].Total!=1
                || read.Result[1].Sum!=read.Result[1].Min || read.Result[1].Min!=read.Result[1].Max)
                throw new System.InvalidOperationException("Native LINQ aggregate grouping differs from source groups: "+read.Message);
            var page=await query.Where(row=>row.Count>1).OrderByDescending(row=>row.Count).ThenBy(row=>row.Key)
                .Skip(0).Take(1).ToCosmicListAsync();
            if(page.IsError || page.Result.Count!=1 || page.Result[0].Key!="coffee")
                throw new System.InvalidOperationException("Native HAVING/order/page differs: "+page.Message);
            if(query.Count()!=2 || query.Where(row=>row.Count>1).Count()!=1
                || query.Skip(1).Take(1).LongCount()!=1 || !query.Any()
                || query.Where(row=>row.Count>10).FirstOrDefault()!=null)
                throw new System.InvalidOperationException("Grouped terminal cardinality differs from native complete proof.");
            var reselected=await query.Select(row=>new{row.Key,row.Count}).OrderBy(row=>row.Key).ToCosmicListAsync();
            if(reselected.IsError || reselected.Result.Count!=2 || reselected.Result[0].Count!=2)
                throw new System.InvalidOperationException("Grouped anonymous reselection differs: "+reselected.Message);
            var windowed=await left.Take(2).GroupBy(h=>h.Description)
                .Select(group=>new{Key=group.Key,Count=group.Count()}).ToCosmicListAsync();
            if(windowed.IsError || windowed.Result.Count!=1 || windowed.Result[0].Count!=2)
                throw new System.InvalidOperationException("Grouping lost its preceding source window: "+windowed.Message);
            var raw=await grouped.ToCosmicListAsync();
            if(raw.IsError || raw.Result.Count!=2
                || raw.Result.Single(g=>g.Key=="coffee").Count()!=2 || raw.Result.Single(g=>g.Key=="tea").Count()!=1)
                throw new System.InvalidOperationException("Whole-entity groups differ from source groups: "+raw.Message);
            var refused=false;
            try{query.Where(row=>row.Count>1).Select(row=>new{row.Key});}
            catch(CosmicLinqException cause){refused=cause.Code=="CQL_GROUPING_UNSUPPORTED";}
            if(!refused)throw new System.InvalidOperationException("Grouped reselection must not discard HAVING.");
            var cancelled=await query.ToCosmicListAsync(new System.Threading.CancellationToken(true));
            if(!cancelled.IsError || cancelled.ErrorCode!="CQL_QUERY_CANCELLED")
                throw new System.InvalidOperationException("Grouped LINQ cancellation was not preserved.");
        },configure:root=>
        {
            root.Name="L-A";root.Description="coffee";
            var children=root.Children.ToArray();
            children[0].Name="R-A";children[1].Name="R-B";
            foreach(var child in children)child.Description="coffee";
            var other=children[0].Children.Single();other.Name="L-B";other.Description="coffee";
            root.Children.Add(new Holon{Id=Guid.NewGuid(),ParentHolonId=root.Id,Name="L-C",Description="tea"});
        });
}
