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

/// <summary>Wallet storage with avatars' wallets, a signed-in caller and an escrow-capable blockchain provider that
/// records the unlock request it receives. Shared by the unlock tests that reach the provider.</summary>
internal sealed class UnlockCallerRig : IDisposable
{
    internal const string EncryptionKey = "kkkkkkkkkkkkkkkkkkkkkkkkkkkkkkkk";
    private readonly Guid? previousCaller = OASISRequestContext.CurrentAvatarId;
    internal readonly Dictionary<Guid, Dictionary<ProviderType, List<IProviderWallet>>> Wallets = new();
    internal readonly Mock<IOASISBlockchainStorageProvider> Chain = new();
    internal readonly List<IUnlockWeb3TokenRequest> Submitted = new();
    internal readonly List<IMintWeb3TokenRequest> Minted = new();
    internal readonly List<ICreateWeb3TokenRequest> Created = new();
    /// <summary>The signing keys each provider call saw, copied while the call ran.</summary>
    internal readonly List<string[]?> KeysSeen = new();
    internal WalletManager Manager { get; }
    internal ProviderType ChainType { get; }

    internal UnlockCallerRig(ProviderType chainType = ProviderType.HashgraphOASIS, Func<IUnlockWeb3TokenRequest, OASISResult<ITransactionResponse>>? submit = null,
        Func<IMintWeb3TokenRequest, OASISResult<ITransactionResponse>>? mint = null, Func<ICreateWeb3TokenRequest, OASISResult<ICreateTokenResponse>>? create = null)
    {
        ChainType = chainType;
        var storage = new Mock<IOASISStorageProvider>();
        storage.SetupAllProperties();
        var local = storage.As<IOASISLocalStorageProvider>(); storage.As<NextGenSoftware.OASIS.API.Core.Interfaces.IPrivateAccountStore>(); /* a private local store, as SQLite is */
        storage.Object.ProviderType = new EnumValue<ProviderType>(ProviderType.SQLLiteDBOASIS);
        storage.Object.ProviderCategory = new EnumValue<ProviderCategory>(ProviderCategory.StorageLocal);
        storage.Object.IsProviderActivated = true;
        storage.Setup(p => p.ActivateProvider()).Returns(new OASISResult<bool>(true));
        local.Setup(p => p.LoadProviderWalletsForAvatarById(It.IsAny<Guid>()))
            .Returns((Guid id) => new OASISResult<Dictionary<ProviderType, List<IProviderWallet>>>(Wallets.TryGetValue(id, out var w) ? w : new()));
        local.Setup(p => p.LoadProviderWalletsForAvatarByIdAsync(It.IsAny<Guid>()))
            .ReturnsAsync((Guid id) => new OASISResult<Dictionary<ProviderType, List<IProviderWallet>>>(Wallets.TryGetValue(id, out var w) ? w : new()));

        Chain.As<IOASISIdBoundTokenEscrowProvider>();
        Chain.SetupGet(p => p.ProviderType).Returns(new EnumValue<ProviderType>(chainType));
        submit ??= _ => new OASISResult<ITransactionResponse>(new TransactionResponse { TransactionResult = "unlock-hash" });
        Chain.Setup(p => p.UnlockToken(It.IsAny<IUnlockWeb3TokenRequest>())).Returns((IUnlockWeb3TokenRequest r) => { Submitted.Add(r); KeysSeen.Add(r.SigningPrivateKeys?.ToArray()); return submit(r); });
        Chain.Setup(p => p.UnlockTokenAsync(It.IsAny<IUnlockWeb3TokenRequest>())).Returns((IUnlockWeb3TokenRequest r) => { Submitted.Add(r); KeysSeen.Add(r.SigningPrivateKeys?.ToArray()); return Task.FromResult(submit(r)); });
        mint ??= _ => new OASISResult<ITransactionResponse>(new TransactionResponse { TransactionResult = "mint-hash" });
        Chain.Setup(p => p.MintToken(It.IsAny<IMintWeb3TokenRequest>())).Returns((IMintWeb3TokenRequest r) => { Minted.Add(r); KeysSeen.Add(r.SigningPrivateKeys?.ToArray()); return mint(r); });
        Chain.Setup(p => p.MintTokenAsync(It.IsAny<IMintWeb3TokenRequest>())).Returns((IMintWeb3TokenRequest r) => { Minted.Add(r); KeysSeen.Add(r.SigningPrivateKeys?.ToArray()); return Task.FromResult(mint(r)); });
        create ??= _ => new OASISResult<ICreateTokenResponse>(new CreateTokenResponse { TokenAddress = "created-token", TransactionResult = "create-hash" });
        var issuer = Chain.As<IOASISTokenIssuerProvider>();
        issuer.Setup(p => p.CreateToken(It.IsAny<ICreateWeb3TokenRequest>())).Returns((ICreateWeb3TokenRequest r) => { Created.Add(r); KeysSeen.Add(r.SigningPrivateKeys?.ToArray()); return create(r); });
        issuer.Setup(p => p.CreateTokenAsync(It.IsAny<ICreateWeb3TokenRequest>())).Returns((ICreateWeb3TokenRequest r) => { Created.Add(r); KeysSeen.Add(r.SigningPrivateKeys?.ToArray()); return Task.FromResult(create(r)); });

        var dna = new OASISDNA();
        dna.OASIS.HyperDriveMode = HyperDriveModes.V2;
        dna.OASIS.StorageProviders = new StorageProviderSettings { LogSwitchingProviders = false };
        dna.OASIS.Security ??= new SecuritySettings();
        dna.OASIS.Security.OASISProviderPrivateKeys = new EncryptionSettings { Rijndael256EncryptionEnabled = true, Rijndael256Key = EncryptionKey };
        var providers = new ProviderManager(null, dna) { IsAutoFailOverEnabled = false, IsAutoLoadBalanceEnabled = false };
        providers.RegisterProvider(storage.Object);
        Assert.False(providers.SetAndActivateCurrentStorageProvider(storage.Object).IsError);
        Assert.True(providers.RegisterProvider(Chain.Object));
        Manager = new WalletManager(null, dna, providers);
    }

