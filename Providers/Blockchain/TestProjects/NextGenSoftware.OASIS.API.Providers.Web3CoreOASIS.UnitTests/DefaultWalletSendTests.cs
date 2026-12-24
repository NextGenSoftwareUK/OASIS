using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Responses;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.API.Providers.ArbitrumOASIS;
using NextGenSoftware.OASIS.API.Providers.AvalancheOASIS;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.Web3CoreOASIS.UnitTests;

// A send "by default wallet" looks up the default wallet of both avatars. The lookup succeeds with no wallet (a warning)
// when an avatar has no default, for example when its only wallet was linked by address. Each provider must return that
// as an OASISResult error and never read the missing wallet. Nothing here reaches a chain: the lookup fails first. The
// sender is the authenticated caller of the request, since only the caller's own wallet is ever looked up for signing.
[TestClass, DoNotParallelize]
public sealed class DefaultWalletSendTests
{
    private const string Key = "0000000000000000000000000000000000000000000000000000000000000001";
    private const string Contract = "0x0000000000000000000000000000000000000001";

    // Avatar records for the wallet manager. Each avatar has only a watch-only wallet, so it has no default wallet.
    private sealed class AvatarRecords(params IAvatar[] avatars) : EthereumOASIS.EthereumOASIS("http://127.0.0.1:1", Key, new BigInteger(1), Contract)
    {
        public override Task<OASISResult<bool>> ActivateProviderAsync() => Task.FromResult(ActivateProvider());
        public override OASISResult<bool> ActivateProvider() { IsProviderActivated = true; return new OASISResult<bool>(true); }
        public override Task<OASISResult<IAvatar>> LoadAvatarAsync(Guid id, int version = 0) => Task.FromResult(LoadAvatar(id, version));
        public override OASISResult<IAvatar> LoadAvatar(Guid id, int version = 0)
        {
            IAvatar? avatar = avatars.SingleOrDefault(a => a.Id == id);
            return avatar == null ? new OASISResult<IAvatar> { IsError = true, Message = "not found" } : new OASISResult<IAvatar>(avatar);
        }
    }

    private static readonly Guid From = Guid.NewGuid(), To = Guid.NewGuid();

    private static Core.Holons.Avatar WatchOnlyAvatar(Guid id, string address)
    {
        var wallets = new Dictionary<ProviderType, List<IProviderWallet>>();
        foreach (var providerType in new[] { ProviderType.EthereumOASIS, ProviderType.ArbitrumOASIS, ProviderType.AvalancheOASIS })
            wallets[providerType] = new List<IProviderWallet> { new ProviderWallet { Id = Guid.NewGuid(), AvatarId = id, ProviderType = providerType, WalletAddress = address } };
        return new Core.Holons.Avatar { Id = id, Username = "avatar-" + id.ToString("N"), Email = id.ToString("N") + "@example.invalid", IsActive = true, ProviderWallets = wallets };
    }

    private static WalletManager NewWalletManager()
    {
        var storage = new AvatarRecords(WatchOnlyAvatar(From, "0x00000000000000000000000000000000000000a1"), WatchOnlyAvatar(To, "0x00000000000000000000000000000000000000b2"));
        var dna = new DNA.OASISDNA();
        dna.OASIS.HyperDriveMode = DNA.HyperDriveModes.V2;
        dna.OASIS.StorageProviders = new() { LogSwitchingProviders = false };
        dna.OASIS.Security = new() { OASISProviderPrivateKeys = new() { Rijndael256EncryptionEnabled = true, Rijndael256Key = new string('k', 32) } };
        var providers = new ProviderManager(null, dna);
        providers.RegisterProvider(storage);
        Assert.IsFalse(providers.SetAndActivateCurrentStorageProvider(storage).IsError);
        var ctor = typeof(WalletManager).GetConstructors(BindingFlags.NonPublic | BindingFlags.Instance).Single(c => c.GetParameters().Length == 4);
        return (WalletManager)ctor.Invoke(new object?[] { storage, dna, providers, null });
    }

    // Arbitrum, Avalanche and the Web3Core base use the shared WalletManager.Instance; it and the request's caller (the
    // sender) are swapped for the test and restored.
    private static async Task<OASISResult<ITransactionResponse>> WithSharedWalletManager(Func<Task<OASISResult<ITransactionResponse>>> send)
    {
        FieldInfo instance = typeof(WalletManager).GetField("_instance", BindingFlags.NonPublic | BindingFlags.Static)!;
        object? previous = instance.GetValue(null);
        instance.SetValue(null, NewWalletManager());
        try { return await AsSender(send); }
        finally { instance.SetValue(null, previous); }
    }

    private static async Task<OASISResult<ITransactionResponse>> AsSender(Func<Task<OASISResult<ITransactionResponse>>> send)
    {
        Guid? previousCaller = OASISRequestContext.CurrentAvatarId;
        OASISRequestContext.CurrentAvatarId = From;
        try { return await send(); }
        finally { OASISRequestContext.CurrentAvatarId = previousCaller; }
    }

    private static void AssertRefusedForNoDefault(OASISResult<ITransactionResponse> result)
    {
        Assert.IsTrue(result.IsError, result.Message);
        StringAssert.Contains(result.Message, "has no default wallet");
    }

    [TestMethod]
    public async Task EthereumRefusesASendWhenAnAvatarHasNoDefaultWallet()
    {
        var provider = new EthereumOASIS.EthereumOASIS("http://127.0.0.1:1", Key, new BigInteger(1), Contract);
        typeof(EthereumOASIS.EthereumOASIS).GetField("_walletManager", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(provider, NewWalletManager());

        AssertRefusedForNoDefault(await AsSender(() => provider.SendTransactionByDefaultWalletAsync(From, To, 1m)));
    }

    [TestMethod]
    public async Task ArbitrumRefusesASendWhenAnAvatarHasNoDefaultWallet()
        => AssertRefusedForNoDefault(await WithSharedWalletManager(() =>
            new ArbitrumOASIS.ArbitrumOASIS("http://127.0.0.1:1", Key, new BigInteger(1), Contract).SendTransactionByDefaultWalletAsync(From, To, 1m)));

    [TestMethod]
    public async Task AvalancheLegacyRefusesASendWhenAnAvatarHasNoDefaultWallet()
        => AssertRefusedForNoDefault(await WithSharedWalletManager(() =>
            new AvalancheOASIS_Legacy("http://127.0.0.1:1", Key, new BigInteger(1), Contract).SendTransactionByDefaultWalletAsync(From, To, 1m)));

    [TestMethod]
    public async Task Web3CoreRefusesASendWhenAnAvatarHasNoDefaultWallet()
    {
        var provider = new AvalancheOASIS.AvalancheOASIS("http://127.0.0.1:1", Key, Contract);
        // The send checks for an activated client before the lookup; an uninitialised client passes that check and is
        // never used, because the lookup refuses first.
        FieldInfo client = typeof(Web3CoreOASISBaseProvider).GetField("_web3CoreOASIS", BindingFlags.NonPublic | BindingFlags.Instance)!;
        client.SetValue(provider, RuntimeHelpers.GetUninitializedObject(client.FieldType));

        AssertRefusedForNoDefault(await WithSharedWalletManager(() => provider.SendTransactionByDefaultWalletAsync(From, To, 1m)));
    }
}
