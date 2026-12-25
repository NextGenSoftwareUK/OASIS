using NextGenSoftware.OASIS.API.Core.Managers;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.HyperDrive.IntegrationTests.Messaging;

/// <summary>Page requests outside the bounds are brought inside them, and a sync cursor never skips a message.</summary>
public sealed partial class MessagingSqliteTests
{
    [Fact]
    public async Task Pages_AnOversizedLimitIsCapped_AndANegativeOffsetStartsAtTheBeginning()
    {
        var manager = NewMessaging(NoLimits);
        await SeedAsync(manager, _alice, _bob, 3);
        var group = (await manager.CreateGroupAsync(_alice, "Bounds", new[] { _bob })).Result.Id;
        await manager.AcceptGroupInvitationAsync(_bob, group);
        Assert.False((await manager.SendMessageAsync(_alice, new MessageSendRequest { Id = Guid.NewGuid(), ConversationId = group, Content = "g" })).IsError);
        var rows = new List<int>();
        manager.StoreRowsObserver = (_, count) => rows.Add(count);

        var newest = await manager.GetMessagesAsync(_bob, int.MaxValue, -5);
        var direct = await manager.GetConversationAsync(_bob, _alice, int.MaxValue, -1);
        var inGroup = await manager.GetGroupMessagesAsync(_bob, group, int.MaxValue, int.MinValue);

        Assert.False(newest.IsError, newest.Message);
        Assert.Equal(new[] { "g", "m2", "m1", "m0" }, newest.Result.Select(m => m.Content));
        Assert.Equal(new[] { "m0", "m1", "m2" }, direct.Result.Select(m => m.Content));
        Assert.Equal(new[] { "g" }, inGroup.Result.Select(m => m.Content));
        Assert.All(rows, count => Assert.True(count <= MessagingManager.MaxMessagesPerPage, $"One page read {count} rows."));
    }

    [Fact]
    public async Task Sync_MessagesReceivedAtTheSameInstant_AreNeverSkippedAtAPageBoundary()
    {
        var instant = DateTime.UtcNow.AddMinutes(-1);
        await SeedAsync(NewMessaging(NoLimits, () => instant.AddSeconds(-1)), _alice, _bob, 1, "before");
        await SeedAsync(NewMessaging(NoLimits, () => instant), _alice, _bob, 4, "same");
        await SeedAsync(NewMessaging(NoLimits, () => instant.AddSeconds(1)), _alice, _bob, 2, "after");
        var reader = NewMessaging(NoLimits);
        var seen = new List<string>();
        DateTime? cursor = null;

        for (var pages = 0; pages < 10; pages++)
        {
            var page = await reader.GetMessagesSinceAsync(_bob, cursor, 2);
            Assert.False(page.IsError, page.Message);
            seen.AddRange(page.Result.Messages.Select(m => m.Content));
            cursor = page.Result.NextCursor;
            if (!page.Result.HasMore) break;
        }

        // Every message exactly once, in receipt-time order; messages of one instant come in id order, so only the
        // set within an instant is fixed.
        Assert.Equal(7, seen.Count);
        Assert.Equal(7, seen.Distinct().Count());
        Assert.Equal("before0", seen[0]);
        Assert.Equal(new[] { "same0", "same1", "same2", "same3" }, seen.Skip(1).Take(4).OrderBy(c => c, StringComparer.Ordinal));
        Assert.Equal(new[] { "after0", "after1" }, seen.Skip(5).OrderBy(c => c, StringComparer.Ordinal));
    }
}
