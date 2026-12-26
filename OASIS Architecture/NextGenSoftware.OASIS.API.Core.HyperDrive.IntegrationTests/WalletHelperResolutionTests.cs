using FluentAssertions;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.Common;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.HyperDrive.IntegrationTests;

/// <summary>WalletHelper resolves an avatar's address for a chain from the stored wallets only: the default
/// wallet, never the first one listed, and an error (never an empty address) when there is none. These tests
/// run it with the real WalletManager over a real local SQLite store.</summary>
public sealed class WalletHelperResolutionTests
{
    private const ProviderType Chain = ProviderType.EthereumOASIS;
    public enum Lookup { ById, ByUsername, ByEmail }

    private static Task<OASISResult<string>> ResolveAsync(KeyManagerWalletOwnershipTests.Fixture fixture, Lookup lookup, Guid avatarId)
        => lookup switch
        {
            Lookup.ById => WalletHelper.GetWalletAddressForAvatarAsync(fixture.Wallets, Chain, avatarId),
            Lookup.ByUsername => WalletHelper.GetWalletAddressForAvatarByUsernameAsync(fixture.Wallets, Chain, KeyManagerWalletOwnershipTests.Username(avatarId)),
            _ => WalletHelper.GetWalletAddressForAvatarByEmailAsync(fixture.Wallets, Chain, KeyManagerWalletOwnershipTests.Username(avatarId) + "@example.test")
        };

    [Theory]
    [InlineData(Lookup.ById)]
    [InlineData(Lookup.ByUsername)]
    [InlineData(Lookup.ByEmail)]
    public Task AnAvatarWithoutAWalletOnTheChainIsAnErrorNotAnEmptyAddress(Lookup lookup) => KeyManagerWalletOwnershipTests.WithKeysAsync(async fixture =>
    {
        var owner = await fixture.SeedAvatarAsync(new ProviderWallet
        {
            WalletId = Guid.NewGuid(), ProviderType = ProviderType.SolanaOASIS, WalletAddress = "another-chain", IsDefaultWallet = true
        });

        var result = await ResolveAsync(fixture, lookup, owner);

        result.IsError.Should().BeTrue();
        result.ErrorCode.Should().Be("WALLET_NOT_FOUND");
        result.Result.Should().BeNullOrEmpty();
    });

    [Theory]
    [InlineData(Lookup.ById)]
    [InlineData(Lookup.ByUsername)]
    [InlineData(Lookup.ByEmail)]
    public Task WalletsWithoutADefaultAreNotGuessedAt(Lookup lookup) => KeyManagerWalletOwnershipTests.WithKeysAsync(async fixture =>
    {
        var owner = await fixture.SeedAvatarAsync(new ProviderWallet
        {
            WalletId = Guid.NewGuid(), ProviderType = Chain, WalletAddress = "first-listed", IsDefaultWallet = false
        });

        var result = await ResolveAsync(fixture, lookup, owner);

        result.IsError.Should().BeTrue();
        result.ErrorCode.Should().Be("WALLET_NOT_FOUND");
        result.Result.Should().BeNullOrEmpty();
    });

    [Theory]
    [InlineData(Lookup.ById)]
    [InlineData(Lookup.ByUsername)]
    [InlineData(Lookup.ByEmail)]
    public Task TheDefaultWalletWinsOverAnEarlierWallet(Lookup lookup) => KeyManagerWalletOwnershipTests.WithKeysAsync(async fixture =>
    {
        var owner = await fixture.SeedAvatarAsync(
            new ProviderWallet { WalletId = Guid.NewGuid(), ProviderType = Chain, WalletAddress = "earlier-not-default", IsDefaultWallet = false },
            new ProviderWallet { WalletId = Guid.NewGuid(), ProviderType = Chain, WalletAddress = "the-default", IsDefaultWallet = true });

        var result = await ResolveAsync(fixture, lookup, owner);

        result.IsError.Should().BeFalse(result.Message);
        result.Result.Should().Be("the-default");
    });
}
