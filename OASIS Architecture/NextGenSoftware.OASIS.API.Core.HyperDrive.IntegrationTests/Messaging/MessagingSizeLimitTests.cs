using NextGenSoftware.OASIS.API.Core.Managers;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.HyperDrive.IntegrationTests.Messaging;

/// <summary>
/// The server bounds what one send may store, so a single account cannot push megabytes into another avatar's
/// history. Plaintext bodies follow the Edge client limit; end-to-end envelopes may be larger because they carry a
/// wrapped key per recipient device.
/// </summary>
public sealed partial class MessagingSqliteTests
{
    [Fact]
    public async Task Send_RefusesAPlaintextBodyOverTheLimit_AndStoresNothing()
    {
        var id = Guid.NewGuid();
        var sent = await _messaging.SendMessageAsync(_alice,
            new MessageSendRequest { Id = id, ToAvatarId = _bob, Content = new string('x', 1_000_000) });

        Assert.True(sent.IsError);
        Assert.Equal(MessagingManager.MessageTooLargeErrorCode, sent.ErrorCode);
        var bob = await _messaging.GetMessagesSinceAsync(_bob, null, 50);
        Assert.DoesNotContain(bob.Result.Messages, m => m.Id == id);
    }

    [Fact]
    public async Task Send_AcceptsBodiesUpToEachLimit()
    {
        var plain = await _messaging.SendMessageAsync(_alice, new MessageSendRequest
            { Id = Guid.NewGuid(), ToAvatarId = _bob, Content = new string('x', MessagingManager.MaxContentLength) });
        Assert.False(plain.IsError, plain.Message);

        var envelope = await _messaging.SendMessageAsync(_alice, new MessageSendRequest
            { Id = Guid.NewGuid(), ToAvatarId = _bob, Content = "oasis-e2e:v1:" + new string('A', 200_000) });
        Assert.False(envelope.IsError, envelope.Message);
    }

    [Fact]
    public async Task Send_RefusesAnOversizedEnvelope()
    {
        var sent = await _messaging.SendMessageAsync(_alice, new MessageSendRequest
        {
            Id = Guid.NewGuid(), ToAvatarId = _bob,
            Content = "oasis-e2e:v1:" + new string('A', MessagingManager.MaxEncryptedContentLength)
        });
        Assert.True(sent.IsError);
        Assert.Equal(MessagingManager.MessageTooLargeErrorCode, sent.ErrorCode);
    }

    [Fact]
    public async Task Send_RefusesOversizedMetadata()
    {
        var sent = await _messaging.SendMessageAsync(_alice, new MessageSendRequest
        {
            Id = Guid.NewGuid(), ToAvatarId = _bob, Content = "hi",
            Metadata = new Dictionary<string, object> { ["note"] = new string('m', MessagingManager.MaxMetadataLength + 1) }
        });
        Assert.True(sent.IsError);
        Assert.Equal(MessagingManager.MessageTooLargeErrorCode, sent.ErrorCode);
    }

    [Fact]
    public async Task LegacySend_RefusesAnOversizedBody()
    {
        var sent = await _messaging.SendMessageToAvatarAsync(_alice, _bob, new string('x', MessagingManager.MaxContentLength + 1));
        Assert.True(sent.IsError);
        Assert.Equal(MessagingManager.MessageTooLargeErrorCode, sent.ErrorCode);
    }
}
