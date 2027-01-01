using Microsoft.VisualStudio.TestTools.UnitTesting;
using MongoDB.Bson;
using MongoDB.Driver;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;

namespace NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.IntegrationTests;

/// <summary>Runs each indexed repository lookup on a real MongoDB with the profiler on and fails if any of them scanned a
/// whole Holon, Avatar or AvatarDetail collection. Lookups that read everything by design (all holons of every type,
/// metadata and wallet key searches) are not listed here.</summary>
[TestClass]
public sealed class MongoLookupIndexTests
{
    private const string DatabaseName = "oasis_lookup_index_test";

    [TestMethod]
    public async Task NoRepositoryLookupScansAWholeCollection()
    {
        var connection = Environment.GetEnvironmentVariable("OASIS_MONGO_CONFORMANCE_URI");
        Assert.IsFalse(string.IsNullOrWhiteSpace(connection), "Set OASIS_MONGO_CONFORMANCE_URI to a local MongoDB replica set.");
        Assert.IsTrue(MongoClientSettings.FromConnectionString(connection).Servers.All(server => server.Host is "127.0.0.1" or "localhost"),
            "This test drops its database and only runs against a loopback MongoDB.");

        var client = new MongoClient(connection);
        await client.DropDatabaseAsync(DatabaseName);
        var database = client.GetDatabase(DatabaseName);
        var provider = new MongoDBOASIS(connection!, DatabaseName);
        try
        {
            var active = await provider.ActivateProviderAsync();
            Assert.IsFalse(active.IsError, active.Message);

            var avatarId = Guid.NewGuid();
            var avatar = await provider.SaveAvatarAsync(new Avatar { Id = avatarId, Username = "lookup-user", Email = "lookup@example.test" });
            Assert.IsFalse(avatar.IsError, avatar.Message);
            var detail = await provider.SaveAvatarDetailAsync(new AvatarDetail { Id = avatarId, Username = "lookup-user", Email = "lookup@example.test" });
            Assert.IsFalse(detail.IsError, detail.Message);
            var parent = new Holon { Id = Guid.NewGuid(), Name = "parent", CreatedByAvatarId = avatarId };
            var parentSaved = await provider.SaveHolonAsync(parent, saveChildren: false);
            Assert.IsFalse(parentSaved.IsError, parentSaved.Message);
            var child = new Holon { Id = Guid.NewGuid(), Name = "child", ParentHolonId = parent.Id, CreatedByAvatarId = avatarId };
            var childSaved = await provider.SaveHolonAsync(child, saveChildren: false);
            Assert.IsFalse(childSaved.IsError, childSaved.Message);

            var scans = new List<string>();

            async Task Check(string name, string collection, Func<Task> lookup)
            {
                await database.RunCommandAsync<BsonDocument>("{profile:0}");
                await database.DropCollectionAsync("system.profile");
                await database.RunCommandAsync<BsonDocument>("{profile:2}");
                await lookup();
                await database.RunCommandAsync<BsonDocument>("{profile:0}");
                var entries = await database.GetCollection<BsonDocument>("system.profile")
                    .Find(FilterDefinition<BsonDocument>.Empty).ToListAsync();
                var planned = entries.Where(entry => entry.Contains("planSummary")).ToList();
                if (!planned.Any(entry => entry["ns"].AsString == DatabaseName + "." + collection))
                    scans.Add($"{name}: ran no query on {collection}, so nothing was checked");
                foreach (var entry in planned.Where(entry => entry["planSummary"].AsString.StartsWith("COLLSCAN", StringComparison.Ordinal)))
                {
                    var target = entry["ns"].AsString[(DatabaseName.Length + 1)..];
                    if (target is "Holon" or "Avatar" or "AvatarDetail")
                        scans.Add($"{name}: scanned {target} {entry.GetValue("command", new BsonDocument())}");
                }
            }

            await Check("holon by id", "Holon", () => provider.LoadHolonAsync(parent.Id, loadChildren: false));
            await Check("holon by provider key", "Holon", () => provider.LoadHolonAsync(
                parentSaved.Result.ProviderUniqueStorageKey[ProviderType.MongoDBOASIS], loadChildren: false));
            await Check("children of a parent", "Holon", () => provider.LoadHolonsForParentAsync(parent.Id, loadChildren: false));
            await Check("children of a parent by type", "Holon", () => provider.LoadHolonsForParentAsync(parent.Id, HolonType.Holon, loadChildren: false));
            await Check("all holons of a type", "Holon", () => provider.LoadAllHolonsAsync(HolonType.Holon, loadChildren: false));
            await Check("holons of an avatar", "Holon", () => provider.LoadAllHolonsAsync(avatarId, loadChildren: false));
            await Check("holon update", "Holon", () => provider.SaveHolonAsync(childSaved.Result, saveChildren: false));

            await Check("avatar by id", "Avatar", () => provider.LoadAvatarAsync(avatarId));
            await Check("avatar by username", "Avatar", () => provider.LoadAvatarByUsernameAsync("lookup-user"));
            await Check("avatar by email", "Avatar", () => provider.LoadAvatarByEmailAsync("lookup@example.test"));
            await Check("avatar by provider key", "Avatar", () => provider.LoadAvatarByProviderKeyAsync(avatar.Result.ProviderUniqueStorageKey[ProviderType.MongoDBOASIS]));
            await Check("avatar by verification token", "Avatar", () => provider.LoadAvatarByVerificationTokenAsync("absent-token"));
            await Check("avatar by reset token", "Avatar", () => provider.LoadAvatarByResetTokenAsync("absent-token"));
            await Check("avatar by refresh token", "Avatar", () => provider.LoadAvatarByRefreshTokenAsync("absent-token"));
            await Check("avatar detail by id", "AvatarDetail", () => provider.LoadAvatarDetailAsync(avatarId));
            await Check("avatar detail by username", "AvatarDetail", () => provider.LoadAvatarDetailByUsernameAsync("lookup-user"));
            await Check("avatar detail by email", "AvatarDetail", () => provider.LoadAvatarDetailByEmailAsync("lookup@example.test"));

            await Check("holon delete", "Holon", () => provider.DeleteHolonAsync(child.Id));
            var remaining = await provider.LoadHolonsForParentAsync(parent.Id, loadChildren: false);
            Assert.IsFalse(remaining.IsError, remaining.Message);
            Assert.AreEqual(0, remaining.Result.Count(), "A soft-deleted child must not be listed.");
            await Check("avatar delete by email", "Avatar", () => provider.DeleteAvatarByEmailAsync("lookup@example.test"));

            Assert.AreEqual(0, scans.Count, string.Join(Environment.NewLine, scans));
        }
        finally
        {
            await provider.DeActivateProviderAsync();
            await client.DropDatabaseAsync(DatabaseName);
        }
    }
}
