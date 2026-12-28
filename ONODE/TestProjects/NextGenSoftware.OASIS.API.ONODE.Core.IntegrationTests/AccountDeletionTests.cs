using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.Providers.LocalFileOASIS;
using NextGenSoftware.OASIS.API.Providers.MongoDBOASIS;
using NextGenSoftware.OASIS.API.Providers.Neo4jOASIS;
using NextGenSoftware.OASIS.API.Providers.PostgreSQLOASIS;
using NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.API.ONODE.Core.IntegrationTests;

/// <summary>
/// Deleting an account finishes whatever state its detail is in: live, already deleted, or missing. Run on real stores, and the test fails
/// if a store is not configured.
/// </summary>
public sealed class AccountDeletionTests
{
    private const string Live = "a live detail", Deleted = "a detail deleted on its own", Missing = "no detail";

    [Theory]
    [InlineData("LocalFile", true)] [InlineData("LocalFile", false)]
    [InlineData("SQLite", true)] [InlineData("SQLite", false)]
    [InlineData("MongoDB", true)] [InlineData("MongoDB", false)]
    [InlineData("Neo4j", true)] [InlineData("Neo4j", false)]
    [InlineData("PostgreSQL", true)] [InlineData("PostgreSQL", false)]
    public Task DeletingAnAccountFinishesWhateverStateItsDetailIsIn(string storeName, bool async) => WithStoreAsync(storeName, async (store, avatars) =>
    {
        var problems = new List<string>();
        foreach (var state in new[] { Live, Deleted, Missing })
        foreach (var by in new[] { "id", "username", "email" })
        {
            string where = $"{state}, by {by}: ";
            var account = await SaveAccountAsync(store, state);
            var before = DateTime.UtcNow.AddSeconds(-1);
            var result = (by, async) switch
            {
                ("id", true) => await avatars.DeleteAvatarAsync(account.Id),
                ("id", false) => avatars.DeleteAvatar(account.Id),
                ("username", true) => await avatars.DeleteAvatarByUsernameAsync(account.Username),
                ("username", false) => avatars.DeleteAvatarByUsername(account.Username),
                (_, true) => await avatars.DeleteAvatarByEmailAsync(account.Email),
                _ => avatars.DeleteAvatarByEmail(account.Email)
            };
            if (result.IsError || !result.Result) problems.Add(where + "not deleted: " + result.Message + " " + result.DetailedMessage);
            if ((await avatars.LoadAvatarAsync(account.Id)).Result != null) problems.Add(where + "the account still loads");
            if ((await avatars.LoadAvatarDetailAsync(account.Id)).Result != null) problems.Add(where + "the detail still loads");
            CheckStored(problems, where, before, (await store.LoadAvatarAsync(account.Id)).Result, (await store.LoadAvatarDetailAsync(account.Id)).Result, state);
        }
        Assert.True(problems.Count == 0, storeName + ": " + string.Join("; ", problems));
    });

    /// <summary>A copy of the account in another store takes the same deletion, whatever state its own detail is in.</summary>
    [Theory]
    [InlineData("SQLite")]
    [InlineData("MongoDB")]
    [InlineData("Neo4j")]
    public Task ACopiedDeletionFinishesWhateverStateTheDetailIsIn(string storeName) => WithStoreAsync(storeName, async (store, _) =>
    {
        var copies = Assert.IsAssignableFrom<IAvatarTombstoneStorageProvider>(store);
        foreach (var state in new[] { Live, Deleted, Missing })
        foreach (var async in new[] { true, false })
        {
            var account = await SaveAccountAsync(store, state);
            var deletion = new AvatarTombstone(account.Id, new DateTime(2026, 12, 1, 2, 3, 4, DateTimeKind.Utc), Guid.NewGuid());
            var applied = async ? await copies.ApplyAvatarTombstoneAsync(deletion) : copies.ApplyAvatarTombstone(deletion);
            Assert.True(!applied.IsError && applied.Result, state + ": " + applied.Message);
            Assert.Equal(deletion.DeletedAtUtc, (await store.LoadAvatarAsync(account.Id)).Result.DeletedDate);
            var detail = (await store.LoadAvatarDetailAsync(account.Id)).Result;
            if (state == Missing) Assert.Null(detail);
            else Assert.Equal(deletion.DeletedAtUtc, detail.DeletedDate);

            // The account itself can still conflict: a different deletion time is refused.
            var other = await copies.ApplyAvatarTombstoneAsync(new AvatarTombstone(account.Id, deletion.DeletedAtUtc.AddSeconds(1), deletion.DeletedByAvatarId));
            Assert.True(other.IsError);
            Assert.Equal(StorageLifecycleConflictException.ErrorCode, other.ErrorCode);
        }
    });

