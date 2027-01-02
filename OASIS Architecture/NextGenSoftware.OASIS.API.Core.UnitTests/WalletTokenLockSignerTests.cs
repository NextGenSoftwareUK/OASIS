using Moq;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Requests;
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Responses;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.API.Core.Objects.Wallet.Requests;
using NextGenSoftware.OASIS.API.Core.Objects.Wallet.Responses;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;
using Rijndael256;

namespace NextGenSoftware.OASIS.API.Core.UnitTests;

// An ordinary account locks with a key it supplies, where that key signs, and otherwise with its own proven wallet. A provider that can only lock with the server's key is
// refused before anything is sent. A Wizard's request reaches the provider as it was given.
public sealed class WalletTokenLockSignerTests : IDisposable
{
    private const string DnaKey = "kkkkkkkkkkkkkkkkkkkkkkkkkkkkkkkk";
    private const string StoredKey = "test-only-proven-signing-key";
    private readonly Guid _avatarId = Guid.NewGuid();
    private readonly List<ILockWeb3TokenRequest> _sent = new();

    public WalletTokenLockSignerTests() => CallerIs(AvatarType.User);
    public void Dispose() { OASISRequestContext.CurrentAvatar = null; OASISRequestContext.CurrentAvatarId = null; }

    private void CallerIs(AvatarType type)
    {
        OASISRequestContext.CurrentAvatar = new NextGenSoftware.OASIS.API.Core.Holons.Avatar { Id = _avatarId, AvatarType = new EnumValue<AvatarType>(type) };
        OASISRequestContext.CurrentAvatarId = _avatarId;
    }

    private ProviderWallet Proven(ProviderType chain, string address) => new()
    {
        Id = Guid.NewGuid(), WalletId = Guid.NewGuid(), AvatarId = _avatarId, IsDefaultWallet = true, ProviderType = chain,
        WalletAddress = address, PublicKey = "proven-public-" + address, PrivateKey = Rijndael.Encrypt(StoredKey, DnaKey, KeySize.Aes256)
    };

    private ProviderWallet WatchOnly(ProviderType chain, string address) => new()
    {
        Id = Guid.NewGuid(), WalletId = Guid.NewGuid(), AvatarId = _avatarId, ProviderType = chain,
        WalletAddress = address, PublicKey = "watched-public-" + address
    };

    private WalletManager Build(ProviderType chain, bool nodeSigned, params IProviderWallet[] wallets) => Build(chain, nodeSigned, false, wallets);

    private WalletManager Build(ProviderType chain, bool nodeSigned, bool signsWithSuppliedKey, params IProviderWallet[] wallets)
    {
        var stored = new Dictionary<ProviderType, List<IProviderWallet>> { [chain] = wallets.ToList() };
        var storage = new Mock<IOASISStorageProvider>(); storage.SetupAllProperties();
        var local = storage.As<IOASISLocalStorageProvider>(); storage.As<IPrivateAccountStore>();
        storage.Object.ProviderType = new EnumValue<ProviderType>(ProviderType.SQLLiteDBOASIS);
        storage.Object.ProviderCategory = new EnumValue<ProviderCategory>(ProviderCategory.StorageLocal);
        storage.Object.ProviderName = "lock-signer-test"; storage.Object.IsProviderActivated = true;
        storage.Setup(p => p.ActivateProvider()).Returns(new OASISResult<bool>(true));
        local.Setup(p => p.LoadProviderWalletsForAvatarByIdAsync(_avatarId)).ReturnsAsync(() =>
            new OASISResult<Dictionary<ProviderType, List<IProviderWallet>>>(stored));
        local.Setup(p => p.LoadProviderWalletsForAvatarById(_avatarId)).Returns(() =>
            new OASISResult<Dictionary<ProviderType, List<IProviderWallet>>>(stored));

        var chainProvider = new Mock<IOASISBlockchainStorageProvider>();
        if (nodeSigned) chainProvider.As<IOASISNodeSignedTokenLockProvider>();
        if (signsWithSuppliedKey) chainProvider.As<IOASISSuppliedKeyTokenLockProvider>();
        chainProvider.SetupGet(p => p.ProviderType).Returns(new EnumValue<ProviderType>(chain));
        OASISResult<ITransactionResponse> Lock(ILockWeb3TokenRequest r)
        {
            _sent.Add(r);
            return new OASISResult<ITransactionResponse>(new TransactionResponse { TransactionResult = "lock-digest" });
        }
        chainProvider.Setup(p => p.LockTokenAsync(It.IsAny<ILockWeb3TokenRequest>())).Returns((ILockWeb3TokenRequest r) => Task.FromResult(Lock(r)));
        chainProvider.Setup(p => p.LockToken(It.IsAny<ILockWeb3TokenRequest>())).Returns((ILockWeb3TokenRequest r) => Lock(r));

        var dna = new OASISDNA(); dna.OASIS.HyperDriveMode = HyperDriveModes.V2;
        dna.OASIS.Security = new SecuritySettings { OASISProviderPrivateKeys = new EncryptionSettings
            { Rijndael256EncryptionEnabled = true, Rijndael256Key = DnaKey } };
        dna.OASIS.StorageProviders = new StorageProviderSettings { LogSwitchingProviders = false };
        var providers = new ProviderManager(null, dna);
        providers.RegisterProvider(storage.Object); providers.RegisterProvider(chainProvider.Object);
        providers.SetAndActivateCurrentStorageProvider(storage.Object);
        return new WalletManager(null, dna, providers);
    }

