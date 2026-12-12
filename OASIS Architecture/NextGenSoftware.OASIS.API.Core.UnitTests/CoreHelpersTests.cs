using System.Drawing;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Utilities;

namespace NextGenSoftware.OASIS.API.Core.UnitTests;

public class CoreHelpersTests
{
    [Fact]
    public void GeoDistance_SamePointIsZero() =>
        Assert.Equal(0, GeoHelper.CalculateDistance(51.5, -0.12, 51.5, -0.12), 6);

    [Fact]
    public void GeoDistance_LondonToParisIsAboutThreeHundredFortyFourKilometres()
    {
        var metres = GeoHelper.CalculateDistance(51.5074, -0.1278, 48.8566, 2.3522);
        Assert.InRange(metres, 340_000, 348_000);
    }

    [Fact]
    public void GeoDistance_AntipodesStayFiniteAndHalfTheEarthsCircumference()
    {
        var metres = GeoHelper.CalculateDistance(0, 0, 0, 180);
        Assert.False(double.IsNaN(metres));
        Assert.Equal(Math.PI * 6371000, metres, 3);
    }

    [Fact]
    public void NumericHash_IsStableNonNegativeAndGuidMatchesItsString()
    {
        var id = Guid.NewGuid();
        Assert.Equal(HashUtility.GetNumericHash("abc"), HashUtility.GetNumericHash("abc"));
        Assert.True(HashUtility.GetNumericHash("abc") >= 0);
        Assert.Equal(HashUtility.GetNumericHash(id.ToString()), HashUtility.GetNumericHash(id));
        Assert.NotEqual(HashUtility.GetNumericHash("abc"), HashUtility.GetNumericHash("abd"));
    }

    [Theory]
    [InlineData(null, "")]
    [InlineData("", "")]
    public void GetTags_EmptyInputGivesEmptyString(string? _, string expected) =>
        Assert.Equal(expected, TagHelper.GetTags(_ == null ? null! : new List<string>()));

    [Fact]
    public void GetTags_JoinsWithCommaAndSpace() =>
        Assert.Equal("a, b, c", TagHelper.GetTags(new List<string> { "a", "b", "c" }));

    [Fact]
    public void HtmlColor_ParsesSixAndEightDigitHexAndNames()
    {
        var parsed = HtmlColorParser.Parse("#FF8000");
        Assert.Equal(Color.FromArgb(255, 255, 128, 0), parsed);
        Assert.Equal(Color.FromArgb(10, 255, 128, 0), HtmlColorParser.Parse("#0AFF8000"));
        Assert.Equal(Color.Red.ToArgb(), HtmlColorParser.Parse("Red").ToArgb());
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("#12345")]
    public void HtmlColor_RejectsBlankAndMalformedValues(string value) =>
        Assert.Throws<FormatException>(() => HtmlColorParser.Parse(value));

    [Fact]
    public void DidChallengeStore_NonceIsSingleUseAndBoundToItsDid()
    {
        var did = "did:oasis:" + Guid.NewGuid();
        var nonce = DIDChallengeStore.Issue(did);

        Assert.False(DIDChallengeStore.ConsumeIfValid("did:oasis:other", nonce));
        Assert.True(DIDChallengeStore.ConsumeIfValid(did, nonce));
        Assert.False(DIDChallengeStore.ConsumeIfValid(did, nonce));
    }

    [Fact]
    public void DidChallengeStore_RejectsNullProvider() =>
        Assert.Throws<ArgumentNullException>(() => DIDChallengeStore.SetProvider(null!));
}
