using NextGenSoftware.OASIS.API.Core.Holons;
using System.Reflection;
using Moq;
using NextGenSoftware.OASIS.API.Core;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Requests;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Responses;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.API.Core.Objects.NFT.Requests;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.ONODE.Core.Managers;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;
using Rijndael256;

namespace NextGenSoftware.OASIS.API.ONODE.Core.UnitTests;

// A minter-signed NFT provider signs a mint with the minting avatar's own keys. NFTManager resolves them for the
// authenticated caller only, passes them in the request for the one provider call, and clears them afterwards.
[Collection("NFT provider registry")]
public sealed class NFTMinterSignedKeysTests : IDisposable
{
    private const string EncryptionKey = "kkkkkkkkkkkkkkkkkkkkkkkkkkkkkkkk";
    private static readonly FieldInfo WalletManagerInstance = typeof(WalletManager).GetField("_instance", BindingFlags.NonPublic | BindingFlags.Static)!;
    private readonly object? previousWalletManager = WalletManagerInstance.GetValue(null);
    private readonly Guid? previousCaller = OASISRequestContext.CurrentAvatarId;
    private readonly Dictionary<Guid, Dictionary<ProviderType, List<IProviderWallet>>> wallets = new();

    public NFTMinterSignedKeysTests()
    {
        var storage = new Mock<IOASISStorageProvider>();
        storage.As<NextGenSoftware.OASIS.API.Core.Interfaces.IPrivateAccountStore>(); // as the real database providers are
        storage.SetupAllProperties();
        var local = storage.As<IOASISLocalStorageProvider>();
        storage.Object.ProviderType = new EnumValue<ProviderType>(ProviderType.SQLLiteDBOASIS);
        storage.Object.ProviderCategory = new EnumValue<ProviderCategory>(ProviderCategory.StorageLocal);
        storage.Object.IsProviderActivated = true;
        storage.Setup(p => p.ActivateProvider()).Returns(new OASISResult<bool>(true));
        storage.Setup(p => p.LoadAvatar(It.IsAny<Guid>(), It.IsAny<int>())).Returns((Guid id, int v) => new OASISResult<IAvatar>(new Avatar { Id = id }));
        storage.Setup(p => p.LoadAvatarAsync(It.IsAny<Guid>(), It.IsAny<int>())).ReturnsAsync((Guid id, int v) => new OASISResult<IAvatar>(new Avatar { Id = id }));
        local.Setup(p => p.LoadProviderWalletsForAvatarByIdAsync(It.IsAny<Guid>()))
            .ReturnsAsync((Guid id) => new OASISResult<Dictionary<ProviderType, List<IProviderWallet>>>(wallets.TryGetValue(id, out var w) ? w : new()));
        local.Setup(p => p.LoadProviderWalletsForAvatarById(It.IsAny<Guid>()))
            .Returns((Guid id) => new OASISResult<Dictionary<ProviderType, List<IProviderWallet>>>(wallets.TryGetValue(id, out var w) ? w : new()));

        var dna = new OASISDNA();
        dna.OASIS.HyperDriveMode = HyperDriveModes.V2;
        dna.OASIS.StorageProviders = new StorageProviderSettings { LogSwitchingProviders = false };
        dna.OASIS.Security ??= new SecuritySettings();
        dna.OASIS.Security.OASISProviderPrivateKeys = new EncryptionSettings { Rijndael256EncryptionEnabled = true, Rijndael256Key = EncryptionKey };
        var providers = new ProviderManager(null, dna) { IsAutoFailOverEnabled = false, IsAutoLoadBalanceEnabled = false };
        providers.RegisterProvider(storage.Object);
        Assert.False(providers.SetAndActivateCurrentStorageProvider(storage.Object).IsError);
        WalletManagerInstance.SetValue(null, new WalletManager(null, dna, providers));
    }

    public void Dispose()
    {
        WalletManagerInstance.SetValue(null, previousWalletManager);
        OASISRequestContext.CurrentAvatarId = previousCaller;
    }

    [Fact]
    public async Task MinterSignedProviderReceivesOnlyTheCallersProvenKeysForTheCall()
    {
        var caller = Guid.NewGuid();
        AddWallet(caller, "0xaaaa000000000000000000000000000000000001", "caller-proven-key");
        AddWallet(caller, "0xaaaa000000000000000000000000000000000002", null);
        OASISRequestContext.CurrentAvatarId = caller;
        var request = new MintWeb3NFTRequest { MintedByAvatarId = caller, NumberToMint = 1 };
        IReadOnlyList<string>? seen = null;
        var provider = MinterSigned(r => seen = r.SigningPrivateKeys?.ToList());

        var result = await Submit(provider.Object, request);

        Assert.False(result.IsError, result.Message);
        Assert.Equal(new[] { "caller-proven-key" }, seen);
        Assert.Null(request.SigningPrivateKeys);
    }

