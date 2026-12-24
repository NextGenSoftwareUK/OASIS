using System.Reflection;
using Moq;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.API.Core.UnitTests;

/// <summary>Tests that set the process-wide signed-in avatar (or the caller-identity mode) run alone.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class ProcessCallerIdentityCollection
{
    public const string Name = "Process-wide caller identity";
}

/// <summary>Saves and restores the process-wide signed-in avatar and clears the request context for one test.</summary>
internal sealed class SignedInAvatarScope : IDisposable
{
    internal static readonly FieldInfo LoggedInField = typeof(AvatarManager).GetField("_loggedInAvatar", BindingFlags.NonPublic | BindingFlags.Static)!;
    private static readonly FieldInfo AvatarManagerInstance = typeof(AvatarManager).GetField("_instance", BindingFlags.NonPublic | BindingFlags.Static)!;
    private readonly object? previousLoggedIn = LoggedInField.GetValue(null);
    private readonly object? previousManager = AvatarManagerInstance.GetValue(null);
    private readonly IAvatar? previousAvatar = OASISRequestContext.CurrentAvatar;
    private readonly Guid? previousAvatarId = OASISRequestContext.CurrentAvatarId;

    internal SignedInAvatarScope()
    {
        OASISRequestContext.CurrentAvatar = null;
        OASISRequestContext.CurrentAvatarId = null;
        LoggedInField.SetValue(null, null);
    }

    /// <summary>Signs <paramref name="avatar"/> in to the process the way AvatarManager.Authenticate does.</summary>
    internal static void SignIn(IAvatar? avatar) => AvatarManager.LoggedInAvatar = avatar;

    /// <summary>Installs <paramref name="manager"/> as AvatarManager.Instance for this test.</summary>
    internal static void UseAvatarManager(AvatarManager manager) => AvatarManagerInstance.SetValue(null, manager);

    public void Dispose()
    {
        LoggedInField.SetValue(null, previousLoggedIn);
        AvatarManagerInstance.SetValue(null, previousManager);
        OASISRequestContext.CurrentAvatar = previousAvatar;
        OASISRequestContext.CurrentAvatarId = previousAvatarId;
    }
}

// On a shared API host the process-wide signed-in avatar is whoever authenticated last, so it never identifies the
// caller: only the avatar of the current request may sign or read its own keys. A flow with no request context has no
// caller and is refused before any wallet is read.
[Collection(ProcessCallerIdentityCollection.Name)]
public sealed class CallerIdentityApiHostTests
{
    private static readonly Avatar Victim = new() { Id = Guid.NewGuid(), Username = "victim-avatar" };

    [Fact]
    public void SigningForTheSignedInAvatarWithoutARequestIsRefused()
    {
        using var scope = new SignedInAvatarScope();
        SignedInAvatarScope.SignIn(Victim);

        var result = WalletManager.RequireCallerAvatar(Victim.Id);

        Assert.True(result.IsError);
        Assert.Equal(WalletManager.SigningKeyAccessDeniedErrorCode, result.ErrorCode);
        Assert.Null(WalletManager.CurrentCallerAvatarId);
    }

    [Fact]
    public void RequestAvatarIsTheCallerWhateverTheSignedInAvatar()
    {
        using var scope = new SignedInAvatarScope();
        SignedInAvatarScope.SignIn(Victim);
        var caller = Guid.NewGuid();
        OASISRequestContext.CurrentAvatarId = caller;

        Assert.False(WalletManager.RequireCallerAvatar(caller).IsError);
        Assert.True(WalletManager.RequireCallerAvatar(Victim.Id).IsError);
        Assert.Equal(caller, WalletManager.CurrentCallerAvatarId);
    }

