using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.HyperDrive.IntegrationTests.Messaging;

/// <summary>
/// One real temporary SQLite store shared by the class: the HyperDrive v2 provider registry allows a single
/// instance per provider type per process, so the provider cannot be recreated per test. Every test uses fresh
/// avatar ids, so tests stay isolated.
/// </summary>
/// <summary>
/// Every messaging test class shares one store. Each fixture registers its own SQLite provider in the process-wide
/// registry, which refuses a second instance, so two classes must never hold separate fixtures.
/// </summary>
[CollectionDefinition(Name)]
public sealed class MessagingStoreCollection : ICollectionFixture<MessagingStoreFixture>
{
    public const string Name = "Messaging SQLite store";
}

public sealed class MessagingStoreFixture : IAsyncLifetime
{
    private DirectoryInfo _directory = null!;
    private SQLLiteDBOASIS _provider = null!;
    public string DatabaseConnection { get; private set; } = null!;
    public MessagingManager Messaging { get; private set; } = null!;
    public SQLLiteDBOASIS Provider => _provider;
    public ProviderManager Providers { get; private set; } = null!;
    public HolonManager Holons { get; private set; } = null!;
    /// <summary>Legacy (non-V2) manager: SQLite is the write authority, a local file store is its failover.</summary>
    public HolonManager LegacyHolons { get; private set; } = null!;
    /// <summary>The provider manager behind <see cref="LegacyHolons"/>.</summary>
    public ProviderManager LegacyProviders { get; private set; } = null!;
    public NextGenSoftware.OASIS.API.Providers.LocalFileOASIS.LocalFileOASIS Failover { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        _directory = Directory.CreateTempSubdirectory("oasis-messaging-");
        DatabaseConnection = $"Data Source={Path.Combine(_directory.FullName, "messaging.db")};Pooling=False";
        _provider = new SQLLiteDBOASIS(DatabaseConnection);
        var activated = await _provider.ActivateProviderAsync();
        Assert.False(activated.IsError, activated.Message);
        var dna = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS
            { HyperDriveMode = HyperDriveModes.V2, StorageProviders = new StorageProviderSettings() } };
        var providers = new ProviderManager(_provider, dna)
            { IsAutoFailOverEnabled = false, IsAutoLoadBalanceEnabled = false, IsAutoReplicationEnabled = false };
        providers.RegisterProvider(_provider);
        Providers = providers;
        Messaging = new MessagingManager(_provider, dna, providers);
        Holons = new HolonManager(_provider, dna, providers);

        Failover = new NextGenSoftware.OASIS.API.Providers.LocalFileOASIS.LocalFileOASIS(
            storageDirectory: Path.Combine(_directory.FullName, "failover"));
        var failoverActivated = await Failover.ActivateProviderAsync();
        Assert.False(failoverActivated.IsError, failoverActivated.Message);
        var legacyDna = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS
            { StorageProviders = new StorageProviderSettings() } };
        var legacy = new ProviderManager(_provider, legacyDna)
            { IsAutoFailOverEnabled = true, IsAutoLoadBalanceEnabled = false, IsAutoReplicationEnabled = false };
        legacy.RegisterProvider(_provider);
        legacy.RegisterProvider(Failover);
        var listed = legacy.SetAndReplaceAutoFailOverListForProviders("SQLLiteDBOASIS,LocalFileOASIS");
        Assert.False(listed.IsError, listed.Message);
        LegacyHolons = new HolonManager(_provider, legacyDna, legacy);
        LegacyProviders = legacy;
    }

    public Task DisposeAsync()
    {
        // The managers registered it in the process-wide list; a later test registers its own SQLite provider.
        ProviderManager.Instance.UnRegisterProvider(_provider);
        _provider.Dispose();
        _directory.Delete(true);
        return Task.CompletedTask;
    }
}

[Collection(MessagingStoreCollection.Name)]
public sealed partial class MessagingSqliteTests
{
    private readonly MessagingManager _messaging;
    private readonly HolonManager _holons;
    private readonly string _database;
    private readonly HolonManager _legacy;
    private readonly NextGenSoftware.OASIS.API.Providers.LocalFileOASIS.LocalFileOASIS _failover;
    private readonly SQLLiteDBOASIS _provider;
    private readonly ProviderManager _providers;
    private readonly ProviderManager _legacyProviders;
    private readonly Guid _alice = Guid.NewGuid();
    private readonly Guid _bob = Guid.NewGuid();
    private readonly Guid _carol = Guid.NewGuid();

