using System.Reflection;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Controllers;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

public class ClanReadAuthorizationTests
{
    [Theory]
    [InlineData("Load")]
    [InlineData("LoadByName")]
    [InlineData("List")]
    [InlineData("GetMembers")]
    [InlineData("GetClanInventory")]
    public void ClanReadsNeedASignedInCaller(string action)
    {
        var method = typeof(ClanController).GetMethod(action)!;

        Assert.NotEmpty(method.GetCustomAttributes<global::AuthorizeAttribute>());
    }

    [Fact]
    public void OnlyTheClansOwnPeopleAndWizardsSeeMembersAndTreasury()
    {
        var owner = Guid.NewGuid();
        var member = Guid.NewGuid();
        var clan = new Clan(Guid.NewGuid()) { Name = "name", Description = "about", OwnerAvatarId = owner, MemberIds = new List<Guid> { member } };
        clan.MetaData = new Dictionary<string, object> { ["MemberIds"] = member.ToString() };

        Assert.Same(clan, ClanController.ViewFor(clan, owner, isWizard: false));
        Assert.Same(clan, ClanController.ViewFor(clan, member, isWizard: false));
        Assert.Same(clan, ClanController.ViewFor(clan, Guid.NewGuid(), isWizard: true));

        var outside = (Clan)ClanController.ViewFor(clan, Guid.NewGuid(), isWizard: false);
        Assert.Equal((clan.Id, "name", "about"), (outside.Id, outside.Name, outside.Description));
        Assert.Equal(Guid.Empty, outside.OwnerAvatarId);
        Assert.Empty(outside.MemberIds);
        Assert.Empty(outside.Inventory);
        Assert.True(outside.MetaData == null || !outside.MetaData.ContainsKey("MemberIds"));
    }
}
