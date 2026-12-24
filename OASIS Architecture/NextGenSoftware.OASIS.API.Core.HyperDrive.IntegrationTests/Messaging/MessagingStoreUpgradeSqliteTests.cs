using System.Globalization;
using Newtonsoft.Json;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.HyperDrive.IntegrationTests.Messaging;

/// <summary>
/// Records stored before the receipt-time, activity and direct-conversation keys existed are written here in exactly
/// that older shape, then read through the current read paths. They must be as visible as records written today.
/// </summary>
public sealed partial class MessagingSqliteTests
{
    // The record shapes messaging stored before this release.
    private static IHolon OlderMessageRecord(Message message, string? payload = null) => new Holon
    {
        Id = message.Id, Name = $"Message {message.Id}",
        MetaData = new Dictionary<string, object>
        {
            ["oasisEntityType"] = "message",
            ["messageFromAvatarId"] = message.FromAvatarId.ToString(),
            ["messageToAvatarId"] = message.ToAvatarId.ToString(),
            ["messageConversationId"] = message.EffectiveConversationId.ToString(),
            ["messagePayload"] = payload ?? JsonConvert.SerializeObject(message)
        }
    };

    private static IHolon OlderGroupRecord(Guid id, string title, Guid creator, Guid[] members, DateTime createdAt)
    {
        var metaData = new Dictionary<string, object>
        {
            ["oasisEntityType"] = "conversation",
            ["conversationPayload"] = JsonConvert.SerializeObject(new { Id = id, Title = title, CreatedByAvatarId = creator, CreatedAt = createdAt, ParticipantIds = members })
        };
        foreach (var member in members) metaData["conversationMember:" + member] = "1";
        return new Holon { Id = id, Name = $"Conversation {id}", MetaData = metaData };
    }

    private static Message OlderMessage(Guid from, Guid to, string content, DateTime at, Guid conversationId = default) => new()
    {
        Id = Guid.NewGuid(), FromAvatarId = from, ToAvatarId = to, Content = content, Timestamp = at,
        MessageType = conversationId == default ? MessagingType.Direct : MessagingType.Group, ConversationId = conversationId
    };

    private async Task StoreInOlderShapeAsync(IHolon holon, Guid owner)
    {
        var saved = await _holons.SaveSystemRecordAsync(holon, owner, saveChildren: false, recursive: false);
        Assert.False(saved.IsError, saved.Message);
    }

