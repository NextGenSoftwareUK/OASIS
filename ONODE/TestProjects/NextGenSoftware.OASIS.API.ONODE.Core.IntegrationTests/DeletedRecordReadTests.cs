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

namespace NextGenSoftware.OASIS.API.ONODE.Core.IntegrationTests;

/// <summary>Deleted records behave the same on every provider: the provider's load by id returns the record with its
/// deleted mark, and no ordinary HolonManager read returns it. The failure lists every read that differs.</summary>
public sealed partial class DeletedRecordReadTests
{
    private static string Env(string name) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } value ? value
        : throw new InvalidOperationException(name + " is required (a disposable local engine).");

    [Theory]
    [InlineData("LocalFile")]
    [InlineData("SQLite")]
    [InlineData("MongoDB")]
    [InlineData("Neo4j")]
    [InlineData("PostgreSQL")]
    public async Task NoOrdinaryReadReturnsADeletedHolon(string providerName)
    {
        string folder = Directory.CreateTempSubdirectory("oasis-deleted-reads-").FullName;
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

            var holons = new HolonManager(null, dna, providers);
            var owner = Guid.NewGuid();
            AvatarManager.LoggedInAvatar = new Avatar { Id = owner };
            var parent = new Holon { Name = "Parent " + Guid.NewGuid().ToString("N"), CreatedByAvatarId = owner };
            var savedParent = await holons.SaveHolonAsync(parent);
            Assert.False(savedParent.IsError, savedParent.Message);
            string name = "Child " + Guid.NewGuid().ToString("N");
            var child = new Holon { Name = name, ParentHolonId = savedParent.Result.Id, CreatedByAvatarId = owner };
            var saved = await holons.SaveHolonAsync(child);
            Assert.False(saved.IsError, saved.Message);
            Guid id = saved.Result.Id, parentId = savedParent.Result.Id;
            saved.Result.ProviderUniqueStorageKey.TryGetValue(store.ProviderType.Value, out string? key);

            var leaks = new List<string>();
            async Task Probe(string phase)
            {
                void Seen(string read, bool found)
                {
                    if (phase == "before" && !found) leaks.Add("control: " + read + " did not find the live holon");
                    if (phase == "after" && found) leaks.Add(read + " returned the deleted holon");
                }
                Seen("load by id", (await holons.LoadHolonAsync(id)).Result?.Id == id);
                if (!string.IsNullOrEmpty(key))
                    Seen("load by provider key", (await holons.LoadHolonAsync(key)).Result?.Id == id);
                var children = await holons.LoadHolonsForParentAsync(parentId, avatarId: owner);
                Seen("load by parent", children.Result?.Any(h => h.Id == id) == true);
                var all = await holons.LoadAllHolonsAsync(avatarId: owner);
                if (phase == "before")
                    leaks.Add($"note: parent read error={children.IsError} count={children.Result?.Count() ?? -1} '{children.Message}'; list error={all.IsError} count={all.Result?.Count() ?? -1} '{all.Message}'");
                Seen("list", all.Result?.Any(h => h.Id == id) == true);
                Seen("search", (await holons.SearchHolonsAsync(name, owner, searchOnlyForCurrentAvatar: false)).Result?.Any(h => h.Id == id) == true);
            }

            await Probe("before");
            var deleted = await holons.DeleteHolonAsync(id, owner);
            Assert.False(deleted.IsError, deleted.Message);
            await Probe("after");
            var stored = (await store.LoadHolonAsync(id)).Result;
            if (stored?.Id != id) leaks.Add("the provider's load by id did not return the deleted record");
            else if (stored.DeletedDate == DateTime.MinValue) leaks.Add("the provider's load by id returned it without its deleted mark");
            if (string.IsNullOrEmpty(key)) leaks.Add("note: the provider set no provider key, so that read was not tried");

            Assert.True(leaks.All(l => l.StartsWith("note:", StringComparison.Ordinal)), providerName + ": " + string.Join("; ", leaks));
        }
        finally
        {
            try { Directory.Delete(folder, true); } catch (IOException) { /* SQLite may still hold the file */ }
        }
    }
}
