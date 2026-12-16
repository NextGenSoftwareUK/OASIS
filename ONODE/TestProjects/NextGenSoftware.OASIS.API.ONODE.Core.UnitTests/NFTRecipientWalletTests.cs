using System.Reflection;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.API.ONODE.Core.Managers;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.ONODE.Core.UnitTests;

// Mint recipient rule: avatar id, username and email must name one avatar; an explicit address must be ANY wallet
// linked to that avatar for the mint provider; without an address the avatar's default wallet is used. Every
// refusal is an OASISResult error, never an exception.
public sealed class NFTRecipientWalletTests
{
    private const string Default = "DefaultWalletAddress111111111111111111111";
    private const string Linked = "LinkedWalletAddress1111111111111111111111";
    private const string Stranger = "StrangerWalletAddress11111111111111111111";
    private static readonly ProviderType Provider = ProviderType.SolanaOASIS;

    [Fact]
    public void AvatarSelectorsMustNameTheSameAvatarAndNeverThrow()
    {
        var id = Guid.NewGuid();
        Assert.Equal(id, Merge(Guid.Empty, id).Result);
        Assert.Equal(id, Merge(id, id).Result);
        foreach (var other in new[] { Guid.Empty, Guid.NewGuid() })
        {
            var mismatch = Merge(id, other);
            Assert.True(mismatch.IsError);
            Assert.Contains("same existing avatar", mismatch.Message);
        }
    }

    [Fact]
    public async Task LinkedNonDefaultAddressPasses()
    {
        var result = await Resolve(Guid.NewGuid(), Linked, Wallets(Wallet(Default, true), Wallet(Linked, false)));
        Assert.False(result.IsError, result.Message);
        Assert.Equal(Linked, result.Result);
    }

    [Fact]
    public async Task LinkedDefaultAddressPasses()
    {
        var result = await Resolve(Guid.NewGuid(), Default, Wallets(Wallet(Default, true), Wallet(Linked, false)));
        Assert.False(result.IsError, result.Message);
        Assert.Equal(Default, result.Result);
    }

    [Fact]
    public async Task UnlinkedAddressIsRefused()
    {
        var result = await Resolve(Guid.NewGuid(), Stranger, Wallets(Wallet(Default, true)));
        Assert.True(result.IsError);
        Assert.Contains("not linked", result.Message);
        Assert.Null(result.Result);
    }

    [Fact]
    public async Task NewAvatarWithNoWalletAndAnUnlinkedAddressIsRefused()
    {
        var result = await Resolve(Guid.NewGuid(), Stranger, new Dictionary<ProviderType, List<IProviderWallet>>());
        Assert.True(result.IsError);
        Assert.Contains("not linked", result.Message);
    }

    // Base58 is case-sensitive and the address goes to the chain as given, so the match is exact (Ordinal, untrimmed).
    [Theory]
    [InlineData("linkedwalletaddress1111111111111111111111")]
    [InlineData("LINKEDWALLETADDRESS1111111111111111111111")]
    [InlineData(" LinkedWalletAddress1111111111111111111111")]
    [InlineData("LinkedWalletAddress1111111111111111111111 ")]
    public async Task AddressDifferingInCaseOrWhitespaceIsRefused(string address)
    {
        var result = await Resolve(Guid.NewGuid(), address, Wallets(Wallet(Default, true), Wallet(Linked, false)));
        Assert.True(result.IsError);
        Assert.Contains("not linked", result.Message);
        Assert.Null(result.Result);
    }

    [Fact]
    public async Task NoAddressAndMoreThanOneDefaultWalletIsRefused()
    {
        var result = await Resolve(Guid.NewGuid(), null, Wallets(Wallet(Default, true), Wallet(Linked, true)));
        Assert.True(result.IsError);
        Assert.Null(result.Result);
    }

