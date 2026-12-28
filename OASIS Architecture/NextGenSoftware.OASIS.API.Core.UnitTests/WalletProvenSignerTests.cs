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

// P2-02 / P2-03: only a proven wallet (one OASIS holds the private key for) can be a token sender or a burn
// identity. A wallet linked by public key, address or account name alone is watch-only: it can be listed and
// receive, but it never signs. These tests fail against the pre-fix code, which accepted any listed wallet as
// the sender and passed burns straight to the provider without resolving a proven burn wallet.
public sealed class WalletProvenSignerTests
{
    private const string DnaKey = "kkkkkkkkkkkkkkkkkkkkkkkkkkkkkkkk";
    private const string StoredKey = "test-only-proven-signing-key";

    private sealed class Fixture
    {
        public WalletManager Manager = null!;
        public int Sends;
        public string? SentFrom;
        public int Burns;
        public IBurnWeb3TokenRequest? Burned;
    }

    private static ProviderWallet Proven(Guid avatarId, ProviderType chain, string address, bool isDefault = true) => new()
    {
        Id = Guid.NewGuid(), WalletId = Guid.NewGuid(), AvatarId = avatarId, IsDefaultWallet = isDefault, ProviderType = chain,
        WalletAddress = address, PublicKey = "proven-public-" + address, PrivateKey = Rijndael.Encrypt(StoredKey, DnaKey, KeySize.Aes256)
    };

    private static ProviderWallet WatchOnly(Guid avatarId, ProviderType chain, string address, bool isDefault = false) => new()
    {
        Id = Guid.NewGuid(), WalletId = Guid.NewGuid(), AvatarId = avatarId, IsDefaultWallet = isDefault, ProviderType = chain,
        WalletAddress = address, PublicKey = "watched-public-" + address
    };

    private static Fixture Build(Guid avatarId, ProviderType chain, params IProviderWallet[] wallets)
    {
        var fixture = new Fixture();
        var stored = new Dictionary<ProviderType, List<IProviderWallet>> { [chain] = wallets.ToList() };
        var storage = new Mock<IOASISStorageProvider>(); storage.SetupAllProperties();
        var local = storage.As<IOASISLocalStorageProvider>(); storage.As<NextGenSoftware.OASIS.API.Core.Interfaces.IPrivateAccountStore>(); // a private local store, as SQLite is
        storage.Object.ProviderType = new EnumValue<ProviderType>(ProviderType.SQLLiteDBOASIS);
        storage.Object.ProviderCategory = new EnumValue<ProviderCategory>(ProviderCategory.StorageLocal);
        storage.Object.ProviderName = "proven-signer-test"; storage.Object.IsProviderActivated = true;
        storage.Setup(p => p.ActivateProvider()).Returns(new OASISResult<bool>(true));
        local.Setup(p => p.LoadProviderWalletsForAvatarByIdAsync(avatarId)).ReturnsAsync(() =>
            new OASISResult<Dictionary<ProviderType, List<IProviderWallet>>>(stored));
        local.Setup(p => p.LoadProviderWalletsForAvatarById(avatarId)).Returns(() =>
            new OASISResult<Dictionary<ProviderType, List<IProviderWallet>>>(stored));

        var chainProvider = new Mock<IOASISBlockchainStorageProvider>();
        chainProvider.SetupGet(p => p.ProviderType).Returns(new EnumValue<ProviderType>(chain));
        chainProvider.Setup(p => p.SendTokenAsync(It.IsAny<ISendWeb3TokenRequest>())).Returns((ISendWeb3TokenRequest r) =>
        {
            fixture.Sends++; fixture.SentFrom = r.FromWalletAddress;
            return Task.FromResult(new OASISResult<ITransactionResponse>(new TransactionResponse { TransactionResult = "digest" }));
        });
        OASISResult<ITransactionResponse> Burn(IBurnWeb3TokenRequest r)
        {
            fixture.Burns++; fixture.Burned = r;
            return new OASISResult<ITransactionResponse>(new TransactionResponse { TransactionResult = "burn-digest" });
        }
        chainProvider.Setup(p => p.BurnTokenAsync(It.IsAny<IBurnWeb3TokenRequest>())).Returns((IBurnWeb3TokenRequest r) => Task.FromResult(Burn(r)));
        chainProvider.Setup(p => p.BurnToken(It.IsAny<IBurnWeb3TokenRequest>())).Returns((IBurnWeb3TokenRequest r) => Burn(r));

        var dna = new OASISDNA(); dna.OASIS.HyperDriveMode = HyperDriveModes.V2;
        dna.OASIS.Security = new SecuritySettings { OASISProviderPrivateKeys = new EncryptionSettings
            { Rijndael256EncryptionEnabled = true, Rijndael256Key = DnaKey } };
        dna.OASIS.StorageProviders = new StorageProviderSettings { LogSwitchingProviders = false };
        var providers = new ProviderManager(null, dna);
        providers.RegisterProvider(storage.Object); providers.RegisterProvider(chainProvider.Object);
        providers.SetAndActivateCurrentStorageProvider(storage.Object);
        fixture.Manager = new WalletManager(null, dna, providers);
        return fixture;
    }

