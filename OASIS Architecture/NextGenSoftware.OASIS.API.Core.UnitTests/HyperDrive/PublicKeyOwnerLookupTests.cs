using Moq;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Managers.OASISHyperDrive;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.API.Core.UnitTests.HyperDrive;

// Any avatar can link any public key as a watch-only wallet. Such a claim never hides the avatar that holds the private key,
// and several of them prove nothing about each other.
public sealed class PublicKeyOwnerLookupTests
{
    private const string Key = "public-key";

    [Theory]
    [InlineData(false, 0, 1, "owner")]
    [InlineData(false, 1, 1, "owner")]
    [InlineData(false, 3, 1, "owner")]
    [InlineData(true, 3, 1, "owner")]
    [InlineData(false, 1, 0, "claimant")]
    [InlineData(false, 2, 0, "WALLET_OWNERSHIP_NOT_PROVEN")]
    [InlineData(true, 2, 0, "WALLET_OWNERSHIP_NOT_PROVEN")]
    [InlineData(false, 0, 2, OASISResultErrorCodes.AmbiguousIdentity)]
    [InlineData(true, 2, 2, OASISResultErrorCodes.AmbiguousIdentity)]
    [InlineData(false, 0, 0, OASISResultErrorCodes.RecordNotFound)]
    public async Task ADefaultLookupFindsTheAvatarThatHoldsTheKey(bool synchronous, int claims, int owners, string expected)
    {
        var deleted = With(new ProviderWallet { PublicKey = Key, PrivateKey = "ciphertext" });
        deleted.DeletedDate = DateTime.UtcNow;
        var rows = new List<IAvatar> { With(), With(new ProviderWallet { PublicKey = "another-key", PrivateKey = "ciphertext" }), deleted };
        rows.AddRange(Enumerable.Range(0, claims).Select(_ => With(new ProviderWallet { PublicKey = Key })));
        rows.AddRange(Enumerable.Range(0, owners).Select(_ => With(new ProviderWallet { PublicKey = Key, PrivateKey = "ciphertext" })));
        var store = new Mock<IOASISStorageProvider> { CallBase = true };
        store.Setup(p => p.LoadAllAvatars(0)).Returns(() => new OASISResult<IEnumerable<IAvatar>>(rows));
        store.Setup(p => p.LoadAllAvatarsAsync(0)).ReturnsAsync(() => new OASISResult<IEnumerable<IAvatar>>(rows));

        var found = synchronous ? store.Object.LoadAvatarByPublicKey(Key) : await store.Object.LoadAvatarByPublicKeyAsync(Key);

        if (expected is "owner" or "claimant")
        {
            Assert.False(found.IsError, found.Message);
            Assert.True(found.IsLoaded);
            Assert.Same(rows[^1], found.Result);
        }
        else
        {
            Assert.True(found.IsError);
            Assert.Null(found.Result);
            Assert.Equal(expected, found.ErrorCode);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AKeyThatIsOnlyWatchedIsAFinalAnswerAndIsNotRetriedOnAnotherStore(bool synchronous)
    {
        var refused = new OASISResult<IAvatar> { IsError = true, ErrorCode = KeyManager.WalletOwnershipNotProvenErrorCode, Message = "Only watched." };
        var first = Store(ProviderType.LocalFileOASIS, refused);
        var second = Store(ProviderType.SQLLiteDBOASIS, new OASISResult<IAvatar>(With(new ProviderWallet { PublicKey = Key })));
        var dna = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS
            { HyperDriveMode = HyperDriveModes.V2, StorageProviders = new StorageProviderSettings { LogSwitchingProviders = false } } };
        var providers = new ProviderManager(null, dna) { IsAutoFailOverEnabled = true, IsAutoLoadBalanceEnabled = false, IsAutoReplicationEnabled = false };
        providers.RegisterProvider(first.Object);
        providers.RegisterProvider(second.Object);
        providers.SetAndReplaceAutoFailOverListForProviders(new[]
            { new EnumValue<ProviderType>(ProviderType.LocalFileOASIS), new EnumValue<ProviderType>(ProviderType.SQLLiteDBOASIS) });
        var request = new StorageOperationRequest { Operation = "LoadAvatarByPublicKey", PublicKey = Key, PreferredProvider = ProviderType.LocalFileOASIS };
        var router = new OASISHyperDrive(providers);

        var answer = synchronous ? router.RouteRequest<IAvatar>(request) : await router.RouteRequestAsync<IAvatar>(request);

        Assert.True(answer.IsError);
        Assert.Null(answer.Result);
        Assert.Equal(KeyManager.WalletOwnershipNotProvenErrorCode, answer.ErrorCode);
        Assert.DoesNotContain(second.Invocations, call => call.Method.Name.StartsWith("LoadAvatarByPublicKey", StringComparison.Ordinal));
    }

    private static Avatar With(params ProviderWallet[] wallets) => new()
    {
        Id = Guid.NewGuid(), ProviderWallets = new() { [ProviderType.EthereumOASIS] = wallets.Cast<IProviderWallet>().ToList() }
    };

    private static Mock<IOASISStorageProvider> Store(ProviderType type, OASISResult<IAvatar> answer)
    {
        var store = new Mock<IOASISStorageProvider>();
        store.SetupAllProperties();
        store.Object.ProviderType = new EnumValue<ProviderType>(type);
        store.Object.ProviderCategory = new EnumValue<ProviderCategory>(ProviderCategory.StorageLocal);
        store.Object.ProviderName = type.ToString();
        store.Object.IsProviderActivated = true;
        store.Setup(p => p.LoadAvatarByPublicKey(Key, 0)).Returns(() => answer);
        store.Setup(p => p.LoadAvatarByPublicKeyAsync(Key, 0)).ReturnsAsync(() => answer);
        return store;
    }
}