    [Fact]
    public async Task AddressLinkedForAnotherProviderIsRefused()
    {
        var wallets = new Dictionary<ProviderType, List<IProviderWallet>> { [ProviderType.EthereumOASIS] = new() { Wallet(Linked, true) } };
        var result = await Resolve(Guid.NewGuid(), Linked, wallets);
        Assert.True(result.IsError);
    }

    [Fact]
    public async Task NoAddressUsesTheDefaultWallet()
    {
        var result = await Resolve(Guid.NewGuid(), null, Wallets(Wallet(Linked, false), Wallet(Default, true)));
        Assert.False(result.IsError, result.Message);
        Assert.Equal(Default, result.Result);
    }

    [Fact]
    public async Task NoAddressAndNoWalletIsRefused()
    {
        var result = await Resolve(Guid.NewGuid(), "", new Dictionary<ProviderType, List<IProviderWallet>>());
        Assert.True(result.IsError);
        Assert.Contains("no default wallet", result.Message);
    }

    [Fact]
    public async Task NoAddressAndNoDefaultWalletIsRefusedEvenWithLinkedWallets()
    {
        var result = await Resolve(Guid.NewGuid(), null, Wallets(Wallet(Linked, false)));
        Assert.True(result.IsError);
    }

    [Fact]
    public async Task FailedOrMissingLookupIsAnErrorNotAnException()
    {
        var avatar = Guid.NewGuid();
        var failed = await NFTResolve(avatar, Linked, (_, _) => Task.FromResult(new OASISResult<Dictionary<ProviderType, List<IProviderWallet>>> { IsError = true, Message = "store down" }));
        var missing = await NFTResolve(avatar, Linked, (_, _) => Task.FromResult<OASISResult<Dictionary<ProviderType, List<IProviderWallet>>>>(null!));
        var thrown = await NFTResolve(avatar, Linked, (_, _) => throw new IOException("boom"));
        foreach (var r in new[] { failed, missing, thrown })
        {
            Assert.True(r.IsError);
            Assert.Null(r.Result);
        }
    }

    [Fact]
    public async Task LookupUsesTheRecipientAvatarAndProvider()
    {
        var recipient = Guid.NewGuid();
        var calls = 0;
        var result = await NFTResolve(recipient, null, (id, provider) =>
        {
            calls++;
            Assert.Equal(recipient, id);
            Assert.Equal(Provider, provider);
            return Task.FromResult(new OASISResult<Dictionary<ProviderType, List<IProviderWallet>>>(Wallets(Wallet(Default, true))));
        });
        Assert.Equal(Default, result.Result);
        Assert.Equal(1, calls);
    }

    private static ProviderWallet Wallet(string address, bool isDefault) => new() { WalletAddress = address, IsDefaultWallet = isDefault, ProviderType = Provider };

    private static Dictionary<ProviderType, List<IProviderWallet>> Wallets(params ProviderWallet[] wallets)
        => new() { [Provider] = wallets.Cast<IProviderWallet>().ToList() };

    private static OASISResult<Guid> Merge(Guid selected, Guid resolved)
        => (OASISResult<Guid>)typeof(NFTManager).GetMethod("MergeMintRecipientAvatarId", BindingFlags.Static | BindingFlags.NonPublic)!
            .Invoke(null, new object[] { selected, resolved })!;

    private static Task<OASISResult<string>> Resolve(Guid avatar, string? address, Dictionary<ProviderType, List<IProviderWallet>> stored)
        => NFTResolve(avatar, address, (_, _) => Task.FromResult(new OASISResult<Dictionary<ProviderType, List<IProviderWallet>>>(stored)));

    private static Task<OASISResult<string>> NFTResolve(Guid avatar, string? address,
        Func<Guid, ProviderType, Task<OASISResult<Dictionary<ProviderType, List<IProviderWallet>>>>> lookup)
        => (Task<OASISResult<string>>)typeof(NFTManager).GetMethod("ResolveMintRecipientAddressAsync", BindingFlags.Static | BindingFlags.NonPublic)!
            .Invoke(null, new object?[] { avatar, Provider, address, lookup })!;
}
