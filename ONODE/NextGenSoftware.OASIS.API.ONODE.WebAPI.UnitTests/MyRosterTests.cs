using System;
using System.Linq;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Controllers;
using Xunit;

public class MyRosterTests
{
    [Fact]
    public void OnlySharedClansContributeAndOwnerWinsDuplicates()
    {
        var me = Guid.NewGuid();
        var friend = Guid.NewGuid();
        var clans = new[] {
            new Clan { OwnerAvatarId = me, MemberIds = new[] { friend, Guid.Empty } },
            new Clan { OwnerAvatarId = friend, MemberIds = new[] { me, friend } },
            new Clan { OwnerAvatarId = Guid.NewGuid(), MemberIds = new[] { friend } }
        };
        var page = ClanController.RosterPage(clans, me, null);
        Assert.Null(page.Next);
        Assert.Equal(2, page.Contacts.Length);
        Assert.Contains((me, true), page.Contacts);
        Assert.Contains((friend, true), page.Contacts);
        Assert.Empty(ClanController.RosterPage(clans, Guid.Empty, null).Contacts);
    }

    [Fact]
    public void PageCursorReturnsAllMembersExactlyOnce()
    {
        var ids = Enumerable.Range(0, 65).Select(_ => Guid.NewGuid()).ToArray();
        var clans = new[] { new Clan { OwnerAvatarId = ids[0], MemberIds = ids } };
        var a = ClanController.RosterPage(clans, ids[0], null);
        var b = ClanController.RosterPage(clans, ids[0], a.Next);
        var c = ClanController.RosterPage(clans, ids[0], b.Next);
        Assert.Null(c.Next);
        Assert.Single(c.Contacts);
        Assert.Equal(ids.OrderBy(x => x), a.Contacts.Concat(b.Contacts).Concat(c.Contacts).Select(m => m.Id));
    }
}
