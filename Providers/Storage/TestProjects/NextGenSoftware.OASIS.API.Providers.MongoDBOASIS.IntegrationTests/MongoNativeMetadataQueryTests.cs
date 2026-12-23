using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using MongoDB.Bson;
using MongoDB.Driver;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;

namespace NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.IntegrationTests;

[TestClass]
public sealed class MongoNativeMetadataQueryTests
{
    [TestMethod]
    public Task NativeMongoMetadataQueriesReturnExactAllAndAnyMatches() =>
        RunOnOwnedMongoAsync(VerifyMetadataQueriesAsync);

    [TestMethod]
    public Task NativeMongoGraphRollsBackOnRejectedChildAndPublishesAfterCommit() =>
        RunOnOwnedMongoAsync(VerifyGraphTransactionAsync, replicaSet: true);

    [TestMethod]
    public Task UnenrolledCqlReadsRunNoSnapshotOrCatalogueCapture() =>
        RunOnOwnedMongoAsync(VerifyUnenrolledReadAsync, replicaSet: true);

    // Regression (29 Nov): every read opened a snapshot session and captured the concrete
    // catalogue even with nothing enrolled, which shared Atlas rejects (code 8000).
    private static async Task VerifyUnenrolledReadAsync(string connection)
    {
        const string databaseName = "oasis_unenrolled_read";
        var provider = new MongoDBOASIS(connection, databaseName);
        try
        {
            var active = await provider.ActivateProviderAsync();
            Assert.IsFalse(active.IsError, active.Message);
            var saved = await provider.SaveHolonAsync(new Holon { Id = Guid.NewGuid(), Name = "plain" }, saveChildren: false);
            Assert.IsFalse(saved.IsError, saved.Message);
            var database = new MongoClient(connection).GetDatabase(databaseName);
            await database.RunCommandAsync<BsonDocument>("{profile:2}");

            var query = NextGenSoftware.OASIS.API.Core.Queries.CosmicQuery<Holon>.Create();
            var plan = NextGenSoftware.OASIS.API.Core.Queries.CosmicQueryPlanner.Plan(query,
                NextGenSoftware.OASIS.API.Core.Enums.ProviderType.MongoDBOASIS,
                new[] { new NextGenSoftware.OASIS.API.Core.Queries.CosmicQueryTarget(
                    NextGenSoftware.OASIS.API.Core.Enums.ProviderType.MongoDBOASIS, MongoDBOASIS.CqlCapabilities) });
            Assert.IsFalse(plan.IsError, plan.Message);
            var rows = await provider.ExecuteCosmicQueryAsync(plan.Result);
            Assert.IsFalse(rows.IsError, rows.Message);
            Assert.AreEqual("plain", rows.Result.Single().Name);

            await database.RunCommandAsync<BsonDocument>("{profile:0}");
            var profile = await database.GetCollection<BsonDocument>("system.profile")
                .Find(FilterDefinition<BsonDocument>.Empty).ToListAsync();
            var commands = profile.Where(entry => entry.Contains("command")).Select(entry => entry["command"].AsBsonDocument).ToList();
            var aggregate = commands.Single(command => command.Contains("aggregate") && command["aggregate"] == "Holon");
            Assert.IsFalse(aggregate.TryGetValue("readConcern", out var concern)
                && concern.AsBsonDocument.GetValue("level", "").AsString == "snapshot", "An unenrolled read must not use a snapshot.");
            Assert.IsFalse(commands.Any(command => command.Contains("listCollections")), "An unenrolled read must not capture namespaces.");
        }
        finally
        {
            await provider.DeActivateProviderAsync();
        }
    }

    [TestMethod]
    public Task NativeMongoChildReadFetchesOnlyTheSubtreeLevelByLevel() =>
        RunOnOwnedMongoAsync(VerifySubtreeReadAsync, replicaSet: true);

