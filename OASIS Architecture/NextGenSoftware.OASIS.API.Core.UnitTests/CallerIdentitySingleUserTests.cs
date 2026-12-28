using Moq;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;
using Rijndael256;

namespace NextGenSoftware.OASIS.API.Core.UnitTests;

// A single-user process (the STAR CLI, a desktop app) opts in at startup to treating its signed-in avatar as the caller
// when there is no request context. An API host can never opt in, and the system-account stand-in is never a caller.
[Collection(ProcessCallerIdentityCollection.Name)]
public sealed class CallerIdentitySingleUserTests
{
    private const string EncryptionKey = "kkkkkkkkkkkkkkkkkkkkkkkkkkkkkkkk";

    [Fact]
    public void ProcessesAreApiHostsUnlessTheyOptIn()
    {
        OASISCallerIdentity.ResetForTests();
        Assert.Equal(OASISCallerIdentityMode.ApiHost, OASISCallerIdentity.Mode);
    }

    [Fact]
    public void SingleUserProcessSignsForItsSignedInAvatarOnly()
    {
        using var scope = new SignedInAvatarScope();
        var owner = new Avatar { Id = Guid.NewGuid(), Username = "desk-owner" };
        try
        {
            OASISCallerIdentity.ResetForTests();
            OASISCallerIdentity.UseSingleUserProcessMode();
            SignedInAvatarScope.SignIn(owner);

            Assert.False(WalletManager.RequireCallerAvatar(owner.Id).IsError);
            Assert.Equal(WalletManager.SigningKeyAccessDeniedErrorCode, WalletManager.RequireCallerAvatar(Guid.NewGuid()).ErrorCode);
            Assert.Equal(owner.Id, WalletManager.CurrentCallerAvatarId);
        }
        finally { OASISCallerIdentity.ResetForTests(); }
    }

    [Fact]
    public void SingleUserProcessReadsTheSignedInAvatarsOwnKeys()
    {
        using var scope = new SignedInAvatarScope();
        var owner = new Avatar { Id = Guid.NewGuid(), Username = "desk-owner" };
        var keys = KeyManagerWithWallet(owner.Id, "0xaaaa000000000000000000000000000000000001", "owner-key");
        try
        {
            OASISCallerIdentity.ResetForTests();
            OASISCallerIdentity.UseSingleUserProcessMode();
            SignedInAvatarScope.SignIn(owner);

            var byId = keys.GetProviderPrivateKeysForAvatarById(owner.Id, ProviderType.EthereumOASIS);
            var other = keys.GetProviderPrivateKeysForAvatarById(Guid.NewGuid(), ProviderType.EthereumOASIS);

            Assert.False(byId.IsError, byId.Message);
            Assert.Equal(new[] { "owner-key" }, byId.Result);
            Assert.Equal(WalletManager.SigningKeyAccessDeniedErrorCode, other.ErrorCode);
        }
        finally { OASISCallerIdentity.ResetForTests(); }
    }

    [Fact]
    public void TheRequestAvatarStillWinsInASingleUserProcess()
    {
        using var scope = new SignedInAvatarScope();
        var signedIn = new Avatar { Id = Guid.NewGuid(), Username = "desk-owner" };
        var caller = Guid.NewGuid();
        try
        {
            OASISCallerIdentity.ResetForTests();
            OASISCallerIdentity.UseSingleUserProcessMode();
            SignedInAvatarScope.SignIn(signedIn);
            OASISRequestContext.CurrentAvatarId = caller;

            Assert.Equal(caller, WalletManager.CurrentCallerAvatarId);
            Assert.True(WalletManager.RequireCallerAvatar(signedIn.Id).IsError);
        }
        finally { OASISCallerIdentity.ResetForTests(); }
    }

