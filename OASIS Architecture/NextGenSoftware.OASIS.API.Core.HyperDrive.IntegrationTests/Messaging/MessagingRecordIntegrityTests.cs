using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Managers;
using Newtonsoft.Json;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.HyperDrive.IntegrationTests.Messaging;

/// <summary>
/// Messaging, chat and gift records are written only by their own managers. An ordinary holon save, which is what
/// the public data API performs for any signed-in avatar, must not be able to create or change one, because the
/// managers find these records by metadata and trust what they hold.
/// </summary>
public sealed partial class MessagingSqliteTests
{
    private static Holon Record(Guid id, params (string Key, object Value)[] metadata)
    {
        var holon = new Holon { Id = id, Name = "record" };
        foreach (var (key, value) in metadata)
            holon.MetaData[key] = value;
        return holon;
    }

    [Fact]
    public async Task OrdinarySave_CannotPlantAConversation_ThatExposesTwoOtherAvatarsDirectMessages()
    {
        var sent = await _messaging.SendMessageAsync(_alice,
            new MessageSendRequest { Id = Guid.NewGuid(), ToAvatarId = _bob, Content = "private" });
        Assert.False(sent.IsError, sent.Message);

        var directId = MessagingConversation.DirectId(_alice, _bob);
        var fake = new ConversationInfo
        {
            Id = directId, Title = "x", CreatedByAvatarId = _carol, CreatedAt = DateTime.UtcNow,
            ParticipantIds = new List<Guid> { _alice, _bob, _carol }
        };
        var planted = await _holons.SaveHolonAsync(Record(directId,
            ("oasisEntityType", "conversation"),
            ("conversationPayload", JsonConvert.SerializeObject(fake)),
            ("conversationMember:" + _carol, "1")), _carol);

        Assert.True(planted.IsError);
        var carolSees = await _messaging.GetMessagesAsync(_carol);
        Assert.False(carolSees.IsError, carolSees.Message);
        Assert.DoesNotContain(carolSees.Result, m => m.Id == sent.Result.Id);
    }

    [Fact]
    public async Task OrdinarySave_CannotAddADeviceKeyToAnotherAvatar()
    {
        var deviceId = Guid.NewGuid();
        var key = new MessagingDeviceKey
            { DeviceId = deviceId, AvatarId = _alice, PublicKey = NewPublicKey(), CreatedAt = DateTime.UtcNow };
        var planted = await _holons.SaveHolonAsync(Record(deviceId,
            ("oasisEntityType", "messagingDeviceKey"),
            ("messagingDeviceKeyOwner:" + _alice, "1"),
            ("messagingDeviceKeyPayload", JsonConvert.SerializeObject(key))), _carol);

        Assert.True(planted.IsError);
        Assert.Empty((await _messaging.GetDeviceKeysAsync(_alice)).Result);
    }

    [Fact]
    public async Task OrdinarySave_CannotPlantAMessageFromAnotherAvatar()
    {
        var forged = new Message
        {
            Id = Guid.NewGuid(), FromAvatarId = _alice, ToAvatarId = _bob, Content = "forged",
            Timestamp = DateTime.UtcNow, ReceivedAt = DateTime.UtcNow,
            ConversationId = MessagingConversation.DirectId(_alice, _bob)
        };
        var planted = await _holons.SaveHolonAsync(Record(forged.Id,
            ("oasisEntityType", "message"),
            ("messageFromAvatarId", _alice.ToString()),
            ("messageToAvatarId", _bob.ToString()),
            ("messageConversationId", forged.ConversationId.ToString()),
            ("messagePayload", JsonConvert.SerializeObject(forged))), _carol);

        Assert.True(planted.IsError);
        Assert.DoesNotContain((await _messaging.GetMessagesAsync(_bob)).Result, m => m.Id == forged.Id);
    }

    [Theory]
    [InlineData("chatSession")]
    [InlineData("chatMessage")]
    [InlineData("gift")]
    [InlineData("Conversation")]
    public async Task OrdinarySave_RefusesEveryManagerOwnedRecordType(string entityType)
    {
        var planted = await _holons.SaveHolonAsync(Record(Guid.NewGuid(), ("oasisEntityType", entityType)), _carol);
        var legacy = await _legacy.SaveHolonAsync(Record(Guid.NewGuid(), ("oasisEntityType", entityType)), _carol);

        Assert.True(planted.IsError);
        Assert.True(legacy.IsError);
    }

    [Fact]
    public async Task OrdinarySave_RefusesAManagerOwnedRecordNestedAsAChild()
    {
        var parent = Record(Guid.NewGuid(), ("kind", "ordinary"));
        var attached = parent.AddHolon(Record(Guid.NewGuid(), ("oasisEntityType", "message")), _carol, saveHolon: false);
        Assert.False(attached.IsError, attached.Message);

        Assert.True((await _holons.SaveHolonAsync(parent, _carol)).IsError);
    }

    [Fact]
    public async Task OrdinarySave_StillSavesOrdinaryHolons()
    {
        var saved = await _holons.SaveHolonAsync(Record(Guid.NewGuid(), ("oasisEntityType", "note")), _carol);
        Assert.False(saved.IsError, saved.Message);
    }

    [Fact]
    public async Task Send_CannotReuseTheIdOfAnExistingNonMessageRecord()
    {
        var device = new PublishDeviceKeyRequest { DeviceId = Guid.NewGuid(), PublicKey = NewPublicKey() };
        Assert.False((await _messaging.PublishDeviceKeyAsync(_alice, device)).IsError);

        var overwrite = await _messaging.SendMessageAsync(_carol,
            new MessageSendRequest { Id = device.DeviceId, ToAvatarId = _alice, Content = "x" });

        Assert.True(overwrite.IsError);
        var keys = await _messaging.GetDeviceKeysAsync(_alice);
        Assert.Equal(device.PublicKey, Assert.Single(keys.Result).PublicKey);
    }
}