    [Fact]
    public async Task StoreUpgrade_MessagesAndConversationsOfTheOlderShape_AreVisibleThroughEveryReadPath()
    {
        var t0 = DateTime.UtcNow.AddMinutes(-30);
        var first = OlderMessage(_alice, _bob, "older one", t0);
        var second = OlderMessage(_bob, _alice, "older two", t0.AddMinutes(1));
        var group = Guid.NewGuid();
        var quietGroup = Guid.NewGuid();
        var inGroup = OlderMessage(_alice, Guid.Empty, "older group message", t0.AddMinutes(2), group);
        await StoreInOlderShapeAsync(OlderGroupRecord(group, "Older group", _alice, new[] { _alice, _bob }, t0.AddMinutes(-5)), _alice);
        await StoreInOlderShapeAsync(OlderGroupRecord(quietGroup, "Quiet group", _alice, new[] { _alice, _bob }, t0.AddMinutes(-10)), _alice);
        foreach (var message in new[] { first, second, inGroup })
            await StoreInOlderShapeAsync(OlderMessageRecord(message), message.FromAvatarId);
        // An unreadable older record of someone else must not stop the upgrade of everything else.
        var stranger = Guid.NewGuid();
        await StoreInOlderShapeAsync(OlderMessageRecord(OlderMessage(stranger, Guid.NewGuid(), "x", t0), "{not json"), stranger);

        var reader = NewMessaging(NoLimits);
        var since = await reader.GetMessagesSinceAsync(_bob, t0.AddSeconds(-1), 50);
        var newest = await reader.GetMessagesAsync(_bob, 2);
        var between = await reader.GetConversationAsync(_alice, _bob);
        var conversations = await reader.GetConversationsAsync(_bob);
        var groupMessages = await reader.GetGroupMessagesAsync(_bob, group);

        Assert.False(since.IsError, since.Message);
        Assert.Equal(new[] { first.Id, second.Id, inGroup.Id }, since.Result.Messages.Select(m => m.Id));
        Assert.False(newest.IsError, newest.Message);
        Assert.Equal(new[] { inGroup.Id, second.Id }, newest.Result.Select(m => m.Id));
        Assert.Equal(new[] { first.Id, second.Id }, between.Result.Select(m => m.Id));
        Assert.Equal(new[] { inGroup.Id }, groupMessages.Result.Select(m => m.Id));
        Assert.False(conversations.IsError, conversations.Message);
        var direct = Assert.Single(conversations.Result, c => !c.IsGroup);
        Assert.Equal(_alice, direct.OtherAvatarId);
        Assert.Equal(second.Id, direct.LastMessage.Id);
        var olderGroup = Assert.Single(conversations.Result, c => c.ConversationId == group);
        Assert.Equal(inGroup.Id, olderGroup.LastMessage.Id);
        Assert.Equal(new[] { group, direct.ConversationId, quietGroup }, conversations.Result.Select(c => c.ConversationId));

        // Every record now has the keys the reads use, so the upgrade has nothing left to do for them.
        foreach (var id in new[] { first.Id, second.Id, inGroup.Id })
            Assert.True((await _holons.LoadHolonAsync(id, loadChildren: false, recursive: false)).Result.MetaData.ContainsKey("messageReceivedTicks"));
        Assert.True((await _holons.LoadHolonAsync(quietGroup, loadChildren: false, recursive: false)).Result.MetaData.ContainsKey("conversationActivityTicks"));
        var again = await NewMessaging(NoLimits).GetConversationsAsync(_bob);
        Assert.Equal(conversations.Result.Select(c => (c.ConversationId, c.LastMessage?.Id)), again.Result.Select(c => (c.ConversationId, c.LastMessage?.Id)));
    }

    [Fact]
    public async Task StoreUpgrade_ChatMessagesOfTheOlderShape_CountTowardsTheSendLimit()
    {
        var now = DateTime.UtcNow;
        DateTime Clock() => now;
        var dna = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS
        {
            HyperDriveMode = HyperDriveModes.V2, StorageProviders = new StorageProviderSettings(), Security = new SecuritySettings { RecordIdKey = "messaging-test-record-id-key" },
            Messaging = new MessagingSettings { MaxSendsPerMinute = 1, MaxSendsPerDay = 0 }
        } };
        var session = await new ChatManager(_provider, dna, _providers, Clock).StartNewChatSessionAsync(new List<Guid> { _alice, _bob });
        Assert.False(session.IsError, session.Message);
        var sentAt = now.AddSeconds(-10);
        // What ChatManager stored for a message before the time key existed.
        await StoreInOlderShapeAsync(new Holon
        {
            Id = Guid.NewGuid(), Name = "Message older", Description = "older", CreatedDate = sentAt,
            MetaData = new Dictionary<string, object>
            {
                ["oasisEntityType"] = "chatMessage", ["MessageId"] = Guid.NewGuid().ToString(), ["SessionId"] = session.Result,
                ["SenderId"] = _alice.ToString(), ["MessageType"] = "Text",
                ["TimestampUtc"] = sentAt.ToString("O", CultureInfo.InvariantCulture), ["IsDelivered"] = bool.TrueString, ["IsRead"] = bool.FalseString
            }
        }, _alice);

        var refused = await new ChatManager(_provider, dna, _providers, Clock).SendMessageAsync(session.Result, _alice, "after the upgrade");

        Assert.True(refused.IsError);
        Assert.Equal(MessagingManager.MessageRateLimitedErrorCode, refused.ErrorCode);
    }
}