    [Theory]
    [InlineData("id")]
    [InlineData("username")]
    [InlineData("all-by-id")]
    [InlineData("all-by-username")]
    public void PrivateKeysOfTheSignedInAvatarAreNotReadWithoutARequest(string route)
    {
        using var scope = new SignedInAvatarScope();
        SignedInAvatarScope.SignIn(Victim);
        var (manager, storage, local) = KeyManagerOverUnreadableStorage();

        var error = route switch
        {
            "id" => manager.GetProviderPrivateKeysForAvatarById(Victim.Id, ProviderType.EthereumOASIS).ErrorCode,
            "username" => manager.GetProviderPrivateKeysForAvatarByUsername(Victim.Username, ProviderType.EthereumOASIS).ErrorCode,
            "all-by-id" => manager.GetAllProviderPrivateKeysForAvatarById(Victim.Id).ErrorCode,
            _ => manager.GetAllProviderPrivateKeysForAvatarByUsername(Victim.Username).ErrorCode
        };

        Assert.Equal(WalletManager.SigningKeyAccessDeniedErrorCode, error);
        local.Verify(p => p.LoadProviderWalletsForAvatarById(It.IsAny<Guid>()), Times.Never);
        storage.Verify(p => p.LoadAvatar(It.IsAny<Guid>(), It.IsAny<int>()), Times.Never);
        storage.Verify(p => p.LoadAvatarByUsername(It.IsAny<string>(), It.IsAny<int>()), Times.Never);
    }

    [Fact]
    public void TheSystemAccountStandInIsNeverACaller()
    {
        using var scope = new SignedInAvatarScope();
        var systemAccount = Guid.NewGuid();
        var dna = new OASISDNA();
        dna.OASIS.OASISSystemAccountId = systemAccount.ToString();
        dna.OASIS.StorageProviders = new StorageProviderSettings { LogSwitchingProviders = false };
        var providers = new ProviderManager(null, dna) { IsAutoFailOverEnabled = false, IsAutoLoadBalanceEnabled = false };
        SignedInAvatarScope.UseAvatarManager(new AvatarManager(null, dna, providers));

        Assert.Equal(systemAccount, AvatarManager.LoggedInAvatar.Id);
        var result = WalletManager.RequireCallerAvatar(systemAccount);

        Assert.True(result.IsError);
        Assert.Equal(WalletManager.SigningKeyAccessDeniedErrorCode, result.ErrorCode);
    }

    internal static (KeyManager Manager, Mock<IOASISStorageProvider> Storage, Mock<IOASISLocalStorageProvider> Local) KeyManagerOverUnreadableStorage()
    {
        var storage = new Mock<IOASISStorageProvider>();
        storage.SetupAllProperties();
        var local = storage.As<IOASISLocalStorageProvider>(); storage.As<NextGenSoftware.OASIS.API.Core.Interfaces.IPrivateAccountStore>(); /* a private local store, as SQLite is */
        storage.Object.ProviderType = new EnumValue<ProviderType>(ProviderType.SQLLiteDBOASIS);
        storage.Object.ProviderCategory = new EnumValue<ProviderCategory>(ProviderCategory.StorageLocal);
        storage.Object.ProviderName = "caller-identity-boundary";
        storage.Object.IsProviderActivated = true;
        storage.Setup(p => p.ActivateProvider()).Returns(new OASISResult<bool>(true));
        local.Setup(p => p.LoadProviderWalletsForAvatarById(It.IsAny<Guid>())).Throws(new InvalidOperationException("Credential store must not be read."));
        storage.Setup(p => p.LoadAvatar(It.IsAny<Guid>(), It.IsAny<int>())).Throws(new InvalidOperationException("Identity store must not be read."));
        storage.Setup(p => p.LoadAvatarByUsername(It.IsAny<string>(), It.IsAny<int>())).Throws(new InvalidOperationException("Identity store must not be read."));
        var dna = new OASISDNA();
        dna.OASIS.StorageProviders = new StorageProviderSettings { LogSwitchingProviders = false };
        var providers = new ProviderManager(null, dna);
        providers.RegisterProvider(storage.Object);
        Assert.False(providers.SetAndActivateCurrentStorageProvider(storage.Object).IsError);
        var manager = new KeyManager(null, dna, providers);
        storage.Invocations.Clear();
        return (manager, storage, local);
    }
}
