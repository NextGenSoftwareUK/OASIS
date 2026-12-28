using System.Net;
using System.Reflection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Managers.OASISHyperDrive.Synchronization;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.API.Core.Objects.NFT;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Controllers;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Models.Avatar;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.HyperDrive;
using NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

using CoreAvatar = NextGenSoftware.OASIS.API.Core.Holons.Avatar;

/// <summary>
/// The real reward routes on a private SQLite store: one Idempotency-Key is one reward, also when the two requests
/// arrive together, and a failed save can be retried.
/// </summary>
[Collection("COSMIC hosted global state")]
public sealed class RewardRouteTests
{
    private sealed class FailableStore : SQLLiteDBOASIS
    {
        public bool SaveFails;

        public FailableStore(string connection) : base(connection) { }

        public override Task<OASISResult<IAvatarDetail>> SaveAvatarDetailAsync(IAvatarDetail detail) => SaveFails
            ? Task.FromResult(new OASISResult<IAvatarDetail> { IsError = true, Message = "The store is down." })
            : base.SaveAvatarDetailAsync(detail);
    }

    private sealed record Store(FailableStore Provider, OASISDNA Dna, Guid AvatarId, Func<string, AvatarProfileController> Request)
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
        var folder = Directory.CreateTempSubdirectory("oasis-rewards-");
        var field = typeof(Program).GetField("_avatarManager", BindingFlags.Static | BindingFlags.NonPublic)!;
        var previous = field.GetValue(null);
        try
        {
            var dna = new OASISDNA
            {
                OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS
                {
                    HyperDriveMode = HyperDriveModes.V2,
                    StorageProviders = new StorageProviderSettings { ProviderMethodCallTimeOutSeconds = 30 },
                    Security = new SecuritySettings { SecretKey = "reward-test-secret-key-0123456789012", RecordIdKey = "reward-test-record-id-key-012345678" }
                }
            };
            // Managers built from a provider and a DNA also read the shared provider manager's DNA, as they do in a booted host.
            var sharedDna = ProviderManager.Instance.OASISDNA;
            ProviderManager.Instance.OASISDNA = dna;
            using var provider = new FailableStore($"Data Source={Path.Combine(folder.FullName, "rewards.db")};Pooling=False");
            var activation = await provider.ActivateProviderAsync();
            Assert.False(activation.IsError, activation.Message);
            var routing = new ProviderManager(null, dna)
                { IsAutoFailOverEnabled = false, IsAutoReplicationEnabled = false, IsAutoLoadBalanceEnabled = false };
            Assert.True(routing.RegisterProvider(provider));
            try
            {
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

                await test(new Store(provider, dna, avatarId, Request));
            }
            finally
            {
                var shared = ProviderManager.Instance;
                if (ReferenceEquals(shared.GetStorageProvider(ProviderType.SQLLiteDBOASIS), provider))
                    shared.UnRegisterProvider(provider);
                shared.OASISDNA = sharedDna;
            }
        }
        finally
        {
            field.SetValue(null, previous);
            folder.Delete(recursive: true);
        }
    }

    private static string NewKey() => Guid.NewGuid().ToString("D");

    private static AddXpRequest Five() => new() { Amount = 5 };

    private static InventoryItem Ammo() => new() { Name = "Ammo", GameSource = "ODOOM", Quantity = 3, Stack = true };

    [Fact]
    public Task AnOfflineGrantThatCannotBeStoredIsRetriedAndAddsTheItemOnce() => WithStore(async store =>
    {
        var command = new HostedSyncCommandItem
        {
            OperationId = Guid.NewGuid(), AvatarId = store.AvatarId, EntityId = Guid.NewGuid(),
            EntityType = HyperDriveEntityTypes.InventoryItem,
            PayloadJson = HyperDriveJson.Serialize(new HyperDriveInventoryGrantCommand
                { Name = "Ammo", GameSource = "ODOOM", Quantity = 3, Stack = true })
        };
        var executor = new HyperDriveCommandExecutor(store.Provider, store.Dna);

        store.Provider.SaveFails = true;
        var thrown = await Assert.ThrowsAsync<HyperDriveCommandRetryException>(() => executor.ExecuteAsync(command, default));
        Assert.Equal(AvatarManager.InventoryNotStoredErrorCode, thrown.Code);
        command.AttemptCount = HyperDriveCommandHostedService.MaxCommandAttempts - 1;
        Assert.Null(HyperDriveCommandHostedService.GiveUp(command, thrown));
        command.AttemptCount = HyperDriveCommandHostedService.MaxCommandAttempts;
        var abandoned = HyperDriveCommandHostedService.GiveUp(command, thrown);
        Assert.False(abandoned.Succeeded);
        Assert.Equal(AvatarManager.InventoryNotStoredErrorCode, abandoned.Code);

        store.Provider.SaveFails = false;
        var retried = await executor.ExecuteAsync(command, default);
        var again = await executor.ExecuteAsync(command, default);

        Assert.True(retried.Succeeded, retried.Message);
        Assert.True(again.Succeeded, again.Message);
        Assert.Equal(3, Assert.Single((await store.LoadAsync()).Inventory).Quantity);
    });

    [Fact]
    public Task AGeoNftThatCannotBeStoredReportsNotStoredAndCanBeCollectedAgain() => WithStore(async store =>
    {
        var nft = new Web4OASISGeoSpatialNFT
        {
            Id = Guid.NewGuid(), Title = "Beacon", GlobalSpawnQuantity = -1, PlayerSpawnQuantity = -1,
            AllowOtherPlayersToAlsoCollect = true, RespawnDurationInSeconds = 0
        };
        var manager = new AvatarManager(store.Provider, store.Dna);
        var operationId = Guid.NewGuid();
        InventoryItem Item() => new() { Name = "Beacon", GeoNFTId = nft.Id, Quantity = 1, Stack = true };

        store.Provider.SaveFails = true;
        var failed = await manager.CollectGeoNFTInventoryAsync(store.AvatarId, nft, Item(), operationId: operationId);
        Assert.True(failed.IsError);
        Assert.Equal(AvatarManager.InventoryNotStoredErrorCode, failed.ErrorCode);

        store.Provider.SaveFails = false;
        var retried = await manager.CollectGeoNFTInventoryAsync(store.AvatarId, nft, Item(), operationId: operationId);
        Assert.False(retried.IsError, retried.Message);
        Assert.Equal(1, Assert.Single((await store.LoadAsync()).Inventory).Quantity);
    });

    [Fact]
    public Task AGrantForAnAvatarWithNoDetailRecordIsRefusedAtOnce() => WithStore(async store =>
    {
        var command = new HostedSyncCommandItem
        {
            OperationId = Guid.NewGuid(), AvatarId = Guid.NewGuid(), EntityId = Guid.NewGuid(),
            EntityType = HyperDriveEntityTypes.InventoryItem,
            PayloadJson = HyperDriveJson.Serialize(new HyperDriveInventoryGrantCommand
                { Name = "Ammo", GameSource = "ODOOM", Quantity = 1, Stack = true })
        };

        var outcome = await new HyperDriveCommandExecutor(store.Provider, store.Dna).ExecuteAsync(command, default);

        Assert.False(outcome.Succeeded);
        Assert.Equal(AvatarManager.AvatarDetailNotFoundErrorCode, outcome.Code);
    });

    [Fact]
    public Task CollectingAGeoNftThatDoesNotExistIsRefusedAtOnce() => WithStore(async store =>
    {
        var command = new HostedSyncCommandItem
        {
            OperationId = Guid.NewGuid(), AvatarId = store.AvatarId, EntityId = Guid.NewGuid(),
            EntityType = HyperDriveEntityTypes.GeoNftCollection,
            PayloadJson = HyperDriveJson.Serialize(new HyperDriveGeoNftCollectionCommand
                { Latitude = 0, Longitude = 0, Quantity = 1, Stack = true, GameSource = "OurWorld" })
        };

        var outcome = await new HyperDriveCommandExecutor(store.Provider, store.Dna).ExecuteAsync(command, default);

        Assert.False(outcome.Succeeded);
        Assert.Equal("GEONFT_NOT_FOUND", outcome.Code);
    });

    [Fact]
    public Task AddXpWithOneKeyTwiceAtOnceAddsOnce() => WithStore(async store =>
    {
        var key = NewKey();
        var replies = await Task.WhenAll(
            Task.Run(() => store.Request(key).AddXp(Five())),
            Task.Run(() => store.Request(key).AddXp(Five())));

        Assert.All(replies, reply => Assert.False(reply.Result.IsError, reply.Result.Message));
        Assert.Equal(15, (await store.LoadAsync()).XP);
    });

    [Fact]
    public Task TwoDifferentRewardsAtOnceBothCount() => WithStore(async store =>
    {
        var replies = await Task.WhenAll(
            Task.Run(() => store.Request(NewKey()).AddXp(Five())),
            Task.Run(() => store.Request(NewKey()).AddXp(Five())));

        Assert.All(replies, reply => Assert.False(reply.Result.IsError, reply.Result.Message));
        Assert.Equal(20, (await store.LoadAsync()).XP);
    });

    [Fact]
    public Task AddItemWithOneKeyTwiceAtOnceAddsOnce() => WithStore(async store =>
    {
        var key = NewKey();
        var replies = await Task.WhenAll(
            Task.Run(() => store.Request(key).AddItemToAvatarInventory(Ammo())),
            Task.Run(() => store.Request(key).AddItemToAvatarInventory(Ammo())));

        Assert.All(replies, reply => Assert.False(reply.Result.IsError, reply.Result.Message));
        Assert.Equal(3, Assert.Single((await store.LoadAsync()).Inventory).Quantity);
    });

    private static async Task<bool> ClaimExistsAsync(Store store)
    {
        var id = (Guid)typeof(AvatarManager).GetMethod("RewardClaimId", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(Program.AvatarManager, new object[] { store.AvatarId })!;
        var loaded = await store.Provider.LoadHolonAsync(id);
        return loaded.Result != null;
    }

    [Fact]
    public Task NoClaimIsLeftAfterAReward() => WithStore(async store =>
    {
        await store.Request(NewKey()).AddXp(Five());

        Assert.False(await ClaimExistsAsync(store));
    });

    [Fact]
    public Task AnExpiredClaimIsTakenOverAndTheLateHolderLeavesTheNewOne() => WithStore(async store =>
    {
        var manager = Program.AvatarManager;
        typeof(AvatarManager).GetProperty("RewardClaimLifetime", BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(manager, TimeSpan.Zero);
        var firstHolds = new TaskCompletionSource();
        var firstMayEnd = new TaskCompletionSource();
        var secondHolds = new TaskCompletionSource();
        var secondMayEnd = new TaskCompletionSource();

        var first = manager.WithRewardClaimAsync(store.AvatarId, async () => { firstHolds.SetResult(); await firstMayEnd.Task; return true; });
        await firstHolds.Task.WaitAsync(TimeSpan.FromSeconds(30));
        var second = manager.WithRewardClaimAsync(store.AvatarId, async () => { secondHolds.SetResult(); await secondMayEnd.Task; return true; });
        await secondHolds.Task.WaitAsync(TimeSpan.FromSeconds(30));

        firstMayEnd.SetResult();
        Assert.False((await first).IsError);
        Assert.True(await ClaimExistsAsync(store));

        secondMayEnd.SetResult();
        Assert.False((await second).IsError);
        Assert.False(await ClaimExistsAsync(store));
    });

    [Fact]
    public Task AnUnstackableItemAlreadyHeldAnswers409() => WithStore(async store =>
    {
        await store.Request(NewKey()).AddItemToAvatarInventory(Ammo());
        var again = Ammo();
        again.Stack = false;

        var reply = await store.Request(NewKey()).AddItemToAvatarInventory(again);

        Assert.Equal(HttpStatusCode.Conflict, reply.StatusCode);
        Assert.Equal(3, Assert.Single((await store.LoadAsync()).Inventory).Quantity);
    });

    [Fact]
    public Task AFailedItemSaveAnswers503() => WithStore(async store =>
    {
        store.Provider.SaveFails = true;

        var reply = await store.Request(NewKey()).AddItemToAvatarInventory(Ammo());

        Assert.Equal(HttpStatusCode.ServiceUnavailable, reply.StatusCode);
    });

    [Fact]
    public Task AFailedXpSaveAnswers503AndTheRetryAddsOnce() => WithStore(async store =>
    {
        var key = NewKey();
        store.Provider.SaveFails = true;
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await store.Request(key).AddXp(Five())).StatusCode);

        store.Provider.SaveFails = false;
        Assert.False((await store.Request(key).AddXp(Five())).Result.IsError);
        Assert.Equal(15, (await store.LoadAsync()).XP);
    });
}
