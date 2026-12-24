using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.HyperDrive.IntegrationTests.Messaging;

/// <summary>
/// WEB4 runs several instances over one store, so sends that arrive together must not each pass the limit check
/// before any of them is stored. Each test lets one send decide, then, before that send writes, has other instances
/// use the whole allowance (the interleaving two replicas produce): the waiting send must be refused and exactly
/// the limit may be stored.
/// </summary>
public sealed partial class MessagingSqliteTests
{
    /// <summary>Runs <paramref name="competing"/> once, at the first write the manager is about to make.</summary>
    private static void CompeteOnce(Action<Action<Guid>> install, Func<Task> competing)
    {
        var ran = false;
        install(_ =>
        {
            if (ran) return;
            ran = true;
            Task.Run(competing).GetAwaiter().GetResult();
        });
    }

    private async Task<int> InboxSizeAsync(MessagingManager reader, Guid avatar) =>
        (await reader.GetMessagesSinceAsync(avatar, null, 200)).Result.Messages.Count;

    private static async Task SendManyAsync(MessagingManager from, Guid sender, Guid to, int count, string tag)
    {
        for (var i = 0; i < count; i++)
        {
            var sent = await from.SendMessageAsync(sender, Direct(to, tag + i));
            Assert.False(sent.IsError, sent.Message);
        }
    }

    [Fact]
    public async Task ConcurrentSends_ThePerMinuteAllowanceUsedMeanwhile_RefusesTheWaitingSend()
    {
        const int limit = 5;
        var settings = new MessagingSettings { MaxSendsPerMinute = limit, MaxSendsPerDay = 1000 };
        var waiting = NewMessaging(settings);
        var other = NewMessaging(settings);
        CompeteOnce(hook => waiting.BeforeRecordWrite = hook, () => SendManyAsync(other, _alice, _bob, limit, "other"));

        var refused = await waiting.SendMessageAsync(_alice, Direct(_bob, "waiting"));

        Assert.True(refused.IsError, "The send went through although the allowance was used by another instance.");
        Assert.Equal(MessagingManager.MessageRateLimitedErrorCode, refused.ErrorCode);
        Assert.InRange(int.Parse(refused.MetaData[MessagingManager.RetryAfterSecondsKey]), 1, 60);
        Assert.Equal(limit, await InboxSizeAsync(_messaging, _bob));
    }

    [Fact]
    public async Task ConcurrentSends_ThePerDayAllowanceUsedMeanwhile_RefusesTheWaitingSend()
    {
        const int limit = 4;
        var settings = new MessagingSettings { MaxSendsPerMinute = 100, MaxSendsPerDay = limit };
        var waiting = NewMessaging(settings);
        var other = NewMessaging(settings);
        CompeteOnce(hook => waiting.BeforeRecordWrite = hook, () => SendManyAsync(other, _alice, _bob, limit, "other"));

        var refused = await waiting.SendMessageToAvatarAsync(_alice, _bob, "waiting");

        Assert.True(refused.IsError, "The send went through although the allowance was used by another instance.");
        Assert.Equal(MessagingManager.MessageRateLimitedErrorCode, refused.ErrorCode);
        Assert.Equal(limit, await InboxSizeAsync(_messaging, _bob));
    }

    [Fact]
    public async Task ConcurrentSends_OnTheLegacyPipeline_AreHeldToTheLimitToo()
    {
        const int limit = 5;
        var legacyDna = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS
            { StorageProviders = new StorageProviderSettings(), Security = new SecuritySettings { RecordIdKey = "messaging-test-record-id-key" }, Messaging = new MessagingSettings { MaxSendsPerMinute = limit, MaxSendsPerDay = 1000 } } };
        var waiting = new MessagingManager(_provider, legacyDna, _legacyProviders);
        var other = new MessagingManager(_provider, legacyDna, _legacyProviders);
        CompeteOnce(hook => waiting.BeforeRecordWrite = hook, () => SendManyAsync(other, _alice, _bob, limit, "other"));

        var refused = await waiting.SendMessageAsync(_alice, Direct(_bob, "waiting"));

