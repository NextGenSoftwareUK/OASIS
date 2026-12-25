using System.Net;
using System.Net.Sockets;
using NextGenSoftware.OASIS.API.Core;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.Common;
using Xunit;
using Provider = global::NextGenSoftware.OASIS.API.Providers.SEEDSOASIS.SEEDSOASIS;
using Telos = global::NextGenSoftware.OASIS.API.Providers.TelosOASIS.TelosOASIS;

namespace NextGenSoftware.OASIS.API.Providers.SEEDSOASIS.UnitTests;

/// <summary>
/// A SEEDS payment, donation, reward or invite by avatar is signed only with the authenticated caller's own key, as the
/// caller's own account. Naming someone else as the sender is refused before any key is looked up or anything reaches the
/// chain, which here is a listener on 127.0.0.1 that counts connections.
/// </summary>
[Collection("OASIS caller identity")]
public sealed class SeedsCallerSignedTransferTests : IDisposable
{
    private readonly TcpListener _chain = new(IPAddress.Loopback, 0);
    private int _chainConnections;
    private readonly Guid? _previousCaller = OASISRequestContext.CurrentAvatarId;

    public SeedsCallerSignedTransferTests()
    {
        _chain.Start();
        _ = CountAsync();
    }

    private async Task CountAsync()
    {
        try
        {
            while (true)
            {
                using var client = await _chain.AcceptTcpClientAsync();
                Interlocked.Increment(ref _chainConnections);
            }
        }
        catch (ObjectDisposedException) { }
        catch (SocketException) { }
    }

    public void Dispose()
    {
        OASISRequestContext.CurrentAvatarId = _previousCaller;
        _chain.Stop();
    }

    private Provider Seeds() => new(new Telos($"http://127.0.0.1:{((IPEndPoint)_chain.LocalEndpoint).Port}", "seedsserver1", "1", "unused-server-key"));

    public static IEnumerable<object[]> Transfers() => new[]
    {
        new object[] { "pay" }, new object[] { "donate" }, new object[] { "reward" }, new object[] { "invite" }
    };

    private static OASISResult<T> Run<T>(Func<OASISResult<T>> transfer) => transfer();

    private static object Send(Provider seeds, string kind, Guid from, Guid to) => kind switch
    {
        "pay" => Run(() => seeds.PayWithSeedsUsingAvatar(from, to, 1, KarmaSourceType.OtherApp, "app", "desc")),
        "donate" => Run(() => seeds.DonateWithSeedsUsingAvatar(from, to, 1, KarmaSourceType.OtherApp, "app", "desc")),
        "reward" => Run(() => seeds.RewardWithSeedsUsingAvatar(from, to, 1, KarmaSourceType.OtherApp, "app", "desc")),
        _ => Run(() => seeds.SendInviteToJoinSeedsUsingAvatar(from, to, 1, 1, KarmaSourceType.OtherApp, "app", "desc"))
    };

    private static (bool IsError, string ErrorCode) Outcome(object result) => result switch
    {
        OASISResult<string> s => (s.IsError, s.ErrorCode),
        OASISResult<Membranes.SendInviteResult> i => (i.IsError, i.ErrorCode),
        _ => throw new InvalidOperationException()
    };

    [Theory]
    [MemberData(nameof(Transfers))]
    public void TheRecipientCannotHaveATransferFromSomeoneElseSignedWithTheirOwnKey(string kind)
    {
        var recipient = Guid.NewGuid();
        var sender = Guid.NewGuid();
        OASISRequestContext.CurrentAvatarId = recipient;

        var (isError, code) = Outcome(Send(Seeds(), kind, sender, recipient));

        Assert.True(isError);
        Assert.Equal(WalletManager.SigningKeyAccessDeniedErrorCode, code);
        Assert.Equal(0, Volatile.Read(ref _chainConnections));
    }

    [Theory]
    [MemberData(nameof(Transfers))]
    public void WithNoAuthenticatedCallerNothingIsSigned(string kind)
    {
        OASISRequestContext.CurrentAvatarId = null;

        var (isError, code) = Outcome(Send(Seeds(), kind, Guid.NewGuid(), Guid.NewGuid()));

        Assert.True(isError);
        Assert.Equal(WalletManager.SigningKeyAccessDeniedErrorCode, code);
        Assert.Equal(0, Volatile.Read(ref _chainConnections));
    }
}
