using System.Reflection;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.API.ONODE.Core.Managers;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.API.ONODE.Core.UnitTests;

public sealed class NFTRecipientWalletTests
{
    private const ProviderType Provider = ProviderType.SuiOASIS;

    private static OASISResult<Dictionary<ProviderType, List<IProviderWallet>>> Wallets(params (string Address, bool IsDefault)[] wallets)
        => new OASISResult<Dictionary<ProviderType, List<IProviderWallet>>>
        {
            Result = new Dictionary<ProviderType, List<IProviderWallet>>
            {
                [Provider] = wallets.Select(w => (IProviderWallet)new ProviderWallet { WalletAddress = w.Address, IsDefaultWallet = w.IsDefault }).ToList()
            }
        };

    private static OASISResult<Guid> Merge(Guid selected, Guid resolved)
        => (OASISResult<Guid>)typeof(NFTManager).GetMethod("MergeMintRecipientAvatarId", BindingFlags.Static | BindingFlags.NonPublic)!
            .Invoke(null, new object[] { selected, resolved })!;

    private static Task<OASISResult<string>> Resolve(Guid avatar, string? explicitAddress,
        Func<Guid, ProviderType, Task<OASISResult<Dictionary<ProviderType, List<IProviderWallet>>>>> lookup)
        => (Task<OASISResult<string>>)typeof(NFTManager).GetMethod("ResolveMintRecipientAddressAsync", BindingFlags.Static | BindingFlags.NonPublic)!
            .Invoke(null, new object?[] { avatar, Provider, explicitAddress, lookup })!;

    [Fact]
    public void DifferentAvatarSelectorsCannotOverwriteTheFirstRecipient()
    {
        var id = Guid.NewGuid();
        var unset = Merge(Guid.Empty, id);
        Assert.False(unset.IsError);
        Assert.Equal(id, unset.Result);
        var same = Merge(id, id);
        Assert.False(same.IsError);
        Assert.Equal(id, same.Result);
        foreach (var other in new[] { Guid.Empty, Guid.NewGuid() })
            Assert.True(Merge(id, other).IsError);
        Assert.True(Merge(Guid.Empty, Guid.Empty).IsError);
    }

    [Fact]
    public async Task AnExplicitAddressMustBeLinkedToTheRecipientAvatar()
    {
        var avatar = Guid.NewGuid();
        var calls = 0;
        Task<OASISResult<Dictionary<ProviderType, List<IProviderWallet>>>> Lookup(Guid id, ProviderType provider)
        {
            calls++;
            Assert.Equal(avatar, id);
            Assert.Equal(Provider, provider);
            return Task.FromResult(Wallets(("default", true), ("second", false)));
        }

        var linked = await Resolve(avatar, "second", Lookup);
        Assert.False(linked.IsError);
        Assert.Equal("second", linked.Result);

        var unlinked = await Resolve(avatar, "someone-else", Lookup);
        Assert.True(unlinked.IsError);
        Assert.Null(unlinked.Result);
        Assert.Equal(2, calls);
    }

    [Fact]
    public async Task WithoutAnExplicitAddressTheSingleDefaultWalletIsUsed()
    {
        var result = await Resolve(Guid.NewGuid(), null, (_, _) => Task.FromResult(Wallets(("other", false), ("recipient-wallet", true))));
        Assert.False(result.IsError);
        Assert.Equal("recipient-wallet", result.Result);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public async Task ANonUniqueOrMissingDefaultWalletNeverSelectsAnotherWallet(int defaults)
    {
        var wallets = Enumerable.Range(0, defaults).Select(i => ($"default-{i}", true)).Append(("plain", false)).ToArray();
        var result = await Resolve(Guid.NewGuid(), "  ", (_, _) => Task.FromResult(Wallets(wallets)));
        if (defaults == 1)
        {
            Assert.False(result.IsError);
            Assert.Equal("default-0", result.Result);
        }
        else
        {
            Assert.True(result.IsError);
            Assert.Null(result.Result);
        }
    }

    [Fact]
    public async Task BlankWalletAddressesAreIgnoredAndAMissingProviderGroupIsRefused()
    {
        var blank = await Resolve(Guid.NewGuid(), null, (_, _) => Task.FromResult(Wallets(("", true), ("   ", true))));
        Assert.True(blank.IsError);

        var noGroup = await Resolve(Guid.NewGuid(), null, (_, _) => Task.FromResult(
            new OASISResult<Dictionary<ProviderType, List<IProviderWallet>>> { Result = new Dictionary<ProviderType, List<IProviderWallet>>() }));
        Assert.True(noGroup.IsError);

        var nullResult = await Resolve(Guid.NewGuid(), null, (_, _) => Task.FromResult(
            new OASISResult<Dictionary<ProviderType, List<IProviderWallet>>>()));
        Assert.True(nullResult.IsError);
    }

    [Fact]
    public async Task AFailedOrThrowingLookupIsRefusedWithAnError()
    {
        var failed = await Resolve(Guid.NewGuid(), "wallet", (_, _) => Task.FromResult(
            new OASISResult<Dictionary<ProviderType, List<IProviderWallet>>> { IsError = true }));
        Assert.True(failed.IsError);

        var nothing = await Resolve(Guid.NewGuid(), "wallet", (_, _) => Task.FromResult<OASISResult<Dictionary<ProviderType, List<IProviderWallet>>>>(null!));
        Assert.True(nothing.IsError);

        var thrown = await Resolve(Guid.NewGuid(), "wallet", (_, _) => throw new InvalidOperationException("boom"));
        Assert.True(thrown.IsError);
    }
}