    private LockWeb4TokenRequest Request(ProviderType chain, string from = null, string key = null) => new()
    {
        ProviderType = new EnumValue<ProviderType>(chain), LockedByAvatarId = _avatarId,
        TokenAddress = "token", FromWalletAddress = from, FromWalletPrivateKey = key
    };

    private static async Task<OASISResult<ITransactionResponse>[]> BothWays(WalletManager manager, ILockWeb4TokenRequest request)
        => new[] { await manager.LockTokenAsync(request), manager.LockToken(request) };

    [Fact]
    public async Task AnOrdinaryAccountIsRefusedOnAServerSignedLockWithNothingSent()
    {
        var manager = Build(ProviderType.AptosOASIS, true, Proven(ProviderType.AptosOASIS, "mine"));
        foreach (var result in await BothWays(manager, Request(ProviderType.AptosOASIS)))
        {
            Assert.True(result.IsError);
            Assert.Equal(WalletManager.TokenLockNeedsWizardErrorCode, result.ErrorCode);
            Assert.Contains("Wizard", result.Message);
        }
        Assert.Empty(_sent);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("0xABCDEF", null)]
    [InlineData("0xabcdef", StoredKey)]
    public async Task TheCallersOwnProvenWalletSignsTheLock(string from, string key)
    {
        var manager = Build(ProviderType.EthereumOASIS, false, Proven(ProviderType.EthereumOASIS, "0xAbCdEf"));
        foreach (var result in await BothWays(manager, Request(ProviderType.EthereumOASIS, from, key)))
            Assert.False(result.IsError, result.Message);
        Assert.Equal(2, _sent.Count);
        Assert.All(_sent, r => { Assert.Equal(StoredKey, r.FromWalletPrivateKey); Assert.Equal("0xAbCdEf", r.FromWalletAddress); });
    }

    [Theory]
    [InlineData("someone-elses", null)]
    [InlineData("watched", null)]
    [InlineData("MINE", null)]
    [InlineData(null, "a-key-that-is-not-the-wallets")]
    public async Task AnAddressOrKeyThatIsNotTheCallersProvenWalletIsRefused(string from, string key)
    {
        var manager = Build(ProviderType.HoloOASIS, false, Proven(ProviderType.HoloOASIS, "mine"), WatchOnly(ProviderType.HoloOASIS, "watched"));
        foreach (var result in await BothWays(manager, Request(ProviderType.HoloOASIS, from, key)))
        {
            Assert.True(result.IsError);
            Assert.Equal(KeyManager.WalletOwnershipNotProvenErrorCode, result.ErrorCode);
        }
        Assert.Empty(_sent);
    }

    [Fact]
    public async Task ASuppliedKeyThatSignsTheLockIsPassedOnForAWalletOasisDoesNotHold()
    {
        var manager = Build(ProviderType.EthereumOASIS, false, true);
        foreach (var result in await BothWays(manager, Request(ProviderType.EthereumOASIS, "0xNotStored", "callers-own-key")))
        {
            Assert.False(result.IsError, result.Message);
            Assert.DoesNotContain("callers-own-key", result.Message ?? "");
        }
        Assert.Equal(2, _sent.Count);
        Assert.All(_sent, r => { Assert.Equal("callers-own-key", r.FromWalletPrivateKey); Assert.Equal("0xNotStored", r.FromWalletAddress); });
    }

    [Fact]
    public async Task ASuppliedKeyDoesNotGetAnOrdinaryAccountPastAServerSignedLock()
    {
        var manager = Build(ProviderType.AptosOASIS, true, true, Proven(ProviderType.AptosOASIS, "mine"));
        foreach (var result in await BothWays(manager, Request(ProviderType.AptosOASIS, "mine", "callers-own-key")))
        {
            Assert.Equal(WalletManager.TokenLockNeedsWizardErrorCode, result.ErrorCode);
            Assert.DoesNotContain("callers-own-key", result.Message + result.DetailedMessage + result.Exception);
        }
        Assert.Empty(_sent);
    }

    [Fact]
    public async Task ACallWithNoSignedInAvatarIsTreatedAsAnOrdinaryAccount()
    {
        var manager = Build(ProviderType.AptosOASIS, true);
        OASISRequestContext.CurrentAvatar = null;
        foreach (var result in await BothWays(manager, Request(ProviderType.AptosOASIS)))
            Assert.Equal(WalletManager.TokenLockNeedsWizardErrorCode, result.ErrorCode);
        Assert.Empty(_sent);
    }

    [Fact]
    public async Task AWizardsRequestReachesTheProviderAsGiven()
    {
        var manager = Build(ProviderType.AptosOASIS, true);
        CallerIs(AvatarType.Wizard);
        foreach (var result in await BothWays(manager, Request(ProviderType.AptosOASIS, "any-address")))
            Assert.False(result.IsError, result.Message);
        Assert.All(_sent, r => { Assert.Equal("any-address", r.FromWalletAddress); Assert.Null(r.FromWalletPrivateKey); });
        Assert.Equal(2, _sent.Count);
    }
}