    [Fact]
    public void AnApiHostCanNeverOptIn()
    {
        using var scope = new SignedInAvatarScope();
        var victim = new Avatar { Id = Guid.NewGuid(), Username = "victim-avatar" };
        try
        {
            OASISCallerIdentity.UseApiHostMode();

            Assert.Throws<InvalidOperationException>(OASISCallerIdentity.UseSingleUserProcessMode);
            SignedInAvatarScope.SignIn(victim);
            Assert.Equal(OASISCallerIdentityMode.ApiHost, OASISCallerIdentity.Mode);
            Assert.True(WalletManager.RequireCallerAvatar(victim.Id).IsError);
        }
        finally { OASISCallerIdentity.ResetForTests(); }
    }

    [Fact]
    public void TheSystemAccountStandInIsNeverACallerInASingleUserProcess()
    {
        using var scope = new SignedInAvatarScope();
        var systemAccount = Guid.NewGuid();
        var dna = new OASISDNA();
        dna.OASIS.OASISSystemAccountId = systemAccount.ToString();
        dna.OASIS.StorageProviders = new StorageProviderSettings { LogSwitchingProviders = false };
        var providers = new ProviderManager(null, dna) { IsAutoFailOverEnabled = false, IsAutoLoadBalanceEnabled = false };
        SignedInAvatarScope.UseAvatarManager(new AvatarManager(null, dna, providers));
        try
        {
            OASISCallerIdentity.ResetForTests();
            OASISCallerIdentity.UseSingleUserProcessMode();

            Assert.Equal(systemAccount, AvatarManager.LoggedInAvatar.Id);
            Assert.Null(OASISCallerIdentity.CurrentCaller);
            Assert.True(WalletManager.RequireCallerAvatar(systemAccount).IsError);
        }
        finally { OASISCallerIdentity.ResetForTests(); }
    }

    private static KeyManager KeyManagerWithWallet(Guid avatarId, string address, string plainKey)
    {
        var wallets = new Dictionary<ProviderType, List<IProviderWallet>>
        {
            [ProviderType.EthereumOASIS] = new()
            {
                new ProviderWallet
                {
                    Id = Guid.NewGuid(), WalletId = Guid.NewGuid(), AvatarId = avatarId, ProviderType = ProviderType.EthereumOASIS,
                    WalletAddress = address, IsDefaultWallet = true,
                    PrivateKey = Rijndael.Encrypt(plainKey, EncryptionKey, KeySize.Aes256)
                }
            }
        };
        var storage = new Mock<IOASISStorageProvider>();
        storage.SetupAllProperties();
        var local = storage.As<IOASISLocalStorageProvider>(); storage.As<NextGenSoftware.OASIS.API.Core.Interfaces.IPrivateAccountStore>(); /* a private local store, as SQLite is */
        storage.Object.ProviderType = new EnumValue<ProviderType>(ProviderType.SQLLiteDBOASIS);
        storage.Object.ProviderCategory = new EnumValue<ProviderCategory>(ProviderCategory.StorageLocal);
        storage.Object.IsProviderActivated = true;
        storage.Setup(p => p.ActivateProvider()).Returns(new OASISResult<bool>(true));
        local.Setup(p => p.LoadProviderWalletsForAvatarById(It.IsAny<Guid>()))
            .Returns((Guid id) => new OASISResult<Dictionary<ProviderType, List<IProviderWallet>>>(id == avatarId ? wallets : new()));
        var dna = new OASISDNA();
        dna.OASIS.HyperDriveMode = HyperDriveModes.V2;
        dna.OASIS.StorageProviders = new StorageProviderSettings { LogSwitchingProviders = false };
        dna.OASIS.Security ??= new SecuritySettings();
        dna.OASIS.Security.OASISProviderPrivateKeys = new EncryptionSettings { Rijndael256EncryptionEnabled = true, Rijndael256Key = EncryptionKey };
        var providers = new ProviderManager(null, dna) { IsAutoFailOverEnabled = false, IsAutoLoadBalanceEnabled = false };
        providers.RegisterProvider(storage.Object);
        Assert.False(providers.SetAndActivateCurrentStorageProvider(storage.Object).IsError);
        return new KeyManager(null, dna, providers);
    }
}
