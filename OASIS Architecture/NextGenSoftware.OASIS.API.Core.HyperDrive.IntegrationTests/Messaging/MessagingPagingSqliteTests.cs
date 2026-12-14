using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.HyperDrive.IntegrationTests.Messaging;

/// <summary>A page, a conversation list or a count is answered by the store, not by loading every message and cutting it in memory.</summary>
public sealed partial class MessagingSqliteTests
{
    private static readonly MessagingSettings NoLimits = new() { MaxSendsPerMinute = 0, MaxSendsPerDay = 0, MaxGroupInvitesPerDay = 0 };

    private async Task SeedAsync(MessagingManager manager, Guid from, Guid to, int count, string prefix = "m")
    {
        for (var i = 0; i < count; i++)
        {
            var sent = await manager.SendMessageAsync(from, new MessageSendRequest { Id = Guid.NewGuid(), ToAvatarId = to, Content = prefix + i });
            Assert.False(sent.IsError, sent.Message);
        }
    }

    [Fact]
    public async Task Sync_AskTheStoreForAtMostLimitPlusOneRows_AndReturnsExactlyOnePage()
    {
        var manager = NewMessaging(NoLimits);
        await SeedAsync(manager, _alice, _bob, 12);
        var rows = new List<int>();
        manager.StoreRowsObserver = (_, count) => rows.Add(count);

        var page = (await manager.GetMessagesSinceAsync(_bob, null, 5)).Result;

        Assert.Equal(5, page.Messages.Count);
        Assert.True(page.HasMore);
        Assert.Equal(Enumerable.Range(0, 5).Select(i => "m" + i), page.Messages.Select(m => m.Content));
        Assert.NotEmpty(rows);
        Assert.All(rows, count => Assert.True(count <= 6, $"A sync page of 5 read {count} rows from the store."));
        var next = (await manager.GetMessagesSinceAsync(_bob, page.NextCursor, 100)).Result;
        Assert.Equal(7, next.Messages.Count);
        Assert.False(next.HasMore);
    }

    [Fact]
    public async Task OffsetAndLimitReads_AreWindowedByTheStore()
    {
        var manager = NewMessaging(NoLimits);
        await SeedAsync(manager, _alice, _bob, 10);
        var rows = new List<int>();
        manager.StoreRowsObserver = (_, count) => rows.Add(count);

        var newest = (await manager.GetMessagesAsync(_bob, 3, 2)).Result;
        var conversation = (await manager.GetConversationAsync(_bob, _alice, 4, 3)).Result;

        Assert.Equal(new[] { "m7", "m6", "m5" }, newest.Select(m => m.Content));
        Assert.Equal(new[] { "m3", "m4", "m5", "m6" }, conversation.Select(m => m.Content));
        Assert.NotEmpty(rows);
        Assert.All(rows, count => Assert.True(count <= 5, $"A window of offset 2 and limit 3 read {count} rows from the store."));
    }

    [Fact]
    public async Task Sync_IncludesOwnSentAndAcceptedGroupMessages_InOrder()
    {
        var group = (await _messaging.CreateGroupAsync(_alice, "Sync", new[] { _bob })).Result.Id;
        await _messaging.AcceptGroupInvitationAsync(_bob, group);
        await _messaging.SendMessageAsync(_alice, new MessageSendRequest { Id = Guid.NewGuid(), ToAvatarId = _bob, Content = "direct" });
        await Task.Delay(5);
        await _messaging.SendMessageAsync(_bob, new MessageSendRequest { Id = Guid.NewGuid(), ConversationId = group, Content = "group" });
        await Task.Delay(5);
        await _messaging.SendMessageAsync(_bob, new MessageSendRequest { Id = Guid.NewGuid(), ToAvatarId = _carol, Content = "mine" });

        var bobs = (await _messaging.GetMessagesSinceAsync(_bob, null, 50)).Result.Messages;
        var alices = (await _messaging.GetMessagesSinceAsync(_alice, null, 50)).Result.Messages;

        Assert.Equal(new[] { "direct", "group", "mine" }, bobs.Select(m => m.Content));
        Assert.Equal(new[] { "direct", "group" }, alices.Select(m => m.Content));
        Assert.Empty((await _messaging.GetMessagesSinceAsync(_carol, null, 50)).Result.Messages.Where(m => m.Content != "mine"));
    }

    [Fact]
    public async Task ConversationList_ReadsConversationRecords_AndBoundsTheUnreadScan()
    {
        var manager = NewMessaging(NoLimits);
        manager.UnreadScanLimit = 20;
        var total = manager.UnreadScanLimit + 5;
        await SeedAsync(manager, _alice, _bob, total);
        await manager.SendMessageAsync(_carol, new MessageSendRequest { Id = Guid.NewGuid(), ToAvatarId = _bob, Content = "carol" });
        var rows = new List<int>();
        manager.StoreRowsObserver = (_, count) => rows.Add(count);

        var conversations = (await manager.GetConversationsAsync(_bob)).Result;

        Assert.Equal(2, conversations.Count);
        var withCarol = conversations[0];
        Assert.Equal(_carol, withCarol.OtherAvatarId);
        Assert.Equal("carol", withCarol.LastMessage.Content);
        Assert.Equal(1, withCarol.UnreadCount);
        var withAlice = conversations[1];
        Assert.Equal("m" + (total - 1), withAlice.LastMessage.Content);
        Assert.Equal(manager.UnreadScanLimit, withAlice.UnreadCount);
        Assert.NotEmpty(rows);
        Assert.All(rows, count => Assert.True(count <= manager.UnreadScanLimit,
            $"The conversation list read {count} rows in one query; the bound is {manager.UnreadScanLimit}."));
    }

    [Fact]
    public async Task Summary_CountsFromTheStore_WithoutLoadingMessages()
    {
        var manager = NewMessaging(NoLimits);
        await SeedAsync(manager, _alice, _bob, 7);
        var read = (await manager.GetMessagesAsync(_bob, 2)).Result.Select(m => m.Id).ToList();
        await manager.MarkMessagesAsReadAsync(_bob, read);
        var rows = new List<int>();
        manager.StoreRowsObserver = (_, count) => rows.Add(count);

        var summary = (await manager.GetMessageSummaryAsync(_bob)).Result;

        Assert.Equal(7, summary.Count);
        Assert.Equal(5, summary.UnreadCount);
        Assert.NotEmpty(rows);
        Assert.All(rows, count => Assert.True(count <= manager.UnreadScanLimit));
    }
}
