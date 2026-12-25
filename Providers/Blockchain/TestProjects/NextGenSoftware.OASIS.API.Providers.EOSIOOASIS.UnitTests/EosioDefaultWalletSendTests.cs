using System.Reflection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.EOSIOOASIS.UnitTests;

// A send "by default wallet" looks up the default wallet of both avatars. The lookup succeeds with no wallet (a warning)
// when an avatar has no default, for example when its only wallet was linked by account name. The send must return that
// as an OASISResult error and never read the missing wallet. Nothing reaches a chain: the lookup fails first.
[TestClass]
public sealed class EosioDefaultWalletSendTests
{
    private const string Host = "http://127.0.0.1:1", ChainId = "aca376f206b8fc25a6ed44dbdc66547c36c6c33e3a119ffbeaef943642f0e906";
    private const string AccountKey = "5KQwrPbwdL6PhXujxW37FSSQZ1JiwsST4cqQzDeyXtP79zkvFD3";

    // Avatar records for the wallet manager. Each avatar has only a watch-only wallet, so it has no default wallet.
    private sealed class AvatarRecords(params IAvatar[] avatars) : EOSIOOASIS(Host, "oasis", ChainId, AccountKey)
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

    private static Core.Holons.Avatar WatchOnlyAvatar(Guid id, string account) => new()
    {
        Id = id, Username = "avatar-" + id.ToString("N"), Email = id.ToString("N") + "@example.invalid", IsActive = true,
        ProviderWallets = new() { [ProviderType.EOSIOOASIS] = new List<IProviderWallet> { new ProviderWallet { Id = Guid.NewGuid(), AvatarId = id, ProviderType = ProviderType.EOSIOOASIS, WalletAddress = account } } }
    };

    [TestMethod]
    public async Task ASendIsRefusedWithAnOASISResultErrorWhenAnAvatarHasNoDefaultWallet()
    {
        Guid from = Guid.NewGuid(), to = Guid.NewGuid();
        var storage = new AvatarRecords(WatchOnlyAvatar(from, "fromaccount1"), WatchOnlyAvatar(to, "toaccount111"));
        var dna = new DNA.OASISDNA();
        dna.OASIS.HyperDriveMode = DNA.HyperDriveModes.V2;
        dna.OASIS.StorageProviders = new() { LogSwitchingProviders = false };
        dna.OASIS.Security = new() { OASISProviderPrivateKeys = new() { Rijndael256EncryptionEnabled = true, Rijndael256Key = new string('k', 32) } };
        var providers = new ProviderManager(null, dna);
        providers.RegisterProvider(storage);
        Assert.IsFalse(providers.SetAndActivateCurrentStorageProvider(storage).IsError);
        var ctor = typeof(WalletManager).GetConstructors(BindingFlags.NonPublic | BindingFlags.Instance).Single(c => c.GetParameters().Length == 4);
        var manager = (WalletManager)ctor.Invoke(new object?[] { storage, dna, providers, null });

        var provider = new EOSIOOASIS(Host, "oasis", ChainId, AccountKey);
        typeof(EOSIOOASIS).GetField("_walletManager", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(provider, manager);

        var result = await provider.SendTransactionByDefaultWalletAsync(from, to, 1m);

        Assert.IsTrue(result.IsError, result.Message);
        StringAssert.Contains(result.Message, "has no default wallet");
    }
}