    public MessagingSqliteTests(MessagingStoreFixture fixture)
    {
        (_messaging, _holons, _database, _legacy, _failover) =
            (fixture.Messaging, fixture.Holons, fixture.DatabaseConnection, fixture.LegacyHolons, fixture.Failover);
        (_provider, _providers, _legacyProviders) = (fixture.Provider, fixture.Providers, fixture.LegacyProviders);
    }

    /// <summary>A second messaging manager over the same real store, with its own limits and clock.</summary>
    private MessagingManager NewMessaging(MessagingSettings settings, Func<DateTime>? clock = null)
    {
        var dna = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS
            { HyperDriveMode = HyperDriveModes.V2, StorageProviders = new StorageProviderSettings(), Messaging = settings } };
        return new MessagingManager(_provider, dna, _providers, clock);
    }

    private static string NewPublicKey()
    {
        using var ecdh = System.Security.Cryptography.ECDiffieHellman.Create(System.Security.Cryptography.ECCurve.NamedCurves.nistP256);
        return Convert.ToBase64String(ecdh.ExportSubjectPublicKeyInfo());
    }

    [Fact]
    public async Task DeviceKeys_OfAGroupAreReadInOneLookup()
    {
        var alices = new PublishDeviceKeyRequest { DeviceId = Guid.NewGuid(), PublicKey = NewPublicKey() };
        var bobs = new PublishDeviceKeyRequest { DeviceId = Guid.NewGuid(), PublicKey = NewPublicKey() };
        Assert.False((await _messaging.PublishDeviceKeyAsync(_alice, alices)).IsError);
        Assert.False((await _messaging.PublishDeviceKeyAsync(_bob, bobs)).IsError);

        var both = await _messaging.GetDeviceKeysForAvatarsAsync(new[] { _alice, _bob, _alice, Guid.NewGuid() });
        Assert.False(both.IsError, both.Message);
        Assert.Equal(new[] { alices.DeviceId, bobs.DeviceId }.OrderBy(x => x), both.Result.Select(k => k.DeviceId).OrderBy(x => x));
        Assert.True((await _messaging.GetDeviceKeysForAvatarsAsync(Array.Empty<Guid>())).IsError);
        Assert.True((await _messaging.GetDeviceKeysForAvatarsAsync(Enumerable.Range(0, 101).Select(_ => Guid.NewGuid()))).IsError);
    }

    [Fact]
    public async Task DeviceKeys_ArePublishedIdempotently_BoundToOneAvatarAndKey_AndRevocable()
    {
        var request = new PublishDeviceKeyRequest { DeviceId = Guid.NewGuid(), PublicKey = NewPublicKey() };

        var first = await _messaging.PublishDeviceKeyAsync(_alice, request);
        var replay = await _messaging.PublishDeviceKeyAsync(_alice, request);
        var stolen = await _messaging.PublishDeviceKeyAsync(_bob, request);
        var swapped = await _messaging.PublishDeviceKeyAsync(_alice,
            new PublishDeviceKeyRequest { DeviceId = request.DeviceId, PublicKey = NewPublicKey() });
        var invalid = await _messaging.PublishDeviceKeyAsync(_alice,
            new PublishDeviceKeyRequest { DeviceId = Guid.NewGuid(), PublicKey = "not-a-key" });

        Assert.False(first.IsError, first.Message);
        Assert.False(replay.IsError, replay.Message);
        Assert.True(stolen.IsError);
        Assert.True(swapped.IsError);
        Assert.True(invalid.IsError);
        var listed = await _messaging.GetDeviceKeysAsync(_alice);
        Assert.Equal(request.PublicKey, Assert.Single(listed.Result).PublicKey);

        Assert.True((await _messaging.RevokeDeviceKeyAsync(_bob, request.DeviceId)).IsError);
        var revoked = await _messaging.RevokeDeviceKeyAsync(_alice, request.DeviceId);
        Assert.False(revoked.IsError, revoked.Message);
        Assert.Empty((await _messaging.GetDeviceKeysAsync(_alice)).Result);
        Assert.True((await _messaging.PublishDeviceKeyAsync(_alice, request)).IsError);
    }

    [Fact]
    public async Task DeviceKeys_AreNotSaved_WhenTheDeviceIdCannotBeRead()
    {
        var request = new PublishDeviceKeyRequest { DeviceId = Guid.NewGuid(), PublicKey = NewPublicKey() };
        Assert.False((await _messaging.PublishDeviceKeyAsync(_alice, request)).IsError);
        await using var database = new Microsoft.Data.Sqlite.SqliteConnection(_database);
        await database.OpenAsync();
        // Alice's row can no longer be materialised, so a lookup of the id fails instead of answering.
        await using var command = database.CreateCommand();
        command.CommandText = "UPDATE Holon SET CreatedDate = 'unreadable' WHERE upper(Id) = $id";
        command.Parameters.AddWithValue("$id", request.DeviceId.ToString().ToUpperInvariant());
        Assert.Equal(1, await command.ExecuteNonQueryAsync());

        var stolen = await _messaging.PublishDeviceKeyAsync(_bob,
            new PublishDeviceKeyRequest { DeviceId = request.DeviceId, PublicKey = NewPublicKey() });

        Assert.True(stolen.IsError);
        // No save may be attempted: a provider whose save does not read first would overwrite the owner.
        Assert.StartsWith("Could not check device id", stolen.Message);
        command.CommandText = "SELECT CreatedDate FROM Holon WHERE upper(Id) = $id";
        Assert.Equal("unreadable", await command.ExecuteScalarAsync());
    }

    [Fact]
    public async Task Send_IsIdempotentByClientId_AndRejectsAnotherSendersId()
    {
        var id = Guid.NewGuid();
        var request = new MessageSendRequest { Id = id, ToAvatarId = _bob, Content = "hello" };

        var first = await _messaging.SendMessageAsync(_alice, request);
        var replay = await _messaging.SendMessageAsync(_alice, request);
        var stolen = await _messaging.SendMessageAsync(_carol, request);

        Assert.False(first.IsError, first.Message);
        Assert.False(replay.IsError, replay.Message);
        Assert.Equal(first.Result.Id, replay.Result.Id);
        Assert.True(stolen.IsError);
        var all = await _messaging.GetMessagesAsync(_bob);
        Assert.Single(all.Result);
    }

    [Fact]
    public async Task DeliveryAndReadReceipts_AdvanceOnly_AndCannotBeSetByTheSender()
    {
        var id = Guid.NewGuid();
        await _messaging.SendMessageAsync(_alice, new MessageSendRequest { Id = id, ToAvatarId = _bob, Content = "hi" });

        Assert.True((await _messaging.MarkMessagesAsDeliveredAsync(_alice, new List<Guid> { id })).IsError);
        Assert.False((await _messaging.MarkMessagesAsDeliveredAsync(_bob, new List<Guid> { id })).IsError);
        Assert.Equal(MessageDeliveryState.Delivered, (await _messaging.GetMessagesAsync(_bob)).Result.Single().DeliveryState);

        Assert.False((await _messaging.MarkMessagesAsReadAsync(_bob, new List<Guid> { id })).IsError);
        Assert.False((await _messaging.MarkMessagesAsDeliveredAsync(_bob, new List<Guid> { id })).IsError);
        Assert.Equal(MessageDeliveryState.Read, (await _messaging.GetMessagesAsync(_bob)).Result.Single().DeliveryState);
    }

    [Fact]
    public async Task Sync_ReturnsMessagesAfterTheCursor_InOrder_WithPaging()
    {
        for (var i = 0; i < 5; i++)
        {
            await _messaging.SendMessageAsync(_alice, new MessageSendRequest { Id = Guid.NewGuid(), ToAvatarId = _bob, Content = "m" + i });
            await Task.Delay(5);
        }

        var firstPage = (await _messaging.GetMessagesSinceAsync(_bob, null, 3)).Result;
        var secondPage = (await _messaging.GetMessagesSinceAsync(_bob, firstPage.NextCursor, 3)).Result;

        Assert.Equal(new[] { "m0", "m1", "m2" }, firstPage.Messages.Select(m => m.Content));
        Assert.True(firstPage.HasMore);
        Assert.Equal(new[] { "m3", "m4" }, secondPage.Messages.Select(m => m.Content));
        Assert.False(secondPage.HasMore);
        Assert.Empty((await _messaging.GetMessagesSinceAsync(_bob, secondPage.NextCursor, 3)).Result.Messages);
    }

    [Fact]
    public async Task Conversations_AreListedWithUnreadCounts()
    {
        await _messaging.SendMessageAsync(_alice, new MessageSendRequest { Id = Guid.NewGuid(), ToAvatarId = _bob, Content = "1" });
        await _messaging.SendMessageAsync(_alice, new MessageSendRequest { Id = Guid.NewGuid(), ToAvatarId = _bob, Content = "2" });
        await _messaging.SendMessageAsync(_carol, new MessageSendRequest { Id = Guid.NewGuid(), ToAvatarId = _bob, Content = "3" });

        var conversations = (await _messaging.GetConversationsAsync(_bob)).Result;

        Assert.Equal(2, conversations.Count);
        Assert.Equal(2, conversations.Single(c => c.OtherAvatarId == _alice).UnreadCount);
        Assert.Equal(MessagingConversation.DirectId(_alice, _bob), conversations.Single(c => c.OtherAvatarId == _alice).ConversationId);
    }

    [Fact]
    public async Task Groups_OnlyMembersSendReadAndSee_AndReceiptsAreTrackedPerMember()
    {
        var created = await _messaging.CreateGroupAsync(_alice, "Team", new[] { _bob });
        Assert.False(created.IsError, created.Message);
        var group = created.Result.Id;
        Assert.False((await _messaging.AcceptGroupInvitationAsync(_bob, group)).IsError);

        var outsider = await _messaging.SendMessageAsync(_carol, new MessageSendRequest { Id = Guid.NewGuid(), ConversationId = group, Content = "let me in" });
        Assert.True(outsider.IsError);

        var id = Guid.NewGuid();
        var sent = await _messaging.SendMessageAsync(_alice, new MessageSendRequest { Id = id, ConversationId = group, Content = "welcome" });
        Assert.False(sent.IsError, sent.Message);

        Assert.Single((await _messaging.GetGroupMessagesAsync(_bob, group)).Result);
        Assert.True((await _messaging.GetGroupMessagesAsync(_carol, group)).IsError);
        Assert.Single((await _messaging.GetMessagesAsync(_bob)).Result);
        Assert.Empty((await _messaging.GetMessagesAsync(_carol)).Result);

        Assert.True((await _messaging.MarkMessagesAsReadAsync(_carol, new List<Guid> { id })).IsError);
        Assert.False((await _messaging.MarkMessagesAsReadAsync(_bob, new List<Guid> { id })).IsError);
        Assert.Contains(_bob, (await _messaging.GetGroupMessagesAsync(_alice, group)).Result.Single().ReadBy);

        var conversation = (await _messaging.GetConversationsAsync(_bob)).Result.Single();
        Assert.True(conversation.IsGroup);
        Assert.Equal("Team", conversation.Title);
        Assert.Equal(0, conversation.UnreadCount);
    }

    [Fact]
    public async Task Groups_CreatorManagesMembership_AndLeavingRemovesAccess()
    {
        var group = (await _messaging.CreateGroupAsync(_alice, "Crew", new[] { _bob })).Result.Id;
        Assert.False((await _messaging.AcceptGroupInvitationAsync(_bob, group)).IsError);

        Assert.True((await _messaging.AddGroupMembersAsync(_bob, group, new[] { _carol })).IsError);
        var added = await _messaging.AddGroupMembersAsync(_alice, group, new[] { _carol });
        Assert.False(added.IsError, added.Message);
        Assert.False((await _messaging.AcceptGroupInvitationAsync(_carol, group)).IsError);
        var carolView = await _messaging.GetGroupAsync(_carol, group);
        Assert.False(carolView.IsError, carolView.Message);

        Assert.True((await _messaging.LeaveGroupAsync(_alice, group)).IsError);
        var left = await _messaging.LeaveGroupAsync(_carol, group);
        Assert.False(left.IsError, left.Message);
        Assert.True((await _messaging.GetGroupAsync(_carol, group)).IsError);
        Assert.DoesNotContain(group, (await _messaging.GetGroupsAsync(_carol)).Result.Select(g => g.Id));
    }

    [Fact]
    public async Task Events_FireForNewMessagesAndReceipts()
    {
        var stored = new List<(Message Message, int Recipients)>();
        var receipts = new List<MessageDeliveryState>();
        _messaging.MessageStored += (m, r) => stored.Add((m, r.Count));
        _messaging.ReceiptsChanged += (_, _, state) => receipts.Add(state);
        var id = Guid.NewGuid();

        await _messaging.SendMessageAsync(_alice, new MessageSendRequest { Id = id, ToAvatarId = _bob, Content = "x" });
        await _messaging.SendMessageAsync(_alice, new MessageSendRequest { Id = id, ToAvatarId = _bob, Content = "x" });
        await _messaging.MarkMessagesAsDeliveredAsync(_bob, new List<Guid> { id });
        await _messaging.MarkMessagesAsReadAsync(_bob, new List<Guid> { id });

        Assert.Single(stored);
        Assert.Equal(new[] { MessageDeliveryState.Delivered, MessageDeliveryState.Read }, receipts);
    }
}
