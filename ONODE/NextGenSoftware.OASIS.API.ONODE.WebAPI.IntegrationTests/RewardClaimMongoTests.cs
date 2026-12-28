using System.Net;
using System.Reflection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using MongoDB.Driver;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Controllers;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Models.Avatar;
using NextGenSoftware.OASIS.API.Providers.MongoDBOASIS;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.IntegrationTests;

using CoreAvatar = NextGenSoftware.OASIS.API.Core.Holons.Avatar;

/// <summary>
/// The real reward routes against a real MongoDB replica set (OASIS_MONGO_REPLICA_SET_CONNECTION), which live runs on.
/// Only ever point it at a throwaway server.
/// </summary>
public sealed class RewardClaimMongoTests
{
    private sealed record Store(MongoDBOASIS Provider, Guid AvatarId, Func<string, AvatarProfileController> Request)
    {
        public async Task<IAvatarDetail> LoadAsync()
        {
            var loaded = await Provider.LoadAvatarDetailAsync(AvatarId);
            Assert.False(loaded.IsError, loaded.Message);
            return loaded.Result;
        }
    }

    private static async Task WithStore(Func<Store, Task> test)
    {
        var connection = Environment.GetEnvironmentVariable("OASIS_MONGO_REPLICA_SET_CONNECTION");
        Assert.False(string.IsNullOrWhiteSpace(connection), "Set OASIS_MONGO_REPLICA_SET_CONNECTION to a throwaway replica set.");
        var field = typeof(Program).GetField("_avatarManager", BindingFlags.Static | BindingFlags.NonPublic)!;
        var previous = field.GetValue(null);
        var dna = new OASISDNA
        {
            OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS
            {
                HyperDriveMode = HyperDriveModes.V2,
                StorageProviders = new StorageProviderSettings { ProviderMethodCallTimeOutSeconds = 30 },
                Security = new SecuritySettings { SecretKey = "reward-test-secret-key-0123456789012", RecordIdKey = "reward-test-record-id-key-012345678" }
            }
        };
        var shared = ProviderManager.Instance;
        var sharedDna = shared.OASISDNA;
        shared.OASISDNA = dna;
        const string database = "OASISAPI_DEV";
        await new MongoClient(connection).DropDatabaseAsync(database);
        var provider = new MongoDBOASIS(connection, database, dna);
        try
        {
            var activation = await provider.ActivateProviderAsync();
            Assert.False(activation.IsError, activation.Message);
            var routing = new ProviderManager(null, dna)
                { IsAutoFailOverEnabled = false, IsAutoReplicationEnabled = false, IsAutoLoadBalanceEnabled = false };
            Assert.True(routing.RegisterProvider(provider));
            Assert.False(routing.SetAndActivateCurrentStorageProvider(provider).IsError);
            field.SetValue(null, Activator.CreateInstance(typeof(AvatarManager),
                BindingFlags.Instance | BindingFlags.NonPublic, null, new object[] { provider, dna, routing }, null));

            var avatarId = Guid.NewGuid();
            // Every account has an avatar as well as its detail, and an XP save reads both.
            var account = await provider.SaveAvatarAsync(new CoreAvatar
                { Id = avatarId, Username = "player", Email = "player@example.org", AvatarType = new EnumValue<AvatarType>(AvatarType.User) });
            Assert.False(account.IsError, account.Message);
            var seeded = await provider.SaveAvatarDetailAsync(new AvatarDetail
                { Id = avatarId, Username = "player", Email = "player@example.org", XP = 10, Inventory = new List<IInventoryItem>(), MetaData = new() });
            Assert.False(seeded.IsError, seeded.Message);

            AvatarProfileController Request(string key)
            {
                var context = new DefaultHttpContext();
                context.Items["Avatar"] = new CoreAvatar { Id = avatarId, AvatarType = new EnumValue<AvatarType>(AvatarType.User) };
                context.Request.Headers["Idempotency-Key"] = key;
                return new AvatarProfileController(null!, null!, null!) { ControllerContext = new ControllerContext { HttpContext = context } };
            }

            await test(new Store(provider, avatarId, Request));
        }
        finally
        {
            field.SetValue(null, previous);
            if (ReferenceEquals(shared.GetStorageProvider(ProviderType.MongoDBOASIS), provider))
                shared.UnRegisterProvider(provider);
            shared.OASISDNA = sharedDna;
            await new MongoClient(connection).DropDatabaseAsync(database);
        }
    }

    private static string NewKey() => Guid.NewGuid().ToString("D");
    private static AddXpRequest Five() => new() { Amount = 5 };

    [Theory]
    [InlineData(2)]
    [InlineData(10)]
    public Task DifferentRewardsAtOnceAllCount(int claims) => WithStore(async store =>
    {
        var replies = await Task.WhenAll(Enumerable.Range(0, claims)
            .Select(_ => Task.Run(() => store.Request(NewKey()).AddXp(Five()))));

        Assert.All(replies, reply => Assert.False(reply.Result.IsError, reply.Result.Message));
        Assert.Equal(10 + 5 * claims, (await store.LoadAsync()).XP);
    });

    [Theory]
    [InlineData(2)]
    [InlineData(10)]
    public Task OneRewardClaimedAtOnceIsPaidOnce(int claims) => WithStore(async store =>
    {
        var key = NewKey();
        var replies = await Task.WhenAll(Enumerable.Range(0, claims)
            .Select(_ => Task.Run(() => store.Request(key).AddXp(Five()))));

        Assert.All(replies, reply => Assert.False(reply.Result.IsError, reply.Result.Message));
        Assert.Equal(15, (await store.LoadAsync()).XP);
    });

    [Fact]
    public Task WhenTheWaitRunsOutThePlayerIsAskedToTryAgain() => WithStore(async store =>
    {
        var holds = new TaskCompletionSource();
        var mayEnd = new TaskCompletionSource();
        var holder = Program.AvatarManager.WithRewardClaimAsync(store.AvatarId,
            async () => { holds.SetResult(); await mayEnd.Task; return true; });
        await holds.Task.WaitAsync(TimeSpan.FromSeconds(30));

        var reply = await store.Request(NewKey()).AddXp(Five());

        Assert.True(reply.Result.IsError);
        Assert.Contains("Try again", reply.Result.Message);
        Assert.Equal(10, (await store.LoadAsync()).XP);
        mayEnd.SetResult();
        Assert.False((await holder).IsError);
    });

    [Fact]
    public Task AClaimWhoseHolderDiedIsTakenOverWhenItExpires() => WithStore(async store =>
    {
        var manager = Program.AvatarManager;
        typeof(AvatarManager).GetProperty("RewardClaimLifetime", BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(manager, TimeSpan.FromSeconds(1));
        var holds = new TaskCompletionSource();
        // Never completes and never releases: what a process that dies while holding the claim leaves behind.
        _ = manager.WithRewardClaimAsync(store.AvatarId,
            async () => { holds.SetResult(); await new TaskCompletionSource().Task; return true; });
        await holds.Task.WaitAsync(TimeSpan.FromSeconds(30));

        var reply = await store.Request(NewKey()).AddXp(Five());

        Assert.False(reply.Result.IsError, reply.Result.Message);
        Assert.Equal(15, (await store.LoadAsync()).XP);
    });
}