    private static async Task VerifySubtreeReadAsync(string connection)
    {
        const string databaseName = "oasis_subtree_read";
        var provider = new MongoDBOASIS(connection, databaseName);
        try
        {
            var active = await provider.ActivateProviderAsync();
            Assert.IsFalse(active.IsError, active.Message);
            var root = new Holon { Id = Guid.NewGuid(), Name = "root" };
            var child = new Holon { Id = Guid.NewGuid(), Name = "child", ParentHolonId = root.Id };
            var sibling = new Holon { Id = Guid.NewGuid(), Name = "sibling", ParentHolonId = root.Id };
            var grandchild = new Holon { Id = Guid.NewGuid(), Name = "grandchild", ParentHolonId = child.Id };
            var unrelated = new Holon { Id = Guid.NewGuid(), Name = "unrelated" };
            foreach (var holon in new[] { root, child, sibling, grandchild, unrelated })
            {
                var saved = await provider.SaveHolonAsync(holon, saveChildren: false);
                Assert.IsFalse(saved.IsError, saved.Message);
            }
            var database = new MongoClient(connection).GetDatabase(databaseName);
            await database.RunCommandAsync<BsonDocument>("{profile:2}");

            var whole = await provider.LoadHolonAsync(root.Id, loadChildren: true, recursive: true, loadChildrenFromProvider: true);

            await database.RunCommandAsync<BsonDocument>("{profile:0}");
            Assert.IsFalse(whole.IsError, whole.Message);
            CollectionAssert.AreEquivalent(new[] { "child", "sibling" }, whole.Result.Children.Select(row => row.Name).ToArray());
            var loadedChild = whole.Result.Children.Single(row => row.Name == "child");
            Assert.AreEqual("grandchild", loadedChild.Children.Single().Name);

            var profile = await database.GetCollection<BsonDocument>("system.profile")
                .Find(FilterDefinition<BsonDocument>.Empty).ToListAsync();
            var reads = profile.Where(entry => entry.Contains("command")).Select(entry => entry["command"].AsBsonDocument)
                .Where(command => command.Contains("aggregate") && command["aggregate"] == "Holon").ToList();
            Assert.IsTrue(reads.Count > 0);
            Assert.IsFalse(reads.Any(command => command["pipeline"].AsBsonArray[0].AsBsonDocument
                .GetValue("$match", new BsonDocument()).AsBsonDocument.ElementCount == 0), "The read must never match the whole collection.");

            var byIds = await provider.LoadHolonsByIdsAsync(new[] { child.Id, grandchild.Id, Guid.NewGuid() });
            Assert.IsFalse(byIds.IsError, byIds.Message);
            CollectionAssert.AreEquivalent(new[] { "child", "grandchild" }, byIds.Result.Select(row => row.Name).ToArray());
            var byParents = await provider.LoadHolonsForParentsAsync(new[] { root.Id, child.Id },
                NextGenSoftware.OASIS.API.Core.Enums.HolonType.All);
            Assert.IsFalse(byParents.IsError, byParents.Message);
            CollectionAssert.AreEquivalent(new[] { "child", "sibling", "grandchild" }, byParents.Result.Select(row => row.Name).ToArray());

            var shallow = await provider.LoadHolonAsync(root.Id, loadChildren: true, recursive: false, loadChildrenFromProvider: true);
            Assert.IsFalse(shallow.IsError, shallow.Message);
            Assert.AreEqual(2, shallow.Result.Children.Count);
            Assert.IsTrue(shallow.Result.Children.All(row => row.Children.Count == 0));
        }
        finally
        {
            await provider.DeActivateProviderAsync();
        }
    }

