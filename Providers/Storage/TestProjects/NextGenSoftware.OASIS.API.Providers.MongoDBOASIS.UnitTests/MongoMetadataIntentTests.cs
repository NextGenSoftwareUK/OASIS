using System.Reflection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using MongoDB.Bson;
using MongoDB.Driver;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.Repositories;
using NativeHolon=NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.Entities.Holon;

namespace NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.UnitTests;

[TestClass]
public class MongoMetadataIntentTests
{
    public class Boundary : DispatchProxy
    {
        public Func<MethodInfo,object?[]?,object?> Call=null!;
        protected override object? Invoke(MethodInfo? method,object?[]? args)=>Call(method!,args);
        public static T Wrap<T>(Func<MethodInfo,object?[]?,object?> call)where T:class{var proxy=Create<T,Boundary>();((Boundary)(object)proxy).Call=call;return proxy;}
    }
    private sealed class EmptyCursor<T>:IAsyncCursor<T>
    {
        public IEnumerable<T> Current=>Array.Empty<T>();
        public bool MoveNext(CancellationToken token=default)=>false;
        public Task<bool> MoveNextAsync(CancellationToken token=default)=>Task.FromResult(false);
        public void Dispose(){}
    }
    public static IEnumerable<object[]> Cases(){foreach(var sync in new[]{false,true})foreach(var mode in new[]{MetaKeyValuePairMatchMode.All,MetaKeyValuePairMatchMode.Any})foreach(var edit in Enumerable.Range(0,4))yield return new object[]{sync,mode,edit};}
    [DataTestMethod][DynamicData(nameof(Cases),DynamicDataSourceType.Method)]
    public async Task MetadataIsDetachedBeforeSessionAwait(bool synchronous,MetaKeyValuePairMatchMode mode,int edit)
    {
        var provider=new MongoDBOASIS("mongodb://127.0.0.1:1/?serverSelectionTimeoutMS=1","metadata-intent-controls");
        var context=new MongoDbContext(provider.ConnectionString,provider.DBName);var native=context.Holon;
        var nativeCatalogue=context.MongoDB.GetCollection<BsonDocument>("CosmicConcreteTypeCatalog");
        var pairs=new Dictionary<string,string>{{"tag","original"},{"other","keep"}};
        var expected=(HolonRepository.BuildHolonTypeFilter(HolonType.All)&HolonRepository.BuildMetaDataMultiFilter(pairs,mode))
            .Render(new RenderArgs<NativeHolon>(native.DocumentSerializer,native.Settings.SerializerRegistry)).ToJson();
        string? observed=null;var reads=0;
        void Mutate(){if(edit==0)pairs["tag"]="changed";else if(edit==1)pairs.Remove("tag");else if(edit==2)pairs.Clear();else pairs.Add("new","changed");}
        IMongoDatabase database=null!;
        // The unenrolled-catalogue check is the first native await of a read, so the
        // caller's dictionary is edited there, before the predicate is dispatched.
        async Task<IAsyncCursor<BsonDocument>> EmptyCatalogue(){await Task.Yield();Mutate();return new EmptyCursor<BsonDocument>();}
        var catalogue=Boundary.Wrap<IMongoCollection<BsonDocument>>((method,args)=>
            method.Name=="FindAsync"?EmptyCatalogue():method.Invoke(nativeCatalogue,args));
        var collection=Boundary.Wrap<IMongoCollection<NativeHolon>>((method,args)=>{
            if(method.Name=="get_Database")return database;
            if(method.Name=="AggregateAsync"){
                reads++;var pipeline=args!.OfType<PipelineDefinition<NativeHolon,BsonDocument>>().Single()
                    .Render(new RenderArgs<NativeHolon>(native.DocumentSerializer,native.Settings.SerializerRegistry));
                observed=pipeline.Documents[0]["$match"].ToJson();
                return Task.FromResult<IAsyncCursor<BsonDocument>>(new EmptyCursor<BsonDocument>());
            }
            return method.Invoke(native,args);
        });
        database=Boundary.Wrap<IMongoDatabase>((method,args)=>method.Name!="GetCollection"?throw new InvalidOperationException("Unexpected database I/O.")
            :method.GetGenericArguments()[0]==typeof(BsonDocument)?catalogue:(object)collection);
        context.MongoDB=database;
        context.MongoClient=Boundary.Wrap<IMongoClient>((method,args)=>throw new InvalidOperationException("An unenrolled read must not use the client."));
        provider.Database=context;
        typeof(MongoDBOASIS).GetField("_holonRepository",BindingFlags.Instance|BindingFlags.NonPublic)!
            .SetValue(provider,new HolonRepository(context));
        var result=synchronous?provider.LoadHolonsByMetaData(pairs,mode,loadChildrenFromProvider:true):await provider.LoadHolonsByMetaDataAsync(pairs,mode,loadChildrenFromProvider:true);
        Assert.IsFalse(result.IsError,result.Message+result.Exception);Assert.IsTrue(result.IsLoaded);Assert.AreEqual(0,result.LoadedCount);Assert.AreEqual(1,reads);
        Assert.AreEqual(expected,observed,"Edits made during the first native await must not change the original metadata predicate.");
    }
}
