using System.Security.Cryptography;
using System.Text;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.API.Core.Holons;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.Providers.TestSupport;
using StackExchange.Redis;

namespace NextGenSoftware.OASIS.API.Providers.GarnetOASIS.IntegrationTests;

[TestClass, DoNotParallelize]
public class GarnetOASISIntegrationTests
{
    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task SharedStorageLifecycle(bool synchronous)
    {
        var root = Environment.GetEnvironmentVariable("OASIS_GARNET_LIFECYCLE_REPORT_ROOT");
        if (string.IsNullOrWhiteSpace(root))
            Assert.Fail("Not run: Explicitly configure a dedicated Garnet instance and report directory.");

        var connection = Environment.GetEnvironmentVariable("GARNET_CONN");
        Assert.IsFalse(string.IsNullOrWhiteSpace(connection), "Configure the dedicated Garnet endpoint.");
        var options = ConfigurationOptions.Parse(connection!);
        Assert.AreEqual(1, options.EndPoints.Count, "Use one dedicated Garnet endpoint.");
        options.AllowAdmin = true;
        Directory.CreateDirectory(root!);
        using var lease = new FileStream(Path.Combine(root!, "environment.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        var directory = Path.Combine(root!, synchronous ? "sync" : "async");
        Assert.IsFalse(Directory.Exists(directory), "Preserve prior fixture evidence.");

        using var native = await ConnectionMultiplexer.ConnectAsync(options);
        var server = native.GetServer(options.EndPoints[0]);
        var info = await server.InfoAsync("server");
        Assert.IsTrue(info.SelectMany(group => group).Any(pair => pair.Key == "garnet_version"),
            "The endpoint must identify itself as Garnet.");

        var database = native.GetDatabase().Database;
        Assert.AreEqual(0L, await server.DatabaseSizeAsync(database), "Use an empty dedicated database.");

        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "report.json");
        async Task Checkpoint(CoreStorageConformance.Report report)
        {
            var pending = path + ".pending";
            await using (var stream = new FileStream(pending, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                await JsonSerializer.SerializeAsync(stream, report);
                stream.Flush(flushToDisk: true);
            }
            File.Move(pending, path, overwrite: true);
        }

        var provider = new GarnetOASIS(connection!);
        var result = await CoreStorageConformance.RunAsync(provider, nameof(GarnetOASIS), "native", synchronous, Checkpoint,
            (id, sync) => sync ? Task.FromResult(provider.DeleteHolonSoft(id, false)) : provider.DeleteHolonSoftAsync(id, false),
            expectedDefaultDeletion: "soft");
        Assert.IsTrue(result.Succeeded, $"{result.CurrentCase}: {result.FailureType} {result.FailureContract}");
        Assert.IsTrue(result.FixtureCleanupComplete);
        Assert.AreEqual(0L, await server.DatabaseSizeAsync(database), "The dedicated database must be empty after cleanup.");
        Assert.AreEqual(CoreStorageConformance.ChecksPerMode, result.Passed.Count);
        // HyperDrive end to end on this provider: replication, load balancing and failover against a SQLite peer.
        var hyperDrive = await NextGenSoftware.OASIS.Providers.TestSupport.HyperDriveFeatureConformance.RunAsync(provider, provider.ProviderType.Value, "native", async id => { var purged = await provider.DeleteHolonSoftAsync(id, false); if (purged.IsError || !purged.Result) System.Console.WriteLine($"HYPERDRIVE_CLEANUP|purge {id}|{purged.Message}"); });
        if (!hyperDrive.Succeeded && System.Environment.GetEnvironmentVariable("OASIS_HYPERDRIVE_STRICT") == "1") throw new System.InvalidOperationException($"HyperDrive features: {hyperDrive.CurrentCase}: {hyperDrive.FailureType} {hyperDrive.FailureContract}; {hyperDrive.Passed.Count} checks passed.");
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task RemoveOwnedTombstoneAndAvatarDetail(bool synchronous)
    {
        var root = Environment.GetEnvironmentVariable("OASIS_GARNET_LIFECYCLE_REPORT_ROOT");
        if (string.IsNullOrWhiteSpace(root))
            Assert.Fail("Not run: Configure a dedicated Garnet fixture and report directory.");

        var connection = Environment.GetEnvironmentVariable("GARNET_CONN");
        Assert.IsFalse(string.IsNullOrWhiteSpace(connection));
        var options = ConfigurationOptions.Parse(connection!);
        Assert.AreEqual(1, options.EndPoints.Count);
        options.AllowAdmin = true;
        using var native = await ConnectionMultiplexer.ConnectAsync(options);
        var server = native.GetServer(options.EndPoints[0]);
        var info = await server.InfoAsync("server");
        Assert.IsTrue(info.SelectMany(group => group).Any(pair => pair.Key == "garnet_version"));
        var database = native.GetDatabase(options.DefaultDatabase ?? 0);
        Assert.AreEqual(0L, await server.DatabaseSizeAsync(database.Database));

        var id = Guid.NewGuid();
        var holonId = Guid.NewGuid();
        var marker = "garnet-cleanup-" + id.ToString("N");
        var path = Path.Combine(root!, synchronous ? "cleanup-sync.json" : "cleanup-async.json");
        await using var journal = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
        await JsonSerializer.SerializeAsync(journal, new { id, holonId, synchronous });
        journal.Flush(flushToDisk: true);

        var provider = new GarnetOASIS(connection!);
        var activation = await provider.ActivateProviderAsync();
        Assert.IsFalse(activation.IsError, activation.Message);
        Assert.IsTrue((await provider.SaveAvatarAsync(new Avatar { Id = id, Username = marker, Email = marker + "@example.invalid" })).IsSaved);
        Assert.IsTrue((await provider.SaveAvatarDetailAsync(new AvatarDetail { Id = id, Username = marker, Email = marker + "@example.invalid" })).IsSaved);
        Assert.IsTrue((await provider.SaveHolonAsync(new Holon { Id = holonId, Name = marker, CreatedByAvatarId = id }, saveChildren: false)).IsSaved);

        var soft = synchronous ? provider.DeleteHolon(holonId) : await provider.DeleteHolonAsync(holonId);
        Assert.IsTrue(soft.IsDeleted);
        var hard = synchronous ? provider.DeleteHolonSoft(holonId, false) : await provider.DeleteHolonSoftAsync(holonId, false);
        Assert.IsTrue(!hard.IsError && hard.Result && hard.IsDeleted);
        var missing = synchronous ? provider.LoadHolon(holonId, loadChildren: false) : await provider.LoadHolonAsync(holonId, loadChildren: false);
        Assert.IsNull(missing.Result);
        Assert.IsFalse(missing.IsLoaded);
        var rows = synchronous ? provider.LoadAllHolons(loadChildren: false) : await provider.LoadAllHolonsAsync(loadChildren: false);
        Assert.IsFalse(rows.IsError, rows.Message);
        Assert.IsFalse(rows.Result.Any(row => row.Id == holonId));

        var removed = synchronous ? provider.DeleteAvatar(id, false) : await provider.DeleteAvatarAsync(id, false);
        Assert.IsTrue(!removed.IsError && removed.Result && removed.IsDeleted);
        var avatar = synchronous ? provider.LoadAvatar(id) : await provider.LoadAvatarAsync(id);
        var detail = synchronous ? provider.LoadAvatarDetail(id) : await provider.LoadAvatarDetailAsync(id);
        Assert.IsNull(avatar.Result);
        Assert.IsNull(detail.Result);
        Assert.IsFalse(avatar.IsLoaded || detail.IsLoaded);
        var inactive = synchronous ? provider.DeActivateProvider() : await provider.DeActivateProviderAsync();
        Assert.IsTrue(!inactive.IsError && inactive.Result);
        Assert.AreEqual(0L, await server.DatabaseSizeAsync(database.Database));
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task DeleteRemainingLifecycleFixtures(bool synchronous)
    {
        var root = Environment.GetEnvironmentVariable("OASIS_GARNET_LIFECYCLE_REPORT_ROOT");
        if (string.IsNullOrWhiteSpace(root))
            Assert.Fail("Not run: Configure a dedicated Garnet fixture and report directory.");

        var connection = Environment.GetEnvironmentVariable("GARNET_CONN");
        Assert.IsFalse(string.IsNullOrWhiteSpace(connection));
        var options = ConfigurationOptions.Parse(connection!);
        Assert.AreEqual(1, options.EndPoints.Count);
        options.AllowAdmin = true;
        using var native = await ConnectionMultiplexer.ConnectAsync(options);
        var server = native.GetServer(options.EndPoints[0]);
        var info = await server.InfoAsync("server");
        Assert.IsTrue(info.SelectMany(group => group).Any(pair => pair.Key == "garnet_version"));
        var database = native.GetDatabase(options.DefaultDatabase ?? 0);
        Assert.AreEqual(0L, await server.DatabaseSizeAsync(database.Database));

        var ownerId = Guid.NewGuid();
        var rootHolon = new Holon { Id = Guid.NewGuid(), Name = "cleanup-root", CreatedByAvatarId = ownerId };
        var imported = new Holon { Id = Guid.NewGuid(), Name = "cleanup-import", CreatedByAvatarId = ownerId };
        var batch = Enumerable.Range(0, 2)
            .Select(_ => (IHolon)new Holon { Id = Guid.NewGuid(), Name = "cleanup-batch", CreatedByAvatarId = ownerId, MetaData = null })
            .ToArray();
        var fixtures = new IHolon[] { rootHolon, imported }.Concat(batch).ToArray();
        var path = Path.Combine(root!, synchronous ? "remaining-sync.json" : "remaining-async.json");
        await using var journal = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
        await JsonSerializer.SerializeAsync(journal, new { ownerId, ids = fixtures.Select(holon => holon.Id), synchronous });
        journal.Flush(flushToDisk: true);

        var provider = new GarnetOASIS(connection!);
        Assert.IsTrue((await provider.ActivateProviderAsync()).Result);
        try
        {
            Assert.IsTrue((await provider.SaveHolonAsync(rootHolon, saveChildren: false)).IsSaved);
            Assert.IsTrue((await provider.ImportAsync(new IHolon[] { imported })).IsSaved);
            Assert.AreEqual(2, (await provider.SaveHolonsAsync(batch, saveChildren: false)).SavedCount);

            foreach (var fixture in fixtures)
            {
                var id = fixture.Id;
                var deleted = synchronous ? provider.DeleteHolon(id) : await provider.DeleteHolonAsync(id);
                Assert.IsTrue(!deleted.IsError && deleted.IsDeleted && deleted.DeletedCount == 1);
                var point = synchronous ? provider.LoadHolon(id, loadChildren: false) : await provider.LoadHolonAsync(id, loadChildren: false);
                Assert.IsTrue(!point.IsError && point.IsLoaded && point.LoadedCount == 1);
                Assert.AreEqual(id, point.Result.Id);
                Assert.AreEqual(ownerId, point.Result.CreatedByAvatarId);
                Assert.AreEqual(fixture.Name, point.Result.Name);
                Assert.IsTrue(point.Result.IsDeleted && point.Result.DeletedDate != DateTime.MinValue);
                var softRows = synchronous ? provider.LoadAllHolons(loadChildren: false) : await provider.LoadAllHolonsAsync(loadChildren: false);
                Assert.IsFalse(softRows.IsError, softRows.Message);
                var tombstones = softRows.Result.Where(row => row.Id == id).ToArray();
                Assert.IsTrue(tombstones.Length <= 1 && tombstones.All(row =>
                    row.IsDeleted && row.DeletedDate != DateTime.MinValue && row.CreatedByAvatarId == ownerId && row.Name == fixture.Name));

                var hard = synchronous ? provider.DeleteHolonSoft(id, false) : await provider.DeleteHolonSoftAsync(id, false);
                Assert.IsTrue(!hard.IsError && hard.Result && hard.IsDeleted);
                var missing = synchronous ? provider.LoadHolon(id, loadChildren: false) : await provider.LoadHolonAsync(id, loadChildren: false);
                Assert.IsNull(missing.Result);
                Assert.IsFalse(missing.IsLoaded);
                Assert.AreEqual(0, missing.LoadedCount);
                Assert.IsTrue(!missing.IsError || missing.ErrorCode == OASISResultErrorCodes.RecordNotFound);
                var remaining = synchronous ? provider.LoadAllHolons(loadChildren: false) : await provider.LoadAllHolonsAsync(loadChildren: false);
                Assert.IsFalse(remaining.IsError, remaining.Message);
                Assert.IsFalse(remaining.Result.Any(row => row.Id == id));
            }
            Assert.AreEqual(0L, await server.DatabaseSizeAsync(database.Database));
        }
        finally
        {
            await provider.DeActivateProviderAsync();
        }
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task HardDeleteChildRemovesNativeRelationshipIndex(bool synchronous)
    {
        var root = Environment.GetEnvironmentVariable("OASIS_GARNET_CHILD_CLEANUP_REPORT_ROOT");
        if (string.IsNullOrWhiteSpace(root))
            Assert.Fail("Not run: Explicitly configure a disposable Garnet instance and a fresh report directory.");

        var connection = Environment.GetEnvironmentVariable("GARNET_CONN");
        Assert.IsFalse(string.IsNullOrWhiteSpace(connection));
        var options = ConfigurationOptions.Parse(connection!);
        Assert.AreEqual(1, options.EndPoints.Count);
        options.AllowAdmin = true;
        using var native = await ConnectionMultiplexer.ConnectAsync(options);
        var server = native.GetServer(options.EndPoints[0]);
        var info = await server.InfoAsync("server");
        Assert.IsTrue(info.SelectMany(group => group).Any(pair => pair.Key == "garnet_version"));
        var database = native.GetDatabase();
        Assert.AreEqual(1L, (long)await database.ScriptEvaluateAsync("return 1"),
            "The dedicated Garnet fixture must enable Lua before any writes.");
        Assert.AreEqual(0L, await server.DatabaseSizeAsync(database.Database));

        var ownerId = Guid.NewGuid();
        var parent = new Holon { Id = Guid.NewGuid(), Name = "retained-parent", CreatedByAvatarId = ownerId };
        var child = new Holon { Id = Guid.NewGuid(), Name = "removed-child", CreatedByAvatarId = ownerId };
        parent.Children.Add(child);
        var logicalKey = $"oasis/garnet/holon-parent/{parent.Id:N}/{child.Id:N}";
        var fixtureKey = Convert.FromBase64String(Environment.GetEnvironmentVariable(GarnetOASIS.StorageKeyEnvironmentVariable)!);
        var indexKey = HMACSHA256.HashData(fixtureKey, Encoding.UTF8.GetBytes("OASIS private storage index v1"));
        var relationshipKey = "oasis/private/v1/" +
            Convert.ToHexString(HMACSHA256.HashData(indexKey, Encoding.UTF8.GetBytes(logicalKey))).ToLowerInvariant();
        CryptographicOperations.ZeroMemory(fixtureKey);
        CryptographicOperations.ZeroMemory(indexKey);
        Directory.CreateDirectory(root!);
        await using var journal = new FileStream(Path.Combine(root!, synchronous ? "sync.json" : "async.json"),
            FileMode.CreateNew, FileAccess.Write, FileShare.Read);
        await JsonSerializer.SerializeAsync(journal, new { parent.Id, childId = child.Id, relationshipKey });
        journal.Flush(flushToDisk: true);

        var provider = new GarnetOASIS(connection!);
        Assert.IsTrue((await provider.ActivateProviderAsync()).Result);
        try
        {
            Assert.IsTrue((await provider.SaveHolonAsync(parent, continueOnError: false)).IsSaved);
            Assert.IsTrue(await database.KeyExistsAsync(relationshipKey));
            var deleted = synchronous ? provider.DeleteHolon(child.Id) : await provider.DeleteHolonAsync(child.Id);
            Assert.IsTrue(!deleted.IsError && deleted.IsDeleted && deleted.DeletedCount == 1, deleted.Message);
            var hard = synchronous ? provider.DeleteHolonSoft(child.Id, false) : await provider.DeleteHolonSoftAsync(child.Id, false);
            Assert.IsTrue(!hard.IsError && hard.Result && hard.IsDeleted, hard.Message);
            Assert.IsFalse(await database.KeyExistsAsync(relationshipKey));
            var missing = await provider.LoadHolonAsync(child.Id, loadChildren: false);
            Assert.AreEqual(OASISResultErrorCodes.RecordNotFound, missing.ErrorCode);
            Assert.AreEqual(parent.Name, (await provider.LoadHolonAsync(parent.Id, loadChildren: false)).Result?.Name);
            Assert.IsTrue((await provider.DeleteHolonSoftAsync(parent.Id, false)).Result);
            Assert.AreEqual(0L, await server.DatabaseSizeAsync(database.Database));
        }
        finally
        {
            await provider.DeActivateProviderAsync();
        }
    }
}
