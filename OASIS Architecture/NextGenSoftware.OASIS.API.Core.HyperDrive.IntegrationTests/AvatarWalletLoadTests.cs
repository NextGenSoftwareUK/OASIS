using FluentAssertions;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.Common;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.HyperDrive.IntegrationTests;

/// <summary>
/// An avatar that is loaded with its wallets has all of them, in both HyperDrive modes, with and without a failover list, over a real
/// local SQLite store. An avatar with some missing would lose them for good when it is saved again.
/// </summary>
public sealed class AvatarWalletLoadTests
{
    [Theory]
    [InlineData(HyperDriveModes.V2, false)]
    [InlineData(HyperDriveModes.V2, true)]
    [InlineData(HyperDriveModes.Legacy, false)]
    [InlineData(HyperDriveModes.Legacy, true)]
    public Task AnAvatarLoadedWithItsWalletsHasAllOfThem(string mode, bool failover) => KeyManagerWalletOwnershipTests.WithKeysAsync(async fixture =>
    {
        if (failover)
            fixture.Providers.SetAutoFailOverForProviders(true, new[] { ProviderType.SQLLiteDBOASIS });

        ProviderWallet ethereum = fixture.ProvenWallet(ProviderType.EthereumOASIS, out _), solana = fixture.ProvenWallet(ProviderType.SolanaOASIS, out _);
        Guid id = await fixture.SeedAvatarAsync(ethereum, solana);
        string username = KeyManagerWalletOwnershipTests.Username(id);
        var loads = new Dictionary<string, Func<Task<OASISResult<IAvatar>>>>
        {
            ["id"] = () => fixture.Avatars.LoadAvatarAsync(id, true, false),
            ["username"] = () => fixture.Avatars.LoadAvatarAsync(username, true, false),
            ["email"] = () => fixture.Avatars.LoadAvatarByEmailAsync(username + "@example.test", true, false),
            ["id, sync"] = () => Task.FromResult(fixture.Avatars.LoadAvatar(id, true, false)),
            ["all"] = async () => Only(await fixture.Avatars.LoadAllAvatarsAsync(true, false)),
            ["all, sync"] = () => Task.FromResult(Only(fixture.Avatars.LoadAllAvatars(true, false)))
        };

        foreach (var (by, load) in loads)
        {
            var loaded = await load();
            loaded.IsError.Should().BeFalse($"loading by {by}: {loaded.Message}");
            loaded.Result.ProviderWallets.Keys.Should().BeEquivalentTo(new[] { ProviderType.EthereumOASIS, ProviderType.SolanaOASIS }, "loading by " + by);
            (loaded.Result.ProviderWallets[ProviderType.EthereumOASIS].Single().PrivateKey == ethereum.PrivateKey).Should().BeTrue("loading by {0} keeps the stored key", by);
            (loaded.Result.ProviderWallets[ProviderType.SolanaOASIS].Single().PrivateKey == solana.PrivateKey).Should().BeTrue("loading by {0} keeps the stored key", by);
        }
    }, mode);

    [Theory]
    [InlineData(HyperDriveModes.V2)]
    [InlineData(HyperDriveModes.Legacy)]
    public Task AWalletSaveWithNoFailoverListGoesToTheCurrentStore(string mode) => KeyManagerWalletOwnershipTests.WithKeysAsync(async fixture =>
    {
        Guid id = await fixture.SeedAvatarAsync();
        ProviderWallet wallet = fixture.ProvenWallet(ProviderType.EthereumOASIS, out _);
        wallet.AvatarId = id;

        var saved = await fixture.Wallets.SaveProviderWalletsForAvatarByIdAsync(id, new Dictionary<ProviderType, List<IProviderWallet>> { [ProviderType.EthereumOASIS] = new() { wallet } });

        saved.IsError.Should().BeFalse(saved.Message);
        (await fixture.StoredWalletsAsync(id))[ProviderType.EthereumOASIS].Should().ContainSingle(x => x.WalletId == wallet.WalletId);
    }, mode);

    private static OASISResult<IAvatar> Only(OASISResult<IEnumerable<IAvatar>> all)
        => new(all.Result?.Single()) { IsError = all.IsError, Message = all.Message };
}
