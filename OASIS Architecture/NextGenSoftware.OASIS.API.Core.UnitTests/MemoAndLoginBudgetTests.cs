using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Utilities;

namespace NextGenSoftware.OASIS.API.Core.UnitTests;

public class MemoAndLoginBudgetTests
{
    [Fact]
    public void Memo_TextRoundTripsThroughBytesAndBase64()
    {
        var memo = NativeWalletMemo.FromText("hello wörld");
        var again = NativeWalletMemo.FromBase64(memo.Base64);

        Assert.Equal("hello wörld", again.Text);
        Assert.Equal(memo.Base64, again.Base64);
    }

    [Fact]
    public void Memo_AbsentIsNullAndEmptyIsDistinct()
    {
        Assert.Null(NativeWalletMemo.FromText(null).Base64);
        Assert.Null(NativeWalletMemo.FromBase64(null).Text);
        var empty = NativeWalletMemo.FromText("");
        Assert.Equal("", empty.Base64);
        Assert.Equal("", empty.Text);
    }

    [Fact]
    public void Memo_BinaryDataKeepsBase64WithoutReplacementCharacters()
    {
        var memo = NativeWalletMemo.FromBytes(new byte[] { 0xff, 0xfe, 0x00 });

        Assert.Null(memo.Text);
        Assert.Equal(Convert.ToBase64String(new byte[] { 0xff, 0xfe, 0x00 }), memo.Base64);
    }

    [Fact]
    public void Memo_RejectsNonCanonicalBase64()
    {
        Assert.Throws<FormatException>(() => NativeWalletMemo.FromBase64("QQ"));
        Assert.Throws<FormatException>(() => NativeWalletMemo.FromBase64("QR=="));
    }

    [Fact]
    public void LoginBudget_RejectsNonPositiveTimeout() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => AvatarLoginReadBudget.Begin(TimeSpan.Zero, 2));

    [Fact]
    public void LoginBudget_SharesTheTimeoutAcrossProvidersPlusOneReserve()
    {
        Assert.Null(AvatarLoginReadBudget.CurrentAttemptTimeout);
        Assert.False(AvatarLoginReadBudget.CurrentCancellation.CanBeCanceled);

        using (AvatarLoginReadBudget.Begin(TimeSpan.FromSeconds(30), 2))
        {
            Assert.Equal(TimeSpan.FromSeconds(10), AvatarLoginReadBudget.CurrentAttemptTimeout);
            Assert.True(AvatarLoginReadBudget.CurrentCancellation.CanBeCanceled);
        }

        Assert.Null(AvatarLoginReadBudget.CurrentAttemptTimeout);
    }

    [Fact]
    public void LoginBudget_NestedBudgetRestoresTheOuterOneAndDisposeIsIdempotent()
    {
        using var outer = AvatarLoginReadBudget.Begin(TimeSpan.FromSeconds(40), 3);
        var inner = AvatarLoginReadBudget.Begin(TimeSpan.FromSeconds(20), 1);
        Assert.Equal(TimeSpan.FromSeconds(10), AvatarLoginReadBudget.CurrentAttemptTimeout);

        inner.Dispose();
        inner.Dispose();

        Assert.Equal(TimeSpan.FromSeconds(10), AvatarLoginReadBudget.CurrentAttemptTimeout);
    }

    [Fact]
    public void LoginBudget_DisposeCancelsTheSharedToken()
    {
        var budget = AvatarLoginReadBudget.Begin(TimeSpan.FromMinutes(1), 1);
        var token = AvatarLoginReadBudget.CurrentCancellation;
        budget.Dispose();
        Assert.True(token.IsCancellationRequested);
    }

    [Fact]
    public void Wif_PrivateKeyRoundTripsThroughBase58Check()
    {
        var key = Enumerable.Range(1, 32).Select(i => (byte)i).ToArray();

        var wif = WifUtility.GetPrivateWif(key);

        Assert.Equal('5', wif[0]);
        Assert.Equal(key, WifUtility.DecodePrivateWif(wif));
    }

    [Fact]
    public void Wif_HexIsDecodedAndUnknownPrefixIsRejected()
    {
        Assert.Equal(new byte[] { 0xab, 0xcd }, WifUtility.DecodePrivateWif("abcd"));
        Assert.Throws<ArgumentException>(() => WifUtility.DecodePrivateWif("Zxyz"));
    }

    [Fact]
    public void Wif_CorruptedChecksumIsRejected()
    {
        var wif = WifUtility.GetPrivateWif(new byte[32]);
        var corrupted = wif[..^1] + (wif[^1] == '1' ? '2' : '1');
        Assert.Throws<ArithmeticException>(() => WifUtility.DecodePrivateWif(corrupted));
    }

    [Fact]
    public void Wif_SignatureEncodingHasTheK1Prefix() =>
        Assert.StartsWith("SIG_K1_", WifUtility.EncodeSignature(new byte[65]));
}
