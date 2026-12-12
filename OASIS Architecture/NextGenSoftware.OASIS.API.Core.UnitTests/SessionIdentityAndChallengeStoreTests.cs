using System.Security.Claims;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Helpers;

namespace NextGenSoftware.OASIS.API.Core.UnitTests;

public class SessionIdentityAndChallengeStoreTests
{
    private static ClaimsPrincipal Principal(params Claim[] claims) =>
        new(new ClaimsIdentity(claims, "test"));

    [Fact]
    public void Subject_AcceptsMatchingSubAndIdClaims()
    {
        var id = Guid.NewGuid().ToString("D");
        var ok = AvatarSessionIdentity.TryReadSubject(Principal(new Claim("sub", id), new Claim("id", id), new Claim(ClaimTypes.NameIdentifier, id)), out var avatarId);
        Assert.True(ok);
        Assert.Equal(Guid.Parse(id), avatarId);
    }

    [Fact]
    public void Subject_RejectsUnauthenticatedMismatchedEmptyAndDuplicateClaims()
    {
        var a = Guid.NewGuid().ToString("D");
        var b = Guid.NewGuid().ToString("D");
        Assert.False(AvatarSessionIdentity.TryReadSubject(null!, out _));
        Assert.False(AvatarSessionIdentity.TryReadSubject(new ClaimsPrincipal(new ClaimsIdentity()), out _));
        Assert.False(AvatarSessionIdentity.TryReadSubject(Principal(new Claim("sub", a), new Claim("id", b)), out _));
        Assert.False(AvatarSessionIdentity.TryReadSubject(Principal(new Claim("sub", Guid.Empty.ToString("D")), new Claim("id", Guid.Empty.ToString("D"))), out _));
        Assert.False(AvatarSessionIdentity.TryReadSubject(Principal(new Claim("sub", a), new Claim("sub", a), new Claim("id", a)), out _));
        Assert.False(AvatarSessionIdentity.TryReadSubject(Principal(new Claim("sub", a), new Claim("id", a), new Claim(ClaimTypes.NameIdentifier, b)), out _));
        Assert.False(AvatarSessionIdentity.TryReadSubject(Principal(new Claim("sub", "not-a-guid"), new Claim("id", "not-a-guid")), out _));
    }

    [Fact]
    public void Binding_ReadsCanonicalSessionIdAndProvider()
    {
        var sid = AvatarSessionIdentity.Create(Guid.NewGuid(), "token");
        var ok = AvatarSessionIdentity.TryReadBinding(Principal(new Claim(AvatarSessionIdentity.SessionClaim, sid),
            new Claim(AvatarSessionIdentity.ProviderClaim, "MongoDBOASIS")), out var session, out var provider);
        Assert.True(ok);
        Assert.Equal(sid, session);
        Assert.Equal(ProviderType.MongoDBOASIS, provider);
    }

    [Theory]
    [InlineData("ABC", "MongoDBOASIS")]
    [InlineData("0000000000000000000000000000000000000000000000000000000000000000", "Default")]
    [InlineData("0000000000000000000000000000000000000000000000000000000000000000", "mongodboasis")]
    [InlineData("0000000000000000000000000000000000000000000000000000000000000000", "All")]
    [InlineData("0000000000000000000000000000000000000000000000000000000000000000", "Nope")]
    public void Binding_RejectsNonCanonicalValues(string sid, string provider) =>
        Assert.False(AvatarSessionIdentity.TryReadBinding(Principal(new Claim(AvatarSessionIdentity.SessionClaim, sid),
            new Claim(AvatarSessionIdentity.ProviderClaim, provider)), out _, out _));

    [Fact]
    public void Binding_RejectsMissingClaimsAndUnauthenticated()
    {
        Assert.False(AvatarSessionIdentity.TryReadBinding(Principal(), out _, out _));
        Assert.False(AvatarSessionIdentity.TryReadBinding(null!, out _, out _));
    }

    [Fact]
    public void Create_IsDeterministicLowerHexAndDependsOnBothInputs()
    {
        var id = Guid.NewGuid();
        var first = AvatarSessionIdentity.Create(id, "t");
        Assert.Equal(first, AvatarSessionIdentity.Create(id, "t"));
        Assert.Equal(64, first.Length);
        Assert.True(AvatarSessionIdentity.IsCanonicalSessionId(first));
        Assert.NotEqual(first, AvatarSessionIdentity.Create(id, "u"));
        Assert.NotEqual(first, AvatarSessionIdentity.Create(Guid.NewGuid(), "t"));
    }

    [Fact]
    public void Create_RejectsEmptyAvatarAndBlankToken()
    {
        Assert.Throws<ArgumentException>(() => AvatarSessionIdentity.Create(Guid.Empty, "t"));
        Assert.Throws<ArgumentException>(() => AvatarSessionIdentity.Create(Guid.NewGuid(), " "));
    }

    [Fact]
    public void ChallengeStore_NonceIsSingleUse()
    {
        var store = new InMemoryDIDChallengeStore();
        var nonce = store.Issue("did:x");
        Assert.False(store.ConsumeIfValid("did:x", "wrong"));
        Assert.False(store.ConsumeIfValid("did:x", nonce));
        var again = store.Issue("did:x");
        Assert.True(store.ConsumeIfValid("did:x", again));
        Assert.False(store.ConsumeIfValid("did:x", again));
    }

    [Fact]
    public void ChallengeStore_ExpiredNonceIsRejectedAndPurged()
    {
        var store = new InMemoryDIDChallengeStore(-1);
        var nonce = store.Issue("did:old");
        Assert.False(store.ConsumeIfValid("did:old", nonce));
    }

    [Fact]
    public void ChallengeStore_ReissueReplacesTheEarlierNonce()
    {
        var store = new InMemoryDIDChallengeStore();
        var first = store.Issue("did:y");
        var second = store.Issue("did:y");
        Assert.NotEqual(first, second);
        Assert.False(store.ConsumeIfValid("did:y", first));
    }
}
