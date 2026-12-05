using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using StackExchange.Redis;

namespace NextGenSoftware.OASIS.API.Providers.RedisOASIS.IntegrationTests;

/// <summary>
/// Native data import against a disposable local Redis (OASIS_REDIS_NATIVE_IMPORT_PASSWORD, 127.0.0.1:16390). The server
/// must be empty; the test removes the keys it writes. OASIS_REDIS_NATIVE_IMPORT_PRODUCT selects the reader for a
/// Redis-protocol server (ValKey, KeyDB, Dragonfly or Garnet); the default is Redis.
/// </summary>
[TestClass]
[DoNotParallelize]
public class RedisNativeDataImportTests
{
    private static readonly string? Password = Environment.GetEnvironmentVariable("OASIS_REDIS_NATIVE_IMPORT_PASSWORD");

    private static readonly string Product = Environment.GetEnvironmentVariable("OASIS_REDIS_NATIVE_IMPORT_PRODUCT") ?? "Redis";

    private static RedisOASIS Reader() => Product switch
    {
        "ValKey" => new global::NextGenSoftware.OASIS.API.Providers.ValKeyOASIS.ValKeyOASIS("reader.invalid:6379"),
        "KeyDB" => new global::NextGenSoftware.OASIS.API.Providers.KeyDBOASIS.KeyDBOASIS("reader.invalid:6379"),
        "Dragonfly" => new global::NextGenSoftware.OASIS.API.Providers.DragonflyOASIS.DragonflyOASIS("reader.invalid:6379"),
        "Garnet" => new global::NextGenSoftware.OASIS.API.Providers.GarnetOASIS.GarnetOASIS("reader.invalid:6379"),
        "Redis" => new RedisOASIS("reader.invalid:6379"),
        _ => throw new InvalidOperationException("Unknown product " + Product)
    };

    private static NativeConnection Connection(string? password = null) => new()
    {
        ["host"] = "127.0.0.1", ["port"] = "16390", ["password"] = password ?? Password!,
        ["patterns"] = "user:*,queue:*", ["tls"] = "false"
    };

