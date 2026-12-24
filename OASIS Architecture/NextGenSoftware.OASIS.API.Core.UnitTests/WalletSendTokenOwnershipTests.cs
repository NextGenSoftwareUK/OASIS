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

// R1-01: a same-provider send must originate from the authenticated caller's own signing wallet.
// Supplying OwnerPrivateKey/OwnerSeedPhrase must NOT bypass that check: otherwise a caller could name the
// server account (or anyone else's wallet) as the sender and have a provider that ignores the supplied key
// sign the transfer with its own funds. These tests fail against the pre-fix code, which skipped the whole
// ownership block whenever OwnerPrivateKey or OwnerSeedPhrase was present.
public sealed class WalletSendTokenOwnershipTests
{
    private const string StoredKey = "test-only-signing-key";

    private static (WalletManager manager, Func<int> submissions, Func<string> lastSigningKey, Func<string> lastFrom)
        Build(Guid avatarId)
    {
        var encrypted = Rijndael.Encrypt(StoredKey, new string('k', 32), KeySize.Aes256);
        var wallet = new ProviderWallet { Id = Guid.NewGuid(), AvatarId = avatarId, IsDefaultWallet = true,
            ProviderType = ProviderType.SuiOASIS, WalletAddress = "sender", PublicKey = "test-only-public", PrivateKey = encrypted };
        var storage = new Mock<IOASISStorageProvider>(); storage.SetupAllProperties();
        var local = storage.As<IOASISLocalStorageProvider>(); storage.As<NextGenSoftware.OASIS.API.Core.Interfaces.IPrivateAccountStore>(); // a private local store, as SQLite is
        storage.Object.ProviderType = new EnumValue<ProviderType>(ProviderType.SQLLiteDBOASIS);
        storage.Object.ProviderCategory = new EnumValue<ProviderCategory>(ProviderCategory.StorageLocal);
        storage.Object.ProviderName = "ownership-test"; storage.Object.IsProviderActivated = true;
        storage.Setup(p => p.ActivateProvider()).Returns(new OASISResult<bool>(true));
        local.Setup(p => p.LoadProviderWalletsForAvatarByIdAsync(avatarId)).ReturnsAsync(
            new OASISResult<Dictionary<ProviderType, List<IProviderWallet>>>(
                new() { [ProviderType.SuiOASIS] = new() { wallet } }));

        int submissions = 0; string signingKey = null; string from = null;
        var chain = new Mock<IOASISBlockchainStorageProvider>();
        chain.SetupGet(p => p.ProviderType).Returns(new EnumValue<ProviderType>(ProviderType.SuiOASIS));
        chain.Setup(p => p.SendTokenAsync(It.IsAny<ISendWeb3TokenRequest>())).Returns((ISendWeb3TokenRequest projected) =>
        {
            submissions++; signingKey = projected.OwnerPrivateKey; from = projected.FromWalletAddress;
            return Task.FromResult(new OASISResult<ITransactionResponse>(new TransactionResponse { TransactionResult = "digest" }));
        });

        var dna = new OASISDNA(); dna.OASIS.HyperDriveMode = HyperDriveModes.V2;
        dna.OASIS.Security = new SecuritySettings { OASISProviderPrivateKeys = new EncryptionSettings
            { Rijndael256EncryptionEnabled = true, Rijndael256Key = new string('k', 32) } };
        dna.OASIS.StorageProviders = new StorageProviderSettings { LogSwitchingProviders = false };
        var providers = new ProviderManager(null, dna); providers.RegisterProvider(storage.Object); providers.RegisterProvider(chain.Object);
        providers.SetAndActivateCurrentStorageProvider(storage.Object);
        var manager = new WalletManager(null, dna, providers);
        return (manager, () => submissions, () => signingKey, () => from);
    }

    [Theory]
    [InlineData("server-account")]
    [InlineData("another-owner")]
    public async Task SendRejectsAForeignSenderEvenWhenOwnerPrivateKeyIsSupplied(string foreignSender)
    {
        var avatarId = Guid.NewGuid();
        var (manager, submissions, _, _) = Build(avatarId);
        var request = new SendWeb4TokenRequest
        {
            FromProvider = new EnumValue<ProviderType>(ProviderType.SuiOASIS),
            ToProvider = new EnumValue<ProviderType>(ProviderType.SuiOASIS),
            FromWalletAddress = foreignSender,
            ToWalletAddress = "recipient",
            FromTokenAddress = "0x2::sui::SUI",
            Amount = 1,
            OwnerPrivateKey = "attacker-supplied-key"
        };

        var result = await manager.SendTokenAsync(avatarId, request);

        Assert.True(result.IsError);
        Assert.Equal(0, submissions()); // the provider must never be asked to sign a send from a wallet the caller does not own
    }

    [Fact]
    public async Task SendFromOwnWalletWithExplicitKeyStillWorks()
    {
        // The fix must not break the legitimate explicit-key path: a caller may sign with their own key to
        // send from a wallet they own. Only a foreign/server sender is rejected.
        var avatarId = Guid.NewGuid();
        var (manager, submissions, _, lastFrom) = Build(avatarId);
        var request = new SendWeb4TokenRequest
        {
            FromProvider = new EnumValue<ProviderType>(ProviderType.SuiOASIS),
            ToProvider = new EnumValue<ProviderType>(ProviderType.SuiOASIS),
            FromWalletAddress = "sender", // the caller's own wallet
            ToWalletAddress = "recipient",
            FromTokenAddress = "0x2::sui::SUI",
            Amount = 1,
            OwnerPrivateKey = "caller-own-key"
        };

        var result = await manager.SendTokenAsync(avatarId, request);

        Assert.False(result.IsError);
        Assert.Equal(1, submissions());
        Assert.Equal("sender", lastFrom());
    }
}