        Assert.True(refused.IsError, "The send went through although the allowance was used by another instance.");
        Assert.Equal(MessagingManager.MessageRateLimitedErrorCode, refused.ErrorCode);
        Assert.Equal(limit, await InboxSizeAsync(other, _bob));
    }

    [Fact]
    public async Task ConcurrentSends_ChatAndDirectShareOneAllowance_WhicheverIsWaiting()
    {
        const int limit = 5;
        var settings = new MessagingSettings { MaxSendsPerMinute = limit, MaxSendsPerDay = 1000 };
        var dna = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS
            { HyperDriveMode = HyperDriveModes.V2, StorageProviders = new StorageProviderSettings(), Security = new SecuritySettings { RecordIdKey = "messaging-test-record-id-key" }, Messaging = settings } };
        var chat = new ChatManager(_provider, dna, _providers, null);
        var session = await chat.StartNewChatSessionAsync(new List<Guid> { _alice, _bob });
        Assert.False(session.IsError, session.Message);
        var other = NewMessaging(settings);
        CompeteOnce(hook => chat.BeforeRecordWrite = hook, () => SendManyAsync(other, _alice, _bob, limit, "other"));

        var refused = await chat.SendMessageAsync(session.Result, _alice, "waiting chat");

        Assert.True(refused.IsError, "The chat message went through although the allowance was used by another instance.");
        Assert.Equal(MessagingManager.MessageRateLimitedErrorCode, refused.ErrorCode);
        Assert.Equal(limit, await InboxSizeAsync(_messaging, _bob));
    }

    [Fact]
    public async Task ConcurrentSends_ADirectSendWaitingBehindChatMessages_IsRefused()
    {
        const int limit = 3;
        var settings = new MessagingSettings { MaxSendsPerMinute = limit, MaxSendsPerDay = 1000 };
        var dna = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS
            { HyperDriveMode = HyperDriveModes.V2, StorageProviders = new StorageProviderSettings(), Security = new SecuritySettings { RecordIdKey = "messaging-test-record-id-key" }, Messaging = settings } };
        var chat = new ChatManager(_provider, dna, _providers, null);
        var session = await chat.StartNewChatSessionAsync(new List<Guid> { _alice, _bob });
        Assert.False(session.IsError, session.Message);
        var waiting = NewMessaging(settings);
        CompeteOnce(hook => waiting.BeforeRecordWrite = hook, async () =>
        {
            for (var i = 0; i < limit; i++)
                Assert.False((await chat.SendMessageAsync(session.Result, _alice, "chat" + i)).IsError);
        });

        var refused = await waiting.SendMessageAsync(_alice, Direct(_bob, "waiting"));

        Assert.True(refused.IsError, "The send went through although chat messages used the allowance meanwhile.");
        Assert.Equal(MessagingManager.MessageRateLimitedErrorCode, refused.ErrorCode);
        Assert.Equal(0, await InboxSizeAsync(_messaging, _bob));
    }

    [Fact]
    public async Task ConcurrentGroupInvitations_TheAllowanceUsedMeanwhile_RefusesTheWaitingCreate()
    {
        const int limit = 3;
        var settings = new MessagingSettings { MaxGroupInvitesPerDay = limit };
        var waiting = NewMessaging(settings);
        var other = NewMessaging(settings);
        CompeteOnce(hook => waiting.BeforeRecordWrite = hook, async () =>
        {
            for (var i = 0; i < limit; i++)
                Assert.False((await other.CreateGroupAsync(_alice, "Other " + i, new[] { Guid.NewGuid() })).IsError);
        });

        var refused = await waiting.CreateGroupAsync(_alice, "Waiting", new[] { Guid.NewGuid() });

        Assert.True(refused.IsError, "The group was created although the invitation allowance was used by another instance.");
        Assert.Equal(MessagingManager.MessageRateLimitedErrorCode, refused.ErrorCode);
        Assert.Equal(limit, (await _messaging.GetConversationsAsync(_alice)).Result.Count);
    }

    [Fact]
    public async Task ConcurrentSends_ASenderWithNoLimitsIsNeverCounted()
    {
        var waiting = NewMessaging(new MessagingSettings { MaxSendsPerMinute = 0, MaxSendsPerDay = 0, MaxGroupInvitesPerDay = 0 });
        for (var i = 0; i < 5; i++)
            Assert.False((await waiting.SendMessageAsync(_alice, Direct(_bob, "free" + i))).IsError);
        Assert.False((await waiting.CreateGroupAsync(_alice, "Free", new[] { Guid.NewGuid() })).IsError);
        Assert.Equal(5, await InboxSizeAsync(_messaging, _bob));
    }

    [Fact]
    public async Task Allowance_CannotBeResetOrForgedThroughAnOrdinarySave()
    {
        var manager = NewMessaging(new MessagingSettings { MaxSendsPerMinute = 1, MaxSendsPerDay = 1000 });
        Assert.False((await manager.SendMessageAsync(_alice, Direct(_bob, "one"))).IsError);
        var allowance = MessageSendQuota.RecordId(_holons.OASISDNA.OASIS.Security.RecordIdKey, MessageSendQuota.SendKind, _alice);

        var reset = Record(allowance, ("oasisEntityType", "messagingQuota"));
        var forged = Record(Guid.NewGuid(), ("oasisEntityType", "messagingQuota"));

        Assert.True((await _holons.SaveHolonAsync(reset, _alice)).IsError);
        Assert.True((await _legacy.SaveHolonAsync(forged, _alice)).IsError);
        Assert.True((await manager.SendMessageAsync(_alice, Direct(_bob, "two"))).IsError);
    }
}