    private static async Task RunOnOwnedMongoAsync(Func<string, Task> verify, bool replicaSet = false)
    {
        var executable = Environment.GetEnvironmentVariable("OASIS_MONGO_METADATA_MONGOD");
        if (string.IsNullOrWhiteSpace(executable))
            Assert.Inconclusive("Supply the installed mongod executable for an isolated native test.");

        var fixture = Directory.CreateTempSubdirectory("oasis-mongo-metadata-");
        var port = FindLoopbackPort();
        var settings = new ProcessStartInfo(executable!) { UseShellExecute = false, CreateNoWindow = true };
        foreach (var argument in new[] { "--dbpath", fixture.FullName, "--bind_ip", "127.0.0.1", "--port", port.ToString(),
                     "--wiredTigerCacheSizeGB", "0.25", "--logpath", Path.Combine(fixture.FullName, "mongod.log") })
            settings.ArgumentList.Add(argument);
        if (replicaSet)
        {
            foreach (var argument in new[] { "--replSet", "oasisNativeTest", "--oplogSize", "32" })
                settings.ArgumentList.Add(argument);
        }

        using var process = Process.Start(settings) ?? throw new InvalidOperationException("Could not start the isolated MongoDB server.");
        var connection = $"mongodb://127.0.0.1:{port}/?directConnection=true&serverSelectionTimeoutMS=1500";
        var client = new MongoClient(connection);
        var admin = client.GetDatabase("admin");
        var owned = false;
        try
        {
            using var ready = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            while (!process.HasExited)
            {
                try
                {
                    var options = await admin.RunCommandAsync<BsonDocument>("{getCmdLineOpts:1}", cancellationToken: ready.Token);
                    Assert.AreEqual(fixture.FullName, options["parsed"]["storage"]["dbPath"].AsString);
                    owned = true;
                    break;
                }
                catch (TimeoutException) when (!ready.IsCancellationRequested)
                {
                    await Task.Delay(100, ready.Token);
                }
            }
            Assert.IsTrue(owned, "The fresh process must own the MongoDB endpoint before writes.");
            if (replicaSet)
            {
                var configuration = new BsonDocument
                {
                    ["_id"] = "oasisNativeTest",
                    ["members"] = new BsonArray { new BsonDocument { ["_id"] = 0, ["host"] = $"127.0.0.1:{port}" } }
                };
                await admin.RunCommandAsync<BsonDocument>(new BsonDocument("replSetInitiate", configuration), cancellationToken: ready.Token);
                while (!(await admin.RunCommandAsync<BsonDocument>("{hello:1}", cancellationToken: ready.Token))
                    .GetValue("isWritablePrimary", false).AsBoolean)
                    await Task.Delay(100, ready.Token);
                connection += "&replicaSet=oasisNativeTest";
            }
            await verify(connection);
        }
        finally
        {
            if (owned && !process.HasExited)
            {
                using var shutdown = new CancellationTokenSource(TimeSpan.FromSeconds(15));
                try
                {
                    await admin.RunCommandAsync<BsonDocument>("{shutdown:1}", cancellationToken: shutdown.Token);
                }
                catch (MongoConnectionException)
                {
                    // A successful server shutdown closes the requesting connection.
                }
                await process.WaitForExitAsync(shutdown.Token);
            }
            if (process.HasExited)
            {
                var current = new DirectoryInfo(fixture.FullName);
                Assert.IsTrue(current.Parent!.FullName == Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar));
                Assert.IsFalse((current.Attributes & FileAttributes.ReparsePoint) != 0);
                current.Delete(recursive: true);
            }
        }
    }

    private static int FindLoopbackPort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }

    private static async Task VerifyGraphTransactionAsync(string connection)
    {
        const string databaseName = "oasis_native_graph_transaction";
        const string rejectedName = "rejected-child";
        var database = new MongoClient(connection).GetDatabase(databaseName);
        await database.RunCommandAsync<BsonDocument>(new BsonDocument
        {
            ["create"] = "Holon",
            ["validator"] = new BsonDocument("Name", new BsonDocument("$ne", rejectedName))
        });
        var records = database.GetCollection<BsonDocument>("Holon");
        var provider = new MongoDBOASIS(connection, databaseName);
        try
        {
            var active = await provider.ActivateProviderAsync();
            Assert.IsFalse(active.IsError, active.Message);
            var child = new Holon { Name = rejectedName };
            var parent = new Holon { Name = "parent", Children = [child] };
            var rejected = await provider.SaveHolonAsync(parent);
            Assert.IsTrue(rejected.IsError && !rejected.IsSaved, rejected.Message);
            Assert.IsTrue(rejected.Exception is MongoWriteException { WriteError.Code: 121 }, rejected.Exception?.GetType().Name);
            Assert.AreEqual(0L, await records.CountDocumentsAsync(FilterDefinition<BsonDocument>.Empty));
            Assert.AreEqual(Guid.Empty, parent.Id);
            Assert.AreEqual(Guid.Empty, child.Id);

            child.Name = "accepted-child";
            var saved = await provider.SaveHolonAsync(parent);
            Assert.IsFalse(saved.IsError, saved.Message);
            Assert.IsTrue(saved.IsSaved);
            Assert.AreNotEqual(Guid.Empty, parent.Id);
            Assert.AreNotEqual(Guid.Empty, child.Id);
            Assert.AreEqual(2L, await records.CountDocumentsAsync(FilterDefinition<BsonDocument>.Empty));
            var loaded = await provider.LoadHolonAsync(parent.Id, loadChildren: true);
            Assert.IsFalse(loaded.IsError, loaded.Message);
            Assert.AreEqual(child.Id, loaded.Result.Children.Single().Id);
        }
        finally
        {
            await provider.DeActivateProviderAsync();
        }
    }

    private static async Task VerifyMetadataQueriesAsync(string connection)
    {
        var provider = new MongoDBOASIS(connection, "oasis_native_metadata");
        try
        {
            var active = await provider.ActivateProviderAsync();
            Assert.IsFalse(active.IsError, active.Message);
            var both = new Holon { Id = Guid.NewGuid(), Name = "both", MetaData = new() { ["shape"] = "round", ["color"] = "green" } };
            var one = new Holon { Id = Guid.NewGuid(), Name = "one", MetaData = new() { ["shape"] = "round", ["color"] = "blue" } };
            var neither = new Holon { Id = Guid.NewGuid(), Name = "neither", MetaData = new() { ["shape"] = "square", ["color"] = "blue" } };
            foreach (var holon in new[] { both, one, neither })
            {
                var saved = await provider.SaveHolonAsync(holon, saveChildren: false);
                Assert.IsFalse(saved.IsError, saved.Message);
            }

            var filter = new Dictionary<string, string> { ["shape"] = "round", ["color"] = "green" };
            foreach (var mode in new[] { MetaKeyValuePairMatchMode.All, MetaKeyValuePairMatchMode.Any })
            {
                var expected = mode == MetaKeyValuePairMatchMode.All ? new[] { both.Id } : new[] { both.Id, one.Id };
                var sync = provider.LoadHolonsByMetaData(filter, mode, loadChildren: false, loadChildrenFromProvider: true);
                var async = await provider.LoadHolonsByMetaDataAsync(filter, mode, loadChildren: false, loadChildrenFromProvider: true);
                foreach (var result in new[] { sync, async })
                {
                    Assert.IsFalse(result.IsError, result.Message);
                    Assert.AreEqual(expected.Length, result.LoadedCount);
                    CollectionAssert.AreEquivalent(expected, result.Result.Select(row => row.Id).ToArray());
                }
            }
        }
        finally
        {
            await provider.DeActivateProviderAsync();
        }
    }
}
