using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.HyperDrive.IntegrationTests.Messaging;

/// <summary>One avatar cannot flood the system: sends and group invitations are counted from the stored records, per sender.</summary>
public sealed partial class MessagingSqliteTests
{
    private sealed class TestClock
    {
        public DateTime Now = DateTime.UtcNow;
        public DateTime Read() => Now;
        public void Advance(TimeSpan by) => Now += by;
    }

    private static MessageSendRequest Direct(Guid to, string content = "x") =>
        new() { Id = Guid.NewGuid(), ToAvatarId = to, Content = content };

    [Fact]
    public async Task Send_TheSendPastThePerMinuteLimitIsRefused_AndResumesAfterTheWindow()
    {
        var clock = new TestClock();
        var manager = NewMessaging(new MessagingSettings { MaxSendsPerMinute = 3, MaxSendsPerDay = 100 }, clock.Read);
        for (var i = 0; i < 3; i++)
        {
            Assert.False((await manager.SendMessageAsync(_alice, Direct(_bob))).IsError);
            clock.Advance(TimeSpan.FromSeconds(1));
        }

        var refused = await manager.SendMessageAsync(_alice, Direct(_bob, "over"));

        Assert.True(refused.IsError);
        Assert.Equal(MessagingManager.MessageRateLimitedErrorCode, refused.ErrorCode);
        var retry = int.Parse(refused.MetaData[MessagingManager.RetryAfterSecondsKey]);
        Assert.InRange(retry, 1, 60);
        Assert.Equal(3, (await manager.GetMessagesSinceAsync(_bob, null, 50)).Result.Messages.Count);
        Assert.DoesNotContain("over", (await manager.GetMessagesSinceAsync(_bob, null, 50)).Result.Messages.Select(m => m.Content));

        clock.Advance(TimeSpan.FromSeconds(retry));
        var resumed = await manager.SendMessageAsync(_alice, Direct(_bob, "again"));
        Assert.False(resumed.IsError, resumed.Message);
    }

    [Fact]
    public async Task Send_ThePerDayLimitHoldsEvenWhenEveryMinuteIsQuiet()
    {
        var clock = new TestClock();
        var manager = NewMessaging(new MessagingSettings { MaxSendsPerMinute = 3, MaxSendsPerDay = 5 }, clock.Read);
        for (var i = 0; i < 5; i++)
        {
            Assert.False((await manager.SendMessageAsync(_alice, Direct(_bob))).IsError);
            clock.Advance(TimeSpan.FromMinutes(2));
        }

        var refused = await manager.SendMessageAsync(_alice, Direct(_bob));

        Assert.True(refused.IsError);
        Assert.Equal(MessagingManager.MessageRateLimitedErrorCode, refused.ErrorCode);
        Assert.InRange(int.Parse(refused.MetaData[MessagingManager.RetryAfterSecondsKey]), 1, 24 * 60 * 60);
        clock.Advance(TimeSpan.FromHours(24));
        Assert.False((await manager.SendMessageAsync(_alice, Direct(_bob))).IsError);
    }

    [Fact]
    public async Task Send_TheLimitIsPerSender_AndAReplayOfAStoredSendIsNotCounted()
    {
        var clock = new TestClock();
        var manager = NewMessaging(new MessagingSettings { MaxSendsPerMinute = 2, MaxSendsPerDay = 100 }, clock.Read);
        var last = Direct(_bob, "last");
        Assert.False((await manager.SendMessageAsync(_alice, Direct(_bob))).IsError);
        Assert.False((await manager.SendMessageAsync(_alice, last)).IsError);

        Assert.True((await manager.SendMessageAsync(_alice, Direct(_bob))).IsError);
        var replay = await manager.SendMessageAsync(_alice, last);
        var other = await manager.SendMessageAsync(_carol, Direct(_bob));

        Assert.False(replay.IsError, replay.Message);
        Assert.Equal(last.Id, replay.Result.Id);
        Assert.False(other.IsError, other.Message);
    }