    /// <summary>LocalFile deletes the two records one after the other, so a delete can stop in between. Deleting again finishes it.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task DeletingAgainFinishesADetailThatWasLeftBehind(bool async) => WithStoreAsync("LocalFile", async (store, avatars) =>
    {
        var account = await SaveAccountAsync(store, Live);
        Assert.True((await store.DeleteAvatarAsync(account.Id)).Result);
        var deletedAt = (await store.LoadAvatarAsync(account.Id)).Result.DeletedDate;
        Assert.Equal(DateTime.MinValue, (await store.LoadAvatarDetailAsync(account.Id)).Result.DeletedDate);

        var again = async ? await avatars.DeleteAvatarAsync(account.Id) : avatars.DeleteAvatar(account.Id);
        Assert.True(!again.IsError && again.Result, again.Message);
        Assert.NotEqual(DateTime.MinValue, (await store.LoadAvatarDetailAsync(account.Id)).Result.DeletedDate);
        Assert.Equal(deletedAt, (await store.LoadAvatarAsync(account.Id)).Result.DeletedDate);

        // With nothing left to finish, the account is reported as already deleted.
        var third = async ? await avatars.DeleteAvatarAsync(account.Id) : avatars.DeleteAvatar(account.Id);
        Assert.True(third.IsError);
        Assert.Contains("already soft deleted", third.Message);
    });

    private static void CheckStored(List<string> problems, string where, DateTime before, IAvatar? avatar, IAvatarDetail? detail, string state)
    {
        // PostgreSQL does not return a deleted record by id, so there is nothing more to compare there.
        if (avatar != null && avatar.DeletedDate.ToUniversalTime() < before) problems.Add(where + "the account has no deletion time");
        if (state == Missing && detail != null) problems.Add(where + "a detail appeared");
        if (detail == null) return;
        if (detail.DeletedDate == DateTime.MinValue) problems.Add(where + "the detail has no deletion time");
        if (detail.IsActive) problems.Add(where + "the detail is still active");
    }

    private static async Task<Avatar> SaveAccountAsync(IOASISStorageProvider store, string state)
    {
        var id = Guid.NewGuid();
        var account = new Avatar
        {
            Id = id, Username = "account-" + id.ToString("N"), Email = id.ToString("N") + "@example.invalid", IsActive = true, Verified = DateTime.UtcNow,
            AvatarType = new EnumValue<AvatarType>(AvatarType.User)
        };
        AvatarManager.LoggedInAvatar = account;
        var saved = await store.SaveAvatarAsync(account);
        Assert.False(saved.IsError, saved.Message);
        if (state == Missing) return account;
        var detail = await store.SaveAvatarDetailAsync(new AvatarDetail { Id = id, Username = account.Username, Email = account.Email, IsActive = true });
        Assert.False(detail.IsError, detail.Message);
        if (state == Deleted)
        {
            var deleted = await store.DeleteAvatarDetailAsync(id);
            Assert.False(deleted.IsError, deleted.Message);
        }
        return account;
    }

    private static async Task WithStoreAsync(string name, Func<IOASISStorageProvider, AvatarManager, Task> test)
    {
        string folder = Directory.CreateTempSubdirectory("oasis-account-deletion-").FullName;
        var dna = new OASISDNA();
        dna.OASIS.HyperDriveMode = HyperDriveModes.Legacy;
        dna.OASIS.StorageProviders = new StorageProviderSettings { ProviderMethodCallTimeOutSeconds = 30 };
        dna.OASIS.Security ??= new SecuritySettings();
        try
        {
            IOASISStorageProvider store = name switch
            {
                "LocalFile" => new LocalFileOASIS(storageDirectory: folder),
                "SQLite" => new SQLLiteDBOASIS("Data Source=" + Path.Combine(folder, "accounts.db")),
                "MongoDB" => new MongoDBOASIS(Setting("MONGO_REPLICA_TEST_URI"), "OASISAPI_DEV", dna),
                "Neo4j" => new Neo4jOASIS(Setting("NEO4J_TEST_URI"), "neo4j", Setting("NEO4J_TEST_PASSWORD")),
                _ => new PostgreSQLOASIS(Setting("POSTGRES_TEST_CONNECTION"))
            };
            var activated = await store.ActivateProviderAsync();
            Assert.False(activated.IsError, activated.Message);
            var providers = ProviderManager.Instance;
            providers.OASISDNA = dna;
            providers.IsAutoFailOverEnabled = providers.IsAutoReplicationEnabled = providers.IsAutoLoadBalanceEnabled = false;
            providers.UnRegisterProvider(store.ProviderType.Value);
            Assert.True(providers.RegisterProvider(store));
            Assert.False(providers.SetAndActivateCurrentStorageProvider(store).IsError);
            await test(store, new AvatarManager(store, dna));
        }
        finally
        {
            try { Directory.Delete(folder, true); } catch (IOException) { /* SQLite may still hold the file */ }
        }
    }

    private static string Setting(string name) => Environment.GetEnvironmentVariable(name)
        ?? throw new InvalidOperationException(name + " is not set. This test needs the real store.");
}
