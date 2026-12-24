using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.HyperDrive.IntegrationTests.Messaging;

/// <summary>Group membership needs the invited avatar's consent: until it accepts, it is only invited and sees nothing of the group.</summary>
public sealed partial class MessagingSqliteTests
{
    [Fact]
    public async Task Group_AnInvitedAvatarSeesNeitherTheGroupNorItsMessages_UntilItAccepts()
    {
        var created = await _messaging.CreateGroupAsync(_alice, "Invite only", new[] { _bob });
        Assert.False(created.IsError, created.Message);
        var group = created.Result.Id;
        Assert.Equal(new[] { _alice }, created.Result.ParticipantIds);
        Assert.Equal(new[] { _bob }, created.Result.PendingParticipantIds);
        Assert.False((await _messaging.SendMessageAsync(_alice,
            new MessageSendRequest { Id = Guid.NewGuid(), ConversationId = group, Content = "before" })).IsError);

        Assert.DoesNotContain(group, (await _messaging.GetGroupsAsync(_bob)).Result.Select(g => g.Id));
        Assert.True((await _messaging.GetGroupAsync(_bob, group)).IsError);
        Assert.True((await _messaging.GetGroupMessagesAsync(_bob, group)).IsError);
        Assert.Empty((await _messaging.GetMessagesAsync(_bob)).Result);
        Assert.Empty((await _messaging.GetMessagesSinceAsync(_bob, null, 50)).Result.Messages);
        Assert.Empty((await _messaging.GetConversationsAsync(_bob)).Result);
        Assert.True((await _messaging.SendMessageAsync(_bob,
            new MessageSendRequest { Id = Guid.NewGuid(), ConversationId = group, Content = "not yet" })).IsError);
        var invitation = Assert.Single((await _messaging.GetGroupInvitationsAsync(_bob)).Result);
        Assert.Equal(group, invitation.ConversationId);
        Assert.Equal("Invite only", invitation.Title);
        Assert.Equal(_alice, invitation.InvitedByAvatarId);

        var accepted = await _messaging.AcceptGroupInvitationAsync(_bob, group);
        Assert.False(accepted.IsError, accepted.Message);
        Assert.Contains(_bob, accepted.Result.ParticipantIds);
        Assert.DoesNotContain(_bob, accepted.Result.PendingParticipantIds);
        Assert.Contains(group, (await _messaging.GetGroupsAsync(_bob)).Result.Select(g => g.Id));
        Assert.Equal("before", Assert.Single((await _messaging.GetGroupMessagesAsync(_bob, group)).Result).Content);
        Assert.Empty((await _messaging.GetGroupInvitationsAsync(_bob)).Result);
        Assert.False((await _messaging.SendMessageAsync(_bob,
            new MessageSendRequest { Id = Guid.NewGuid(), ConversationId = group, Content = "now" })).IsError);
    }

    [Fact]
    public async Task Group_ResendingTheSameRequestMakesOneGroup()
    {
        var first = await _messaging.CreateGroupAsync(_alice, "Once", new[] { _bob }, "op-1");
        var again = await _messaging.CreateGroupAsync(_alice, "Once", new[] { _bob }, "op-1");
        var other = await _messaging.CreateGroupAsync(_alice, "Once", new[] { _bob }, "op-2");

        Assert.False(again.IsError, again.Message);
        Assert.Equal(first.Result.Id, again.Result.Id);
        Assert.NotEqual(first.Result.Id, other.Result.Id);
        Assert.Equal(2, (await _messaging.GetGroupInvitationsAsync(_bob)).Result.Count());
    }

    [Fact]
    public async Task Group_AReusedKeyForADifferentRequestIsRefused()
    {
        var first = await _messaging.CreateGroupAsync(_alice, "Once", new[] { _bob }, "op-1");
        var renamed = await _messaging.CreateGroupAsync(_alice, "Twice", new[] { _bob }, "op-1");

        Assert.False(first.IsError, first.Message);
        Assert.True(renamed.IsError);
    }

    [Fact]
    public async Task Group_DecliningRemovesTheInvitation_AndTheGroupStaysClosed()
    {
        var group = (await _messaging.CreateGroupAsync(_alice, "Declined", new[] { _bob })).Result.Id;

        var declined = await _messaging.DeclineGroupInvitationAsync(_bob, group);

        Assert.False(declined.IsError, declined.Message);
        Assert.Empty((await _messaging.GetGroupInvitationsAsync(_bob)).Result);
        Assert.True((await _messaging.GetGroupAsync(_bob, group)).IsError);
        var stored = (await _messaging.GetGroupAsync(_alice, group)).Result;
        Assert.DoesNotContain(_bob, stored.PendingParticipantIds);
        Assert.DoesNotContain(_bob, stored.ParticipantIds);
        Assert.True((await _messaging.AcceptGroupInvitationAsync(_bob, group)).IsError);
    }