    [TestMethod]
    public async Task ImportsAnotherApplicationsKeysWithoutWritingToThem()
    {
        if (string.IsNullOrEmpty(Password)) throw new InvalidOperationException("A disposable CI Redis-family engine is required.");
        await using var admin = await ConnectionMultiplexer.ConnectAsync($"127.0.0.1:16390,password={Password},allowAdmin=true");
        var database = admin.GetDatabase();
        var server = admin.GetServer("127.0.0.1", 16390);
        Assert.AreEqual(0, await server.DatabaseSizeAsync(), "The Redis fixture must start empty.");
        var previous = NativeConnectionGuard.AllowPrivateOverride;
        NativeConnectionGuard.AllowPrivateOverride = true;
        var keys = new List<RedisKey> { "user:1", "user:2", "user:3", "user:json", "queue:list", "queue:set", "queue:rank", "oasis/redis/x" };
        try
        {
            for (var index = 1; index <= 3; index++)
                await database.HashSetAsync($"user:{index}", new[] { new HashEntry("name", "n" + index) });
            await database.StringSetAsync("user:json", "{\"name\":\"Ada\",\"age\":36,\"active\":true,\"tags\":[1]}");
            await database.ListRightPushAsync("queue:list", new RedisValue[] { "a", "b" });
            await database.SetAddAsync("queue:set", new RedisValue[] { "z", "a" });
            await database.SortedSetAddAsync("queue:rank", "ada", 1.5);
            await database.StringSetAsync("oasis/redis/x", "internal");

            // Count writes on the server itself: a key that expires at once would not show in the keyspace.
            async Task<string> Writes() => string.Join(";", (await server.InfoAsync("commandstats")).SelectMany(group => group)
                .Where(stat => stat.Key is "cmdstat_set" or "cmdstat_setex" or "cmdstat_psetex" or "cmdstat_del")
                .Select(stat => stat.Key + "=" + stat.Value.Split(',')[0]).OrderBy(text => text, StringComparer.Ordinal));
            var writesBeforeReading = await Writes();

            var reader = Reader();
            Assert.AreEqual(Product + "OASIS", reader.NativeDataProviderType.ToString());
            var sources = await reader.ListNativeDataSourcesAsync(Connection());
            Assert.IsFalse(sources.IsError, sources.Message);
            CollectionAssert.AreEqual(new[] { "user:*", "queue:*" }, sources.Result.Select(source => source.Name).ToArray());

            var records = new List<NativeRecord>();
            string token = null!;
            do
            {
                var page = await reader.ReadNativeRecordsAsync("user:*", token, 2, Connection());
                Assert.IsFalse(page.IsError, page.Message);
                Assert.IsTrue(page.Result.Records.Count is > 0 and <= 2);
                records.AddRange(page.Result.Records);
                token = page.Result.ContinuationToken;
            } while (token != null);
            CollectionAssert.AreEqual(new[] { "user:1", "user:2", "user:3", "user:json" }, records.Select(record => record.NativeKey).ToArray());
            Assert.AreEqual("n1", records[0].Fields["name"]);
            Assert.AreEqual(36L, records[3].Fields["age"]);
            Assert.AreEqual(true, records[3].Fields["active"]);
            Assert.AreEqual("[1]", records[3].Fields["tags"]);

            var sourceConnection = Connection();
            Assert.AreEqual(reader.DescribeNativeConnection(sourceConnection), reader.DescribeVirtualQueryConnection(sourceConnection));
            var virtualResult = await reader.QueryNativeRecordsAsync("user:*",
                new[] { new KeyValuePair<string, object>("name", "Ada"), new KeyValuePair<string, object>("active", true) },
                new[] { "age" }, 1, sourceConnection);
            Assert.IsFalse(virtualResult.IsError, virtualResult.Message);
            var mapped = virtualResult.Result.Single();
            Assert.AreEqual(records[3].NativeKey, mapped.NativeKey);
            Assert.AreEqual(36L, mapped.Fields.Single().Value);

            var queues = await reader.ReadNativeRecordsAsync("queue:*", null!, 10, Connection());
            Assert.IsFalse(queues.IsError, queues.Message);
            var byKey = queues.Result.Records.ToDictionary(record => record.NativeKey, record => (string)record.Fields["value"]);
            Assert.AreEqual("[\"a\",\"b\"]", byKey["queue:list"]);
            Assert.AreEqual("[\"a\",\"z\"]", byKey["queue:set"]);
            Assert.AreEqual("[{\"member\":\"ada\",\"score\":\"1.5\"}]", byKey["queue:rank"]);
            Assert.AreEqual(keys.Count, await server.DatabaseSizeAsync(), "Reading changed the keyspace.");

            Assert.AreEqual(writesBeforeReading, await Writes(), "The reader sent a write command.");
            Assert.AreEqual("NATIVE_IMPORT_READ_FAILED", (await reader.ReadNativeRecordsAsync("other:*", null!, 5, Connection())).ErrorCode);
            var wrong = await reader.ListNativeDataSourcesAsync(Connection("not-the-password-123"));
            Assert.IsTrue(wrong.IsError);
            Assert.IsFalse(wrong.Message.Contains("not-the-password-123"));
            var own = Connection();
            own["patterns"] = "oasis/*";
            Assert.AreEqual("NATIVE_IMPORT_CONNECTION_REFUSED", (await reader.ListNativeDataSourcesAsync(own)).ErrorCode);
            Assert.AreEqual("NATIVE_IMPORT_CONNECTION_REFUSED", (await reader.ListNativeDataSourcesAsync()).ErrorCode);
            Assert.AreEqual("redis://127.0.0.1:16390/0", reader.DescribeNativeConnection(Connection()));

            NativeConnectionGuard.AllowPrivateOverride = false;
            var secured = Connection();
            secured.Remove("tls");
            var internalHost = await reader.ListNativeDataSourcesAsync(secured);
            Assert.AreEqual("NATIVE_IMPORT_CONNECTION_REFUSED", internalHost.ErrorCode);
            StringAssert.Contains(internalHost.Message, "not a public address");
        }
        finally
        {
            NativeConnectionGuard.AllowPrivateOverride = previous;
            await database.KeyDeleteAsync(keys.ToArray());
        }
    }
}
