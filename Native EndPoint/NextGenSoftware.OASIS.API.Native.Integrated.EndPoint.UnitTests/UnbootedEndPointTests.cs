using NextGenSoftware.OASIS.API.Core.Exceptions;
using NextGenSoftware.OASIS.API.Native.EndPoint;
using NextGenSoftware.OASIS.STAR.DNA;

namespace NextGenSoftware.OASIS.API.Native.Integrated.EndPoint.UnitTests;

/// <summary>Nothing in this process boots OASIS, so every manager must refuse. Signed: Tess (Claude).</summary>
public sealed class UnbootedEndPointTests
{
    public static TheoryData<string> OasisManagers() => new TheoryData<string>
    {
        "Avatars", "OLAND", "NFTs", "Data", "Keys", "Wallets", "Providers", "Search", "ONODE", "ONET", "Settings",
        "Karma", "Map", "Chat", "Messaging", "Competition", "Gifts", "Files", "Social", "Video", "Seeds", "Stats",
        "Provider"
    };

    [Theory]
    [MemberData(nameof(OasisManagers))]
    public void AnOasisManagerNeedsABootedOasis(string property) =>
        AssertNotBooted(new OASISAPI(), property);

    [Theory]
    [InlineData("Missions")]
    [InlineData("Chapters")]
    [InlineData("Quests")]
    public void AStarManagerNeedsABootedOasis(string property) =>
        AssertNotBooted(new STARAPI(new STARDNA()), property);

    [Fact]
    public void ANewEndPointReportsItIsNotBooted()
    {
        Assert.False(new OASISAPI().IsOASISBooted);
        Assert.False(new STARAPI(new STARDNA()).IsOASISBooted);
    }

    private static void AssertNotBooted(object api, string property)
    {
        var thrown = Assert.Throws<System.Reflection.TargetInvocationException>(
            () => api.GetType().GetProperty(property).GetValue(api));
        var refusal = Assert.IsType<OASISException>(thrown.InnerException);
        Assert.Contains("not booted", refusal.Message);
    }
}
