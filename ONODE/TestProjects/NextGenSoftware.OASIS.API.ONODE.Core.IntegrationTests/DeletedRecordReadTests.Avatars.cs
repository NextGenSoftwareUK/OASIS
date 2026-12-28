using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.Providers.LocalFileOASIS;
using NextGenSoftware.OASIS.API.Providers.MongoDBOASIS;
using NextGenSoftware.OASIS.API.Providers.Neo4jOASIS;
using NextGenSoftware.OASIS.API.Providers.PostgreSQLOASIS;
using NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.API.ONODE.Core.IntegrationTests;

/// <summary>The same contract for avatars and avatar details.</summary>
public sealed partial class DeletedRecordReadTests
{
    [Theory]
    [InlineData("LocalFile")]
    [InlineData("SQLite")]
    [InlineData("MongoDB")]
    [InlineData("Neo4j")]
    [InlineData("PostgreSQL")]
    public async Task NoOrdinaryReadReturnsADeletedAvatarOrAvatarDetail(string providerName)
    {
        string folder = Directory.CreateTempSubdirectory("oasis-deleted-avatar-").FullName;
        var dna = new OASISDNA();
        dna.OASIS.HyperDriveMode = HyperDriveModes.Legacy;
        dna.OASIS.StorageProviders = new StorageProviderSettings { ProviderMethodCallTimeOutSeconds = 30 };
        dna.OASIS.Security ??= new SecuritySettings();
        try
        {
            IOASISStorageProvider store = providerName switch
            {
                "LocalFile" => new LocalFileOASIS(storageDirectory: folder),
                "SQLite" => new SQLLiteDBOASIS("Data Source=" + Path.Combine(folder, "reads.db")),
                "MongoDB" => new MongoDBOASIS(Env("MONGO_REPLICA_TEST_URI"), "OASISAPI_DEV", dna),
                "Neo4j" => new Neo4jOASIS(Env("NEO4J_TEST_URI"), "neo4j", Env("NEO4J_TEST_PASSWORD")),
                _ => new PostgreSQLOASIS(Env("POSTGRES_TEST_CONNECTION"))
            };
            var activated = await store.ActivateProviderAsync();
            Assert.False(activated.IsError, activated.Message);

            var providers = ProviderManager.Instance;
            providers.OASISDNA = dna;
            providers.IsAutoFailOverEnabled = providers.IsAutoReplicationEnabled = providers.IsAutoLoadBalanceEnabled = false;
            providers.UnRegisterProvider(store.ProviderType.Value);
            Assert.True(providers.RegisterProvider(store));
            Assert.False(providers.SetAndActivateCurrentStorageProvider(store).IsError);

            var avatars = new AvatarManager(store, dna);
            Guid id = Guid.NewGuid();
            string unique = id.ToString("N");
            string username = "deleted-" + unique, email = unique + "@example.invalid", password = "a-long-test-password";
            AvatarManager.LoggedInAvatar = new Avatar { Id = id };

            var saved = await store.SaveAvatarAsync(new Avatar
            {
                Id = id, Username = username, Email = email, IsActive = true, Verified = DateTime.UtcNow,
                Password = BCrypt.Net.BCrypt.HashPassword(password), AvatarType = new EnumValue<AvatarType>(AvatarType.User)
            });
            Assert.False(saved.IsError, saved.Message);
            var savedDetail = await store.SaveAvatarDetailAsync(new AvatarDetail { Id = id, Username = username, Email = email });
            Assert.False(savedDetail.IsError, savedDetail.Message);
            string? key = null;
            saved.Result.ProviderUniqueStorageKey?.TryGetValue(store.ProviderType.Value, out key);

            var leaks = new List<string>();
            async Task Probe(string phase)
            {
                void Seen(string read, bool found)
                {
                    if (phase == "before" && !found) leaks.Add("control: " + read + " did not find the live record");
                    if (phase == "after" && found) leaks.Add(read + " returned the deleted record");
                }
                Seen("avatar by id", (await avatars.LoadAvatarAsync(id)).Result?.Id == id);
                Seen("avatar by username", (await avatars.LoadAvatarAsync(username)).Result?.Id == id);
                Seen("avatar by email", (await avatars.LoadAvatarByEmailAsync(email)).Result?.Id == id);
                if (!string.IsNullOrEmpty(key))
                    Seen("avatar by provider key", (await avatars.LoadAvatarByProviderKeyForProviderAsync(key)).Result?.Id == id);
                Seen("avatar list", (await avatars.LoadAllAvatarsAsync()).Result?.Any(a => a.Id == id) == true);
                Seen("detail by id", (await avatars.LoadAvatarDetailAsync(id)).Result?.Id == id);
                Seen("detail by username", (await avatars.LoadAvatarDetailByUsernameAsync(username)).Result?.Id == id);
                Seen("detail by email", (await avatars.LoadAvatarDetailByEmailAsync(email)).Result?.Id == id);
                Seen("detail list", (await avatars.LoadAllAvatarDetailsAsync()).Result?.Any(a => a.Id == id) == true);
            }

            await Probe("before");
            var deleted = await avatars.DeleteAvatarAsync(id);
            Assert.False(deleted.IsError, deleted.Message + " " + deleted.DetailedMessage);
            // MongoDB and Neo4j delete an account and its detail together. Other stores may keep the detail, which is then deleted here.
            if ((await store.LoadAvatarDetailAsync(id)).Result is { IsDeleted: false })
            {
                leaks.Add("note: deleting the account left its detail in place");
                var deletedDetail = await avatars.DeleteAvatarDetailAsync(id);
                if (deletedDetail.IsError) leaks.Add("deleting the avatar detail failed: " + deletedDetail.Message);
            }
            await Probe("after");

            var stored = (await store.LoadAvatarAsync(id)).Result;
            if (stored?.Id != id) leaks.Add("the provider's load by id did not return the deleted avatar");
            else if (stored.DeletedDate == DateTime.MinValue) leaks.Add("the provider's load by id returned the avatar without its deleted mark");
            var storedDetail = (await store.LoadAvatarDetailAsync(id)).Result;
            if (storedDetail?.Id != id) leaks.Add("the provider's load by id did not return the deleted avatar detail");
            else if (storedDetail.DeletedDate == DateTime.MinValue) leaks.Add("the provider's load by id returned the detail without its deleted mark");
            if (string.IsNullOrEmpty(key)) leaks.Add("note: the provider set no provider key, so that read was not tried");

            // A second account: only its detail is deleted, so only the detail is hidden.
            Guid other = Guid.NewGuid();
            string otherName = "detail-" + other.ToString("N"), otherEmail = other.ToString("N") + "@example.invalid";
            Assert.False((await store.SaveAvatarAsync(new Avatar
            {
                Id = other, Username = otherName, Email = otherEmail, IsActive = true, Verified = DateTime.UtcNow,
                Password = BCrypt.Net.BCrypt.HashPassword(password), AvatarType = new EnumValue<AvatarType>(AvatarType.User)
            })).IsError);
            Assert.False((await store.SaveAvatarDetailAsync(new AvatarDetail { Id = other, Username = otherName, Email = otherEmail })).IsError);
            Assert.Equal(other, (await avatars.LoadAvatarDetailAsync(other)).Result?.Id);
            var onlyDetail = await avatars.DeleteAvatarDetailAsync(other);
            Assert.False(onlyDetail.IsError, onlyDetail.Message);
            if ((await avatars.LoadAvatarDetailAsync(other)).Result != null) leaks.Add("detail by id returned a detail deleted on its own");
            if ((await avatars.LoadAvatarDetailByUsernameAsync(otherName)).Result != null) leaks.Add("detail by username returned a detail deleted on its own");
            if ((await avatars.LoadAvatarDetailByEmailAsync(otherEmail)).Result != null) leaks.Add("detail by email returned a detail deleted on its own");
            if ((await avatars.LoadAllAvatarDetailsAsync()).Result?.Any(a => a.Id == other) == true) leaks.Add("detail list returned a detail deleted on its own");
            if ((await avatars.LoadAvatarAsync(other)).Result?.Id != other) leaks.Add("deleting only the detail also hid the avatar");

            Assert.True(leaks.All(l => l.StartsWith("note:", StringComparison.Ordinal)), providerName + ": " + string.Join("; ", leaks));
        }
        finally
        {
            try { Directory.Delete(folder, true); } catch (IOException) { /* SQLite may still hold the file */ }
        }
    }
}
