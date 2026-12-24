using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.Providers.MongoDBOASIS;
using NextGenSoftware.OASIS.Common;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.HyperDrive.IntegrationTests.Messaging;

/// <summary>
/// Messaging reads and limits are typed queries, so the store the deployed WEB4 uses (MongoDBOASIS) must answer every
/// one of them, and a store that cannot must refuse with an error, never answer an empty inbox.
/// </summary>
public sealed partial class MessagingSqliteTests
{
    [Fact]
    public async Task ProviderContract_EveryQueryMessagingRuns_PlansOnTheDeployedMongoStore()
    {
        var queries = new List<(CosmicQuery<Holon> Query, bool Counted)>();
        var manager = NewMessaging(new MessagingSettings { MaxSendsPerMinute = 2, MaxSendsPerDay = 100, MaxGroupInvitesPerDay = 100 });
        manager.StoreQueryObserver = (query, counted) => queries.Add((query, counted));
        var chat = new ChatManager(_provider, new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS
            { HyperDriveMode = HyperDriveModes.V2, StorageProviders = new StorageProviderSettings(), Security = new SecuritySettings { RecordIdKey = "messaging-test-record-id-key" } } }, _providers);
        chat.StoreQueryObserver = (query, counted) => queries.Add((query, counted));

        var group = (await manager.CreateGroupAsync(_alice, "Planned", new[] { _bob })).Result.Id;
        await manager.GetGroupInvitationsAsync(_bob);
        await manager.AcceptGroupInvitationAsync(_bob, group);
        await manager.SendMessageAsync(_alice, new MessageSendRequest { Id = Guid.NewGuid(), ToAvatarId = _bob, Content = "direct" });
        await manager.SendMessageAsync(_alice, new MessageSendRequest { Id = Guid.NewGuid(), ConversationId = group, Content = "group" });
        var refused = await manager.SendMessageAsync(_alice, new MessageSendRequest { Id = Guid.NewGuid(), ToAvatarId = _bob, Content = "over" });
        Assert.Equal(MessagingManager.MessageRateLimitedErrorCode, refused.ErrorCode);
        await manager.GetMessagesAsync(_bob);
        await manager.GetMessagesSinceAsync(_bob, DateTime.UtcNow.AddHours(-1), 10);
        await manager.GetConversationsAsync(_bob);
        await manager.GetConversationAsync(_bob, _alice);
        await manager.GetGroupMessagesAsync(_bob, group);
        await manager.GetGroupsAsync(_bob);
        await manager.GetMessageSummaryAsync(_bob);
        var session = await chat.StartNewChatSessionAsync(new List<Guid> { _alice, _bob });
        await chat.SendMessageAsync(session.Result, _alice, "chat");

        Assert.Contains(queries, q => q.Counted);
        Assert.True(queries.Count >= 15, $"Only {queries.Count} queries were observed.");
        var mongo = ProviderType.MongoDBOASIS;
        foreach (var (query, counted) in queries)
        {
            var scoped = new OASISResult<CosmicQuery<Holon>>(query.WithScope(CosmicQueryScope.Named(mongo).Result));
            var rows = CosmicQueryPlanner.Plan(scoped.Result, mongo, new[] { new CosmicQueryTarget(mongo, MongoDBOASIS.CqlCapabilities) });
            Assert.False(rows.IsError, rows.Message);
            if (!counted) continue;
            var count = scoped.LongCount();
            Assert.False(count.IsError, count.Message);
            var scalar = CosmicScalarPlanner.Plan(count.Result, mongo,
                new[] { new CosmicScalarTarget(mongo, MongoDBOASIS.CqlCapabilities, MongoDBOASIS.CqlScalarCapabilities) });
            Assert.False(scalar.IsError, scalar.Message);
        }
    }

    [Fact]
    public async Task ProviderContract_AStoreThatCannotAnswerTheQueries_RefusesInsteadOfAnsweringAnEmptyInbox()
    {
        var dna = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS
            { HyperDriveMode = HyperDriveModes.V2, StorageProviders = new StorageProviderSettings(), Security = new SecuritySettings { RecordIdKey = "messaging-test-record-id-key" } } };
        var providers = new ProviderManager(_failover, dna) { IsAutoFailOverEnabled = false, IsAutoLoadBalanceEnabled = false, IsAutoReplicationEnabled = false };
        providers.RegisterProvider(_failover);
        var manager = new MessagingManager(_failover, dna, providers);

        var messages = await manager.GetMessagesAsync(_bob);
        var since = await manager.GetMessagesSinceAsync(_bob, null, 10);
        var conversations = await manager.GetConversationsAsync(_bob);
        var groups = await manager.GetGroupsAsync(_bob);
        var summary = await manager.GetMessageSummaryAsync(_bob);
        var send = await manager.SendMessageAsync(_alice, new MessageSendRequest { Id = Guid.NewGuid(), ToAvatarId = _bob, Content = "x" });

        foreach (var (name, failed, result, code) in new (string, bool, object?, string?)[]
        {
            ("messages", messages.IsError, messages.Result, messages.ErrorCode), ("sync", since.IsError, since.Result, since.ErrorCode),
            ("conversations", conversations.IsError, conversations.Result, conversations.ErrorCode), ("groups", groups.IsError, groups.Result, groups.ErrorCode),
            ("summary", summary.IsError, summary.Result, summary.ErrorCode), ("send", send.IsError, send.Result, send.ErrorCode)
        })
        {
            Assert.True(failed, $"{name} answered as if the store had no messages.");
            Assert.Null(result);
            Assert.False(string.IsNullOrEmpty(code), $"{name} failed without an error code.");
        }
    }
}