    [Fact]
    public async Task Group_OnlyTheInvitedAvatarCanAcceptOrDecline()
    {
        var group = (await _messaging.CreateGroupAsync(_alice, "Closed", new[] { _bob })).Result.Id;

        var stranger = await _messaging.AcceptGroupInvitationAsync(_carol, group);
        var strangerDecline = await _messaging.DeclineGroupInvitationAsync(_carol, group);
        var missing = await _messaging.AcceptGroupInvitationAsync(_bob, Guid.NewGuid());

        Assert.True(stranger.IsError);
        Assert.Equal(MessagingManager.GroupInvitationNotFoundErrorCode, stranger.ErrorCode);
        Assert.True(strangerDecline.IsError);
        Assert.True(missing.IsError);
        var stored = (await _messaging.GetGroupAsync(_alice, group)).Result;
        Assert.DoesNotContain(_carol, stored.ParticipantIds);
        Assert.Equal(new[] { _bob }, stored.PendingParticipantIds);
        Assert.Empty((await _messaging.GetGroupsAsync(_carol)).Result);
    }

    [Fact]
    public async Task Group_FanOutGoesToAcceptedMembersOnly()
    {
        var group = (await _messaging.CreateGroupAsync(_alice, "Fan out", new[] { _bob, _carol })).Result.Id;
        await _messaging.AcceptGroupInvitationAsync(_bob, group);
        var recipients = new List<Guid>();
        void Capture(Message message, IReadOnlyList<Guid> to) { if (message.ConversationId == group) recipients.AddRange(to); }
        _messaging.MessageStored += Capture;
        try
        {
            var sent = await _messaging.SendMessageAsync(_alice,
                new MessageSendRequest { Id = Guid.NewGuid(), ConversationId = group, Content = "hello" });
            Assert.False(sent.IsError, sent.Message);
        }
        finally { _messaging.MessageStored -= Capture; }

        Assert.Equal(new[] { _bob }, recipients);
        Assert.Empty((await _messaging.GetNotificationsAsync(_carol)).Result);
        Assert.Single((await _messaging.GetNotificationsAsync(_bob)).Result);
        Assert.Empty((await _messaging.GetMessagesAsync(_carol)).Result);
    }

    [Fact]
    public async Task Group_AddingMembersInvitesThem_AndTheLimitCountsAcceptedAndPending()
    {
        var group = (await _messaging.CreateGroupAsync(_alice, "Added", new[] { _bob })).Result.Id;

        var added = await _messaging.AddGroupMembersAsync(_alice, group, new[] { _carol });

        Assert.False(added.IsError, added.Message);
        Assert.DoesNotContain(_carol, added.Result.ParticipantIds);
        Assert.Contains(_carol, added.Result.PendingParticipantIds);
        Assert.Single((await _messaging.GetGroupInvitationsAsync(_carol)).Result);
        Assert.True((await _messaging.GetGroupAsync(_carol, group)).IsError);

        // The invitation quota is not what is under test here, so this manager has it off.
        var big = NewMessaging(new MessagingSettings { MaxGroupInvitesPerDay = 0 });
        var tooMany = Enumerable.Range(0, MessagingManager.MaxGroupMembers).Select(_ => Guid.NewGuid()).ToList();
        var full = await big.CreateGroupAsync(_alice, "Too big", tooMany);
        Assert.True(full.IsError);
        var nearly = await big.CreateGroupAsync(_alice, "Nearly full", tooMany.Take(MessagingManager.MaxGroupMembers - 2));
        Assert.False(nearly.IsError, nearly.Message);
        Assert.True((await big.AddGroupMembersAsync(_alice, nearly.Result.Id, new[] { Guid.NewGuid(), Guid.NewGuid() })).IsError);
        Assert.False((await big.AddGroupMembersAsync(_alice, nearly.Result.Id, new[] { Guid.NewGuid() })).IsError);
    }

    [Fact]
    public async Task Group_AnAcceptedMemberCanLeave_AndTheCreatorCanStillInviteThemAgain()
    {
        var group = (await _messaging.CreateGroupAsync(_alice, "Rejoin", new[] { _bob })).Result.Id;
        await _messaging.AcceptGroupInvitationAsync(_bob, group);
        Assert.False((await _messaging.LeaveGroupAsync(_bob, group)).IsError);

        var again = await _messaging.AddGroupMembersAsync(_alice, group, new[] { _bob });

        Assert.False(again.IsError, again.Message);
        Assert.Equal(new[] { _bob }, again.Result.PendingParticipantIds);
        Assert.True((await _messaging.GetGroupAsync(_bob, group)).IsError);
    }
}