    /// <summary>Adds a wallet that holds the encrypted <paramref name="plainKey"/> (or no key, for a watch-only address).</summary>
    internal void AddWallet(Guid avatarId, string address, string? plainKey)
    {
        if (!Wallets.TryGetValue(avatarId, out var byChain)) Wallets[avatarId] = byChain = new();
        if (!byChain.TryGetValue(ChainType, out var list)) byChain[ChainType] = list = new();
        list.Add(new ProviderWallet
        {
            Id = Guid.NewGuid(), WalletId = Guid.NewGuid(), AvatarId = avatarId, ProviderType = ChainType, WalletAddress = address,
            PrivateKey = plainKey == null ? null : Rijndael.Encrypt(plainKey, EncryptionKey, KeySize.Aes256),
            IsDefaultWallet = list.Count == 0 && plainKey != null
        });
    }

    internal static void SignIn(Guid avatarId) => OASISRequestContext.CurrentAvatarId = avatarId;

    internal UnlockWeb4TokenRequest Request(Guid unlockedBy) => new()
    {
        ProviderType = new EnumValue<ProviderType>(ChainType), UnlockedByAvatarId = unlockedBy,
        Web3TokenId = Guid.NewGuid(), LockId = Guid.NewGuid(), EscrowContractAddress = "0.0.9001", TokenAddress = "0.0.3001"
    };

    public void Dispose() => OASISRequestContext.CurrentAvatarId = previousCaller;
}