    [Fact]
    public async Task Send_GroupSendsAndTheLegacySendEntryPointShareTheSameLimit()
    {
        var clock = new TestClock();
        var manager = NewMessaging(new MessagingSettings { MaxSendsPerMinute = 2, MaxSendsPerDay = 100 }, clock.Read);
        var group = (await manager.CreateGroupAsync(_alice, "Quota", new[] { _bob })).Result.Id;
        Assert.False((await manager.SendMessageAsync(_alice, new MessageSendRequest { Id = Guid.NewGuid(), ConversationId = group, Content = "g" })).IsError);
        Assert.False((await manager.SendMessageToAvatarAsync(_alice, _bob, "direct")).Result is false);

        var viaId = await manager.SendMessageAsync(_alice, Direct(_bob));
        var viaLegacy = await manager.SendMessageToAvatarAsync(_alice, _bob, "again");

        Assert.Equal(MessagingManager.MessageRateLimitedErrorCode, viaId.ErrorCode);
        Assert.Equal(MessagingManager.MessageRateLimitedErrorCode, viaLegacy.ErrorCode);
    }

    [Fact]
    public async Task Chat_TheSendPastTheLimitIsRefusedTheSameWay_AndResumesAfterTheWindow()
    {
        var clock = new TestClock();
        var dna = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS
        {
            HyperDriveMode = HyperDriveModes.V2, StorageProviders = new StorageProviderSettings(), Security = new SecuritySettings { RecordIdKey = "messaging-test-record-id-key" },
            Messaging = new MessagingSettings { MaxSendsPerMinute = 3, MaxSendsPerDay = 100 }
        } };
        var chat = new ChatManager(_provider, dna, _providers, clock.Read);
        var session = await chat.StartNewChatSessionAsync(new List<Guid> { _alice, _bob });
        Assert.False(session.IsError, session.Message);
        for (var i = 0; i < 3; i++)
        {
            Assert.False((await chat.SendMessageAsync(session.Result, _alice, "c" + i)).IsError);
            clock.Advance(TimeSpan.FromSeconds(1));
        }

        var refused = await chat.SendMessageAsync(session.Result, _alice, "over");

        Assert.True(refused.IsError);
        Assert.Equal(MessagingManager.MessageRateLimitedErrorCode, refused.ErrorCode);
        Assert.InRange(int.Parse(refused.MetaData[MessagingManager.RetryAfterSecondsKey]), 1, 60);
        Assert.False((await chat.SendMessageAsync(session.Result, _bob, "other sender")).IsError);
        clock.Advance(TimeSpan.FromSeconds(61));
        Assert.False((await chat.SendMessageAsync(session.Result, _alice, "again")).IsError);
    }

    [Fact]
    public async Task GroupInvitations_ThePerDayLimitCountsPeopleInvitedAtCreateAndAdd()
    {
        var clock = new TestClock();
        var manager = NewMessaging(new MessagingSettings { MaxGroupInvitesPerDay = 3 }, clock.Read);
        var created = await manager.CreateGroupAsync(_alice, "Invites", new[] { Guid.NewGuid(), Guid.NewGuid() });
        Assert.False(created.IsError, created.Message);

        var tooMany = await manager.AddGroupMembersAsync(_alice, created.Result.Id, new[] { Guid.NewGuid(), Guid.NewGuid() });
        var refusedGroup = await manager.CreateGroupAsync(_alice, "Second", new[] { Guid.NewGuid(), Guid.NewGuid() });
        var oneMore = await manager.AddGroupMembersAsync(_alice, created.Result.Id, new[] { Guid.NewGuid() });
        var other = await manager.CreateGroupAsync(_bob, "Other creator", new[] { Guid.NewGuid(), Guid.NewGuid() });

        Assert.Equal(MessagingManager.MessageRateLimitedErrorCode, tooMany.ErrorCode);
        Assert.Equal(MessagingManager.MessageRateLimitedErrorCode, refusedGroup.ErrorCode);
        Assert.InRange(int.Parse(tooMany.MetaData[MessagingManager.RetryAfterSecondsKey]), 1, 24 * 60 * 60);
        Assert.False(oneMore.IsError, oneMore.Message);
        Assert.False(other.IsError, other.Message);
        Assert.Equal(3, (await manager.GetGroupAsync(_alice, created.Result.Id)).Result.PendingParticipantIds.Count);
        clock.Advance(TimeSpan.FromHours(25));
        Assert.False((await manager.CreateGroupAsync(_alice, "Later", new[] { Guid.NewGuid(), Guid.NewGuid() })).IsError);
    }
}
