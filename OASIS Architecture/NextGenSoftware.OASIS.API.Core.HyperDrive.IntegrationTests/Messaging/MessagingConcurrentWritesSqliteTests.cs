using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.HyperDrive.IntegrationTests.Messaging;

/// <summary>
/// WEB4 can run as several instances over one store, so a process lock cannot order the writers of a record. Each
/// change is written against the revision it was decided on: a change another instance committed in between is never
/// undone, the losing change is decided again on the newer record.
/// </summary>
public sealed partial class MessagingSqliteTests
{
    /// <summary>Runs <paramref name="competing"/> once, after <paramref name="manager"/> decided its change to <paramref name="recordId"/> and before it writes it.</summary>
    private static Func<bool> Interleave(MessagingManager manager, Guid recordId, Func<Task<bool>> competing)
    {
        var ran = false;
        manager.BeforeRecordWrite = id =>
        {
            if (id != recordId || ran) return;
            ran = true;
            Assert.True(Task.Run(competing).GetAwaiter().GetResult(), "The competing change failed.");
        };
        return () => ran;
    }

    [Fact]
    public async Task ConcurrentWrites_AnAcceptanceCommittedByAnotherInstanceMeanwhile_IsNotUndone()
    {
        var group = (await _messaging.CreateGroupAsync(_alice, "Two at once", new[] { _bob, _carol })).Result.Id;
        var bobsInstance = NewMessaging(NoLimits);
        var carolsInstance = NewMessaging(NoLimits);
        var interleaved = Interleave(bobsInstance, group,
            async () => !(await carolsInstance.AcceptGroupInvitationAsync(_carol, group)).IsError);

        var accepted = await bobsInstance.AcceptGroupInvitationAsync(_bob, group);

        Assert.False(accepted.IsError, accepted.Message);
        Assert.True(interleaved());
        var stored = (await _messaging.GetGroupAsync(_alice, group)).Result;
        Assert.Contains(_bob, stored.ParticipantIds);
        Assert.Contains(_carol, stored.ParticipantIds);
        Assert.Empty(stored.PendingParticipantIds);
    }

    [Fact]
    public async Task ConcurrentWrites_AReceiptCommittedByAnotherInstanceMeanwhile_IsNotUndone()
    {
        var group = (await _messaging.CreateGroupAsync(_alice, "Receipts", new[] { _bob, _carol })).Result.Id;
        await _messaging.AcceptGroupInvitationAsync(_bob, group);
        await _messaging.AcceptGroupInvitationAsync(_carol, group);
        var sent = await _messaging.SendMessageAsync(_alice, new MessageSendRequest { Id = Guid.NewGuid(), ConversationId = group, Content = "read me" });
        Assert.False(sent.IsError, sent.Message);
        var bobsInstance = NewMessaging(NoLimits);
        var carolsInstance = NewMessaging(NoLimits);
        var interleaved = Interleave(bobsInstance, sent.Result.Id,
            async () => !(await carolsInstance.MarkMessagesAsReadAsync(_carol, new List<Guid> { sent.Result.Id })).IsError);

        var read = await bobsInstance.MarkMessagesAsReadAsync(_bob, new List<Guid> { sent.Result.Id });

        Assert.False(read.IsError, read.Message);
        Assert.True(interleaved());
        var stored = Assert.Single((await _messaging.GetGroupMessagesAsync(_alice, group)).Result);
        Assert.Contains(_bob, stored.ReadBy);
        Assert.Contains(_carol, stored.ReadBy);
    }

    [Fact]
    public async Task ConcurrentWrites_ANewerMessageCommittedMeanwhile_StaysTheConversationsNewest()
    {
        var bobsInstance = NewMessaging(NoLimits);
        var alicesInstance = NewMessaging(NoLimits);
        var conversation = MessagingConversation.DirectId(_alice, _bob);
        Guid newer = Guid.NewGuid();
        var interleaved = Interleave(bobsInstance, conversation, async () =>
            !(await alicesInstance.SendMessageAsync(_alice, new MessageSendRequest { Id = newer, ToAvatarId = _bob, Content = "newer" })).IsError);

        var older = await bobsInstance.SendMessageAsync(_bob, new MessageSendRequest { Id = Guid.NewGuid(), ToAvatarId = _alice, Content = "older" });

        Assert.False(older.IsError, older.Message);
        Assert.True(interleaved());
        var summary = Assert.Single((await _messaging.GetConversationsAsync(_alice)).Result);
        Assert.Equal(newer, summary.LastMessage.Id);
    }

    [Fact]
    public async Task ConcurrentWrites_OnTheLegacyPipeline_AreCheckedAgainstTheStoredRevisionToo()
    {
        var legacyDna = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS
            { StorageProviders = new StorageProviderSettings(), Security = new SecuritySettings { RecordIdKey = "messaging-test-record-id-key" }, Messaging = NoLimits } };
        var creator = new MessagingManager(_provider, legacyDna, _legacyProviders);
        var created = await creator.CreateGroupAsync(_alice, "Legacy", new[] { _bob, _carol });
        Assert.False(created.IsError, created.Message);
        var group = created.Result.Id;
        var bobsInstance = new MessagingManager(_provider, legacyDna, _legacyProviders);
        var carolsInstance = new MessagingManager(_provider, legacyDna, _legacyProviders);
        var interleaved = Interleave(bobsInstance, group,
            async () => !(await carolsInstance.AcceptGroupInvitationAsync(_carol, group)).IsError);

        var accepted = await bobsInstance.AcceptGroupInvitationAsync(_bob, group);

        Assert.False(accepted.IsError, accepted.Message);
        Assert.True(interleaved());
        var stored = (await creator.GetGroupAsync(_alice, group)).Result;
        Assert.Contains(_bob, stored.ParticipantIds);
        Assert.Contains(_carol, stored.ParticipantIds);
    }
}