    [Fact]
    public async Task KeysAreDroppedWhenTheProviderThrows()
    {
        var caller = Guid.NewGuid();
        AddWallet(caller, "0xaaaa000000000000000000000000000000000006", "caller-proven-key");
        OASISRequestContext.CurrentAvatarId = caller;
        var request = new MintWeb3NFTRequest { MintedByAvatarId = caller, NumberToMint = 3, Amount = 3 };
        IReadOnlyList<string>? held = null;
        string[]? seen = null;
        var provider = MinterSigned(r =>
        {
            held = r.SigningPrivateKeys;
            seen = r.SigningPrivateKeys?.ToArray();
            throw new InvalidOperationException("chain unavailable");
        });

        await Assert.ThrowsAsync<InvalidOperationException>(() => Submit(provider.Object, request));

        Assert.Equal(new[] { "caller-proven-key" }, seen);
        Assert.Null(request.SigningPrivateKeys);
        Assert.Empty(held!);
        Assert.Equal(3, request.NumberToMint);
        Assert.Equal(3m, request.Amount);
    }

    [Fact]
    public async Task MintForAnotherAvatarIsRefusedBeforeTheProvider()
    {
        var minter = Guid.NewGuid();
        AddWallet(minter, "0xaaaa000000000000000000000000000000000003", "minter-key");
        OASISRequestContext.CurrentAvatarId = Guid.NewGuid();
        var provider = MinterSigned(_ => throw new InvalidOperationException("The provider must not be called."));
        var request = new MintWeb3NFTRequest { MintedByAvatarId = minter, NumberToMint = 1 };

        var result = await Submit(provider.Object, request);

        Assert.True(result.IsError);
        Assert.Equal(WalletManager.SigningKeyAccessDeniedErrorCode, result.ErrorCode);
        Assert.Null(request.SigningPrivateKeys);
    }

    [Fact]
    public async Task CallerWithoutASigningWalletIsRefusedBeforeTheProvider()
    {
        var caller = Guid.NewGuid();
        AddWallet(caller, "0xaaaa000000000000000000000000000000000004", null);
        OASISRequestContext.CurrentAvatarId = caller;
        var provider = MinterSigned(_ => throw new InvalidOperationException("The provider must not be called."));

        var result = await Submit(provider.Object, new MintWeb3NFTRequest { MintedByAvatarId = caller, NumberToMint = 1 });

        Assert.True(result.IsError);
        Assert.Equal(WalletManager.OwnerKeyRequiredErrorCode, result.ErrorCode);
    }

    [Fact]
    public async Task OtherProvidersGetNoKeys()
    {
        var caller = Guid.NewGuid();
        AddWallet(caller, "0xaaaa000000000000000000000000000000000005", "caller-proven-key");
        OASISRequestContext.CurrentAvatarId = caller;
        var request = new MintWeb3NFTRequest { MintedByAvatarId = caller, NumberToMint = 1 };
        IReadOnlyList<string>? seen = new List<string> { "not-called" };
        var provider = new Mock<IOASISNFTProvider>(MockBehavior.Strict);
        provider.Setup(p => p.MintNFTAsync(request)).Returns((IMintWeb3NFTRequest r) =>
        {
            seen = r.SigningPrivateKeys;
            return Task.FromResult(new OASISResult<IWeb3NFTTransactionResponse>());
        });

        await Submit(provider.Object, request);

        Assert.Null(seen);
    }

    private void AddWallet(Guid avatarId, string address, string? plainKey)
    {
        if (!wallets.TryGetValue(avatarId, out var byChain)) wallets[avatarId] = byChain = new();
        if (!byChain.TryGetValue(ProviderType.EthereumOASIS, out var list)) byChain[ProviderType.EthereumOASIS] = list = new();
        list.Add(new ProviderWallet
        {
            Id = Guid.NewGuid(), WalletId = Guid.NewGuid(), AvatarId = avatarId, ProviderType = ProviderType.EthereumOASIS, WalletAddress = address,
            PrivateKey = plainKey == null ? null : Rijndael.Encrypt(plainKey, EncryptionKey, KeySize.Aes256),
            IsDefaultWallet = list.Count == 0 && plainKey != null
        });
    }

    private static Mock<IOASISMinterSignedNFTProvider> MinterSigned(Action<IMintWeb3NFTRequest> onMint)
    {
        var provider = new Mock<IOASISMinterSignedNFTProvider>(MockBehavior.Strict);
        provider.As<IOASISProvider>().SetupGet(p => p.ProviderType).Returns(new EnumValue<ProviderType>(ProviderType.EthereumOASIS));
        provider.Setup(p => p.MintNFTAsync(It.IsAny<IMintWeb3NFTRequest>())).Returns((IMintWeb3NFTRequest r) =>
        {
            onMint(r);
            return Task.FromResult(new OASISResult<IWeb3NFTTransactionResponse>());
        });
        return provider;
    }

    private static Task<OASISResult<IWeb3NFTTransactionResponse>> Submit(IOASISNFTProvider provider, IMintWeb3NFTRequest request)
    {
        var method = typeof(NFTManager).GetMethod("MintSingleNFTAsync", BindingFlags.Static | BindingFlags.NonPublic)!;
        return (Task<OASISResult<IWeb3NFTTransactionResponse>>)method.Invoke(null, new object[] { provider, request })!;
    }
}