    private static SendWeb4TokenRequest Send(string? from, string? ownerKey) => new()
    {
        FromProvider = new EnumValue<ProviderType>(ProviderType.SuiOASIS),
        ToProvider = new EnumValue<ProviderType>(ProviderType.SuiOASIS),
        FromWalletAddress = from!, ToWalletAddress = "recipient", FromTokenAddress = "0x2::sui::SUI", Amount = 1,
        OwnerPrivateKey = ownerKey!
    };

    [Fact]
    public async Task SendWithAnExplicitKeyRefusesAWatchOnlySender()
    {
        var avatarId = Guid.NewGuid();
        var f = Build(avatarId, ProviderType.SuiOASIS, Proven(avatarId, ProviderType.SuiOASIS, "own"),
            WatchOnly(avatarId, ProviderType.SuiOASIS, "server-account"));

        var result = await f.Manager.SendTokenAsync(avatarId, Send("server-account", "caller-supplied-key"));

        Assert.True(result.IsError);
        Assert.Equal(0, f.Sends); // a watch-only link of someone else's address must never become a sender
    }

    [Fact]
    public async Task SendWithAnExplicitKeyAndNoSenderNeverPicksAWatchOnlyWallet()
    {
        var avatarId = Guid.NewGuid();
        var f = Build(avatarId, ProviderType.SuiOASIS, WatchOnly(avatarId, ProviderType.SuiOASIS, "server-account", isDefault: true));

        var result = await f.Manager.SendTokenAsync(avatarId, Send(null, "caller-supplied-key"));

        Assert.True(result.IsError);
        Assert.Equal(0, f.Sends);
    }

    [Fact]
    public async Task SendWithNoSenderResolvesTheProvenWalletNotAWatchOnlyWalletListedFirst()
    {
        var avatarId = Guid.NewGuid();
        var f = Build(avatarId, ProviderType.SuiOASIS, WatchOnly(avatarId, ProviderType.SuiOASIS, "server-account"),
            Proven(avatarId, ProviderType.SuiOASIS, "own"));

        var result = await f.Manager.SendTokenAsync(avatarId, Send(null, "caller-own-key"));

        Assert.False(result.IsError, result.Message);
        Assert.Equal(1, f.Sends);
        Assert.Equal("own", f.SentFrom);
    }

    [Fact]
    public async Task CrossChainSendRefusesASenderTheCallerHasNotProven()
    {
        var avatarId = Guid.NewGuid();
        var f = Build(avatarId, ProviderType.SuiOASIS, WatchOnly(avatarId, ProviderType.SuiOASIS, "server-account"));
        var request = Send("server-account", null);
        request.ToProvider = new EnumValue<ProviderType>(ProviderType.EthereumOASIS);

        var result = await f.Manager.SendTokenAsync(avatarId, request);

        Assert.True(result.IsError);
        Assert.Contains("watch-only", result.Message);
        Assert.Equal(0, f.Sends);
    }

    private static BurnWeb4TokenRequest BurnRequest(Guid avatarId, string? ownerKey = null) => new()
    {
        ProviderType = new EnumValue<ProviderType>(ProviderType.EOSIOOASIS), BurntByAvatarId = avatarId,
        Amount = 1, TokenAddress = "eosio.token", OwnerPublicKey = null!, OwnerPrivateKey = ownerKey!, OwnerSeedPhrase = null!
    };

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task BurnByAnAvatarWithOnlyAWatchOnlyWalletNeverReachesTheChain(bool synchronous)
    {
        var avatarId = Guid.NewGuid();
        var f = Build(avatarId, ProviderType.EOSIOOASIS, WatchOnly(avatarId, ProviderType.EOSIOOASIS, "srvacct", isDefault: true));

        var result = synchronous ? f.Manager.BurnToken(BurnRequest(avatarId)) : await f.Manager.BurnTokenAsync(BurnRequest(avatarId));

        Assert.True(result.IsError);
        Assert.Equal(KeyManager.WalletOwnershipNotProvenErrorCode, result.ErrorCode);
        Assert.Equal(0, f.Burns);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task BurnIsSignedByTheBurnersProvenWallet(bool synchronous)
    {
        var avatarId = Guid.NewGuid();
        var proven = Proven(avatarId, ProviderType.EOSIOOASIS, "aliceaccount1", isDefault: false);
        var f = Build(avatarId, ProviderType.EOSIOOASIS, WatchOnly(avatarId, ProviderType.EOSIOOASIS, "srvacct", isDefault: true), proven);

        var result = synchronous ? f.Manager.BurnToken(BurnRequest(avatarId)) : await f.Manager.BurnTokenAsync(BurnRequest(avatarId));

        Assert.False(result.IsError, result.Message);
        Assert.Equal(1, f.Burns);
        Assert.Equal(StoredKey, f.Burned!.OwnerPrivateKey);
        Assert.Equal(proven.PublicKey, f.Burned.OwnerPublicKey);
        Assert.Equal("aliceaccount1", f.Burned.GetType().GetProperty("FromWalletAddress")?.GetValue(f.Burned));
    }

    [Fact]
    public async Task BurnRefusesAKeyThatIsNotTheBurnersProvenKey()
    {
        var avatarId = Guid.NewGuid();
        var f = Build(avatarId, ProviderType.EOSIOOASIS, Proven(avatarId, ProviderType.EOSIOOASIS, "aliceaccount1"));

        var result = await f.Manager.BurnTokenAsync(BurnRequest(avatarId, "server-account-key"));

        Assert.True(result.IsError);
        Assert.Equal(0, f.Burns);
    }
}