// A token unlock is signed with the releasing avatar's own proven keys. WalletManager resolves them for the
// authenticated caller and passes them in the request; the provider never looks keys up from UnlockedByAvatarId.
[Collection(ProcessCallerIdentityCollection.Name)]
public sealed class WalletUnlockCallerKeysTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task UnlockPassesOnlyTheCallersProvenKeysToTheProvider(bool asynchronous)
    {
        using var rig = new UnlockCallerRig();
        var caller = Guid.NewGuid();
        rig.AddWallet(caller, "0.0.1001", "caller-proven-key");
        rig.AddWallet(caller, "0.0.1002", null);
        UnlockCallerRig.SignIn(caller);
        var request = rig.Request(caller);

        var result = asynchronous ? await rig.Manager.UnlockTokenAsync(request.UnlockedByAvatarId, request) : rig.Manager.UnlockToken(request.UnlockedByAvatarId, request);

        Assert.False(result.IsError, result.Message);
        var submitted = Assert.Single(rig.Submitted);
        // During the provider call the request carried exactly the caller's proven key...
        Assert.Equal(new[] { "caller-proven-key" }, Assert.Single(rig.KeysSeen));
        // ...and once the call returned the keys were cleared from it.
        Assert.Null(submitted.SigningPrivateKeys);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task UnlockForAnotherAvatarIsRefusedBeforeTheProvider(bool asynchronous)
    {
        using var rig = new UnlockCallerRig();
        Guid caller = Guid.NewGuid(), other = Guid.NewGuid();
        rig.AddWallet(caller, "0.0.1001", "caller-proven-key");
        rig.AddWallet(other, "0.0.2001", "other-proven-key");
        UnlockCallerRig.SignIn(caller);
        var request = rig.Request(other);

        var result = asynchronous ? await rig.Manager.UnlockTokenAsync(request.UnlockedByAvatarId, request) : rig.Manager.UnlockToken(request.UnlockedByAvatarId, request);

        Assert.True(result.IsError);
        Assert.Equal("OASIS_PRIVATE_KEY_ACCESS_DENIED", result.ErrorCode);
        Assert.Empty(rig.Submitted);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task UnlockWithNoSignedInCallerIsRefusedBeforeTheProvider(bool asynchronous)
    {
        using var rig = new UnlockCallerRig();
        var owner = Guid.NewGuid();
        rig.AddWallet(owner, "0.0.1001", "owner-proven-key");
        OASISRequestContext.CurrentAvatarId = null;
        // No request avatar and an empty signed-in avatar: nobody is acting.
        var loggedIn = typeof(AvatarManager).GetField("_loggedInAvatar", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;
        var previous = loggedIn.GetValue(null);
        loggedIn.SetValue(null, new NextGenSoftware.OASIS.API.Core.Holons.Avatar { Id = Guid.Empty });
        var request = rig.Request(owner);

        OASISResult<ITransactionResponse> result;
        try { result = asynchronous ? await rig.Manager.UnlockTokenAsync(request.UnlockedByAvatarId, request) : rig.Manager.UnlockToken(request.UnlockedByAvatarId, request); }
        finally { loggedIn.SetValue(null, previous); }

        Assert.True(result.IsError);
        Assert.Equal("OASIS_PRIVATE_KEY_ACCESS_DENIED", result.ErrorCode);
        Assert.Empty(rig.Submitted);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task UnlockByACallerWithOnlyAWatchOnlyWalletIsRefusedBeforeTheProvider(bool asynchronous)
    {
        using var rig = new UnlockCallerRig();
        var caller = Guid.NewGuid();
        rig.AddWallet(caller, "0.0.1001", null);
        UnlockCallerRig.SignIn(caller);
        var request = rig.Request(caller);

        var result = asynchronous ? await rig.Manager.UnlockTokenAsync(request.UnlockedByAvatarId, request) : rig.Manager.UnlockToken(request.UnlockedByAvatarId, request);

        Assert.True(result.IsError);
        Assert.Equal("OWNER_KEY_REQUIRED", result.ErrorCode);
        Assert.Empty(rig.Submitted);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task UnlockKeysAreDroppedWhenTheProviderReturns(bool asynchronous)
    {
        using var rig = new UnlockCallerRig();
        var caller = Guid.NewGuid();
        rig.AddWallet(caller, "0.0.1001", "caller-proven-key");
        UnlockCallerRig.SignIn(caller);

        var result = asynchronous ? await rig.Manager.UnlockTokenAsync(caller, rig.Request(caller)) : rig.Manager.UnlockToken(caller, rig.Request(caller));

        Assert.False(result.IsError, result.Message);
        Assert.Equal(new[] { "caller-proven-key" }, Assert.Single(rig.KeysSeen));
        Assert.Null(Assert.Single(rig.Submitted).SigningPrivateKeys);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task UnlockKeysAreDroppedWhenTheProviderThrows(bool asynchronous)
    {
        IReadOnlyList<string>? held = null;
        using var rig = new UnlockCallerRig(submit: r => { held = r.SigningPrivateKeys; throw new InvalidOperationException("chain unavailable"); });
        var caller = Guid.NewGuid();
        rig.AddWallet(caller, "0.0.1001", "caller-proven-key");
        UnlockCallerRig.SignIn(caller);

        var result = asynchronous ? await rig.Manager.UnlockTokenAsync(caller, rig.Request(caller)) : rig.Manager.UnlockToken(caller, rig.Request(caller));

        Assert.True(result.IsError);
        Assert.Equal(new[] { "caller-proven-key" }, Assert.Single(rig.KeysSeen));
        Assert.Null(Assert.Single(rig.Submitted).SigningPrivateKeys);
        Assert.Empty(held!);
    }
}
