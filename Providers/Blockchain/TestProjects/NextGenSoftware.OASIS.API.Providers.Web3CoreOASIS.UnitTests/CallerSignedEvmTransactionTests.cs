using System.Collections.Concurrent;
using System.Numerics;
using System.Reflection;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nethereum.Hex.HexConvertors.Extensions;
using Nethereum.Signer;
using Nethereum.Web3.Accounts;
using NextGenSoftware.OASIS.API.Core;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Responses;
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Responses;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Managers.Bridge.DTOs;
using NextGenSoftware.OASIS.API.Core.Managers.Bridge.Enums;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.API.Core.Objects.NFT.Requests;
using NextGenSoftware.OASIS.API.Core.Objects.Wallet.Requests;
using NextGenSoftware.OASIS.API.Providers.AvalancheOASIS;
using NextGenSoftware.OASIS.Common;
using Rijndael256;

namespace NextGenSoftware.OASIS.API.Providers.Web3CoreOASIS.UnitTests;

// A chain transaction is signed only with the key of the avatar the request acts for, on the provider's own chain. Each
// test runs a provider against an in-test JSON-RPC endpoint (no node, no chain) that records every signed raw transaction,
// so the signer is recovered from what was actually submitted. Keys are generated per run and never printed.
[TestClass, DoNotParallelize]
public sealed class CallerSignedEvmTransactionTests
{
    private const string EncryptionKey = "kkkkkkkkkkkkkkkkkkkkkkkkkkkkkkkk";
    private static readonly BigInteger Chain = 31337;
    private static readonly string Contract = "0x" + new string('c', 40);
    private static readonly string HotKey = NewKey();
    private static readonly string HotAddress = new Account(HotKey, Chain).Address;

    private static string NewKey() => EthECKey.GenerateKey().GetPrivateKeyAsBytes().ToHexCompact().PadLeft(64, '0');
    private static string AddressOf(string key) => new Account(key, Chain).Address;

    private static readonly Guid From = Guid.NewGuid(), To = Guid.NewGuid(), Stranger = Guid.NewGuid();

    // The sender has a different key on every chain, so the recovered signer shows which chain's wallet was used.
    private static readonly Dictionary<ProviderType, string> SenderKeys = new()
    {
        [ProviderType.EthereumOASIS] = NewKey(), [ProviderType.ArbitrumOASIS] = NewKey(), [ProviderType.AvalancheOASIS] = NewKey()
    };
    private static readonly string RecipientAddress = "0x" + new string('b', 40);

    // Avatar records for the wallet manager. Loads by id (the load that returns an avatar's wallets) are counted, so a
    // test can show that no wallet of an avatar was read.
    private sealed class AvatarRecords(params IAvatar[] avatars) : EthereumOASIS.EthereumOASIS("http://127.0.0.1:1", HotKey, Chain, Contract)
    {
        private readonly ConcurrentDictionary<Guid, int> idLoads = new();
        internal int IdLoads(Guid id) => idLoads.TryGetValue(id, out var count) ? count : 0;

        public override Task<OASISResult<bool>> ActivateProviderAsync() => Task.FromResult(ActivateProvider());
        public override OASISResult<bool> ActivateProvider() { IsProviderActivated = true; return new OASISResult<bool>(true); }
        public override Task<OASISResult<IAvatar>> LoadAvatarAsync(Guid id, int version = 0) => Task.FromResult(LoadAvatar(id, version));
        public override OASISResult<IAvatar> LoadAvatar(Guid id, int version = 0)
        {
            idLoads.AddOrUpdate(id, 1, (_, count) => count + 1);
            return Found(avatars.SingleOrDefault(a => a.Id == id));
        }
        public override Task<OASISResult<IAvatar>> LoadAvatarByUsernameAsync(string avatarUsername, int version = 0) => Task.FromResult(LoadAvatarByUsername(avatarUsername, version));
        public override OASISResult<IAvatar> LoadAvatarByUsername(string avatarUsername, int version = 0) => Found(avatars.SingleOrDefault(a => a.Username == avatarUsername));
        public override Task<OASISResult<IAvatar>> LoadAvatarByEmailAsync(string avatarEmail, int version = 0) => Task.FromResult(LoadAvatarByEmail(avatarEmail, version));
        public override OASISResult<IAvatar> LoadAvatarByEmail(string avatarEmail, int version = 0) => Found(avatars.SingleOrDefault(a => a.Email == avatarEmail));
        private static OASISResult<IAvatar> Found(IAvatar? avatar)
            => avatar == null ? new OASISResult<IAvatar> { IsError = true, Message = "not found" } : new OASISResult<IAvatar>(avatar);
    }

    private static Avatar NewAvatar(Guid id, Func<ProviderType, (string address, string? key)> wallet)
    {
        var wallets = new Dictionary<ProviderType, List<IProviderWallet>>();
        foreach (var providerType in SenderKeys.Keys)
        {
            var (address, key) = wallet(providerType);
            wallets[providerType] = new List<IProviderWallet> { new ProviderWallet { Id = Guid.NewGuid(), WalletId = Guid.NewGuid(), AvatarId = id,
                ProviderType = providerType, WalletAddress = address, IsDefaultWallet = true,
                PrivateKey = key == null ? null : Rijndael.Encrypt(key, EncryptionKey, KeySize.Aes256) } };
        }
        return new Avatar { Id = id, Username = "avatar-" + id.ToString("N"), Email = id.ToString("N") + "@example.invalid", IsActive = true, ProviderWallets = wallets };
    }

    private static WalletManager NewWalletManager(Func<ProviderType, (string, string?)>? senderWallet = null) => NewWalletManager(out _, senderWallet);

    private static WalletManager NewWalletManager(out AvatarRecords storage, Func<ProviderType, (string, string?)>? senderWallet = null)
    {
        senderWallet ??= p => (AddressOf(SenderKeys[p]), SenderKeys[p]);
        storage = new AvatarRecords(NewAvatar(From, senderWallet), NewAvatar(To, _ => (RecipientAddress, null)), NewAvatar(Stranger, _ => ("0x" + new string('d', 40), NewKey())));
        var dna = new DNA.OASISDNA();
        dna.OASIS.HyperDriveMode = DNA.HyperDriveModes.V2;
        dna.OASIS.StorageProviders = new() { LogSwitchingProviders = false };
        dna.OASIS.Security = new() { OASISProviderPrivateKeys = new() { Rijndael256EncryptionEnabled = true, Rijndael256Key = EncryptionKey } };
        var providers = new ProviderManager(null, dna);
        providers.RegisterProvider(storage);
        Assert.IsFalse(providers.SetAndActivateCurrentStorageProvider(storage).IsError);
        var ctor = typeof(WalletManager).GetConstructors(BindingFlags.NonPublic | BindingFlags.Instance).Single(c => c.GetParameters().Length == 4);
        return (WalletManager)ctor.Invoke(new object?[] { storage, dna, providers, null });
    }

    // Arbitrum, Avalanche and the Web3Core base use the shared WalletManager.Instance; it and the signed-in caller are
    // swapped for the test and restored.
    private static async Task<T> AsCaller<T>(Guid caller, WalletManager manager, Func<Task<T>> act)
    {
        FieldInfo instance = typeof(WalletManager).GetField("_instance", BindingFlags.NonPublic | BindingFlags.Static)!;
        object? previous = instance.GetValue(null);
        Guid? previousCaller = OASISRequestContext.CurrentAvatarId;
        instance.SetValue(null, manager);
        OASISRequestContext.CurrentAvatarId = caller;
        try { return await act(); }
        finally { instance.SetValue(null, previous); OASISRequestContext.CurrentAvatarId = previousCaller; }
    }

    private static async Task<AvalancheOASIS.AvalancheOASIS> Web3Core(FakeEvmRpc rpc)
    {
        var provider = new AvalancheOASIS.AvalancheOASIS(rpc.Url, HotKey, Contract, Chain);
        var activation = await provider.ActivateProviderAsync();
        Assert.IsFalse(activation.IsError, activation.Message);
        return provider;
    }

    private static async Task<ArbitrumOASIS.ArbitrumOASIS> Arbitrum(FakeEvmRpc rpc)
    {
        var provider = new ArbitrumOASIS.ArbitrumOASIS(rpc.Url, HotKey, Chain, Contract);
        var activation = await provider.ActivateProviderAsync();
        Assert.IsFalse(activation.IsError, activation.Message);
        return provider;
    }

    private static async Task<AvalancheOASIS_Legacy> AvalancheLegacy(FakeEvmRpc rpc)
    {
        var provider = new AvalancheOASIS_Legacy(rpc.Url, HotKey, Chain, Contract);
        var activation = await provider.ActivateProviderAsync();
        Assert.IsFalse(activation.IsError, activation.Message);
        return provider;
    }

    private static void AssertSignedOnlyBy(FakeEvmRpc rpc, string key, OASISResult<ITransactionResponse> result)
    {
        Assert.IsFalse(result.IsError, result.Message);
        var sent = rpc.Submitted.ToArray();
        Assert.AreEqual(1, sent.Length, "exactly one transaction is submitted");
        Assert.AreEqual(AddressOf(key), sent[0].Sender, true, "the sender's own key on this chain signs the transaction");
        Assert.AreEqual(RecipientAddress, sent[0].To, true);
    }

    private static void AssertRefusedWithoutSubmission(FakeEvmRpc rpc, string errorCode, OASISResult<ITransactionResponse> result)
    {
        Assert.IsTrue(result.IsError, "the request is refused");
        Assert.AreEqual(errorCode, result.ErrorCode, result.Message);
        Assert.AreEqual(0, rpc.Count("eth_sendRawTransaction"), "nothing is submitted");
    }

    // ---------------------------------------------------------------- default-wallet sends sign with the sender's own key

    [TestMethod]
    public async Task ArbitrumDefaultWalletSendIsSignedByTheSendersArbitrumKey()
    {
        await using var rpc = new FakeEvmRpc(Chain) { StorageOwner = HotAddress };
        var provider = await Arbitrum(rpc);
        var result = await AsCaller(From, NewWalletManager(), () => provider.SendTransactionByDefaultWalletAsync(From, To, 1m));
        AssertSignedOnlyBy(rpc, SenderKeys[ProviderType.ArbitrumOASIS], result);
    }

    [TestMethod]
    public async Task AvalancheLegacyDefaultWalletSendIsSignedByTheSendersAvalancheKey()
    {
        await using var rpc = new FakeEvmRpc(Chain) { StorageOwner = HotAddress };
        var provider = await AvalancheLegacy(rpc);
        var result = await AsCaller(From, NewWalletManager(), () => provider.SendTransactionByDefaultWalletAsync(From, To, 1m));
        AssertSignedOnlyBy(rpc, SenderKeys[ProviderType.AvalancheOASIS], result);
    }

    [TestMethod]
    public async Task Web3CoreDefaultWalletSendIsSignedByTheSendersOwnChainKey()
    {
        await using var rpc = new FakeEvmRpc(Chain) { StorageOwner = HotAddress };
        var provider = await Web3Core(rpc);
        var result = await AsCaller(From, NewWalletManager(), () => provider.SendTransactionByDefaultWalletAsync(From, To, 1m));
        AssertSignedOnlyBy(rpc, SenderKeys[ProviderType.AvalancheOASIS], result);
    }

    [TestMethod]
    public async Task EthereumDefaultWalletSendIsSignedByTheSendersEthereumKey()
    {
        await using var rpc = new FakeEvmRpc(Chain) { StorageOwner = HotAddress };
        var provider = new EthereumOASIS.EthereumOASIS(rpc.Url, HotKey, Chain, Contract);
        var manager = NewWalletManager();
        typeof(EthereumOASIS.EthereumOASIS).GetField("_walletManager", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(provider, manager);
        var activation = await provider.ActivateProviderAsync();
        Assert.IsFalse(activation.IsError, activation.Message);
        var result = await AsCaller(From, manager, () => provider.SendTransactionByDefaultWalletAsync(From, To, 1m));
        AssertSignedOnlyBy(rpc, SenderKeys[ProviderType.EthereumOASIS], result);
    }

    [TestMethod]
    public async Task DefaultWalletSendForAnotherAvatarIsRefusedOnEveryChain()
    {
        await using var rpc = new FakeEvmRpc(Chain) { StorageOwner = HotAddress };
        var arbitrum = await Arbitrum(rpc);
        var legacy = await AvalancheLegacy(rpc);
        var web3 = await Web3Core(rpc);
        var ethereum = new EthereumOASIS.EthereumOASIS(rpc.Url, HotKey, Chain, Contract);
        var manager = NewWalletManager();
        typeof(EthereumOASIS.EthereumOASIS).GetField("_walletManager", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(ethereum, manager);
        Assert.IsFalse((await ethereum.ActivateProviderAsync()).IsError);

        foreach (var send in new Func<Task<OASISResult<ITransactionResponse>>>[]
                 {
                     () => arbitrum.SendTransactionByDefaultWalletAsync(From, To, 1m),
                     () => legacy.SendTransactionByDefaultWalletAsync(From, To, 1m),
                     () => web3.SendTransactionByDefaultWalletAsync(From, To, 1m),
                     () => ethereum.SendTransactionByDefaultWalletAsync(From, To, 1m)
                 })
            AssertRefusedWithoutSubmission(rpc, "OASIS_PRIVATE_KEY_ACCESS_DENIED", await AsCaller(Stranger, manager, send));
    }

    [TestMethod]
    public async Task AvalancheLegacySendsByIdAreSignedByTheSenderNotTheConfiguredAccount()
    {
        await using var rpc = new FakeEvmRpc(Chain) { StorageOwner = HotAddress };
        var provider = await AvalancheLegacy(rpc);
        var result = await AsCaller(From, NewWalletManager(), () => provider.SendTransactionByIdAsync(From, To, 1m));
        AssertSignedOnlyBy(rpc, SenderKeys[ProviderType.AvalancheOASIS], result);
    }

    [TestMethod]
    public async Task ArbitrumSendsByIdAreSignedByTheSenderNotTheConfiguredAccount()
    {
        await using var rpc = new FakeEvmRpc(Chain) { StorageOwner = HotAddress };
        var provider = await Arbitrum(rpc);
        // The sender's default wallet address is the configured account's address, linked by address only.
        var manager = NewWalletManager(p => p == ProviderType.ArbitrumOASIS ? (HotAddress, null) : (AddressOf(SenderKeys[p]), SenderKeys[p]));
        var result = await AsCaller(From, manager, () => provider.SendTransactionByIdAsync(From, To, 1m));
        // The wallet holds no key, so loading it decrypted fails before any signing; the configured key never stands in.
        Assert.IsTrue(result.IsError, "the request is refused");
        Assert.AreEqual(0, rpc.Count("eth_sendRawTransaction"), "nothing is submitted");
    }

    // ---------------------------------------------------------------- sends with no caller key never use the configured key

    [TestMethod]
    public async Task SendFromAnAddressWithNoKeyIsRefusedOnEveryChain()
    {
        await using var rpc = new FakeEvmRpc(Chain) { StorageOwner = HotAddress };
        var web3 = await Web3Core(rpc);
        var legacy = await AvalancheLegacy(rpc);
        var ethereum = new EthereumOASIS.EthereumOASIS(rpc.Url, HotKey, Chain, Contract);
        Assert.IsFalse((await ethereum.ActivateProviderAsync()).IsError);
        var arbitrum = await Arbitrum(rpc);
        // A send given only a from-address has no key for that address, so every chain refuses it before any submission.
        var sends = new Func<Task<OASISResult<ITransactionResponse>>>[]
        {
            () => web3.SendTransactionAsync(HotAddress, RecipientAddress, 1m, null!),
            () => legacy.SendTransactionAsync(HotAddress, RecipientAddress, 1m, null!),
            () => ethereum.SendTransactionAsync(HotAddress, RecipientAddress, 1m, null!),
            () => arbitrum.SendTransactionAsync(HotAddress, RecipientAddress, 1m, null!),
        };
        foreach (var send in sends)
            AssertRefusedWithoutSubmission(rpc, "OWNER_KEY_REQUIRED", await send());
    }

    [TestMethod]
    public async Task Web3CoreSendNftWithoutAnOwnerKeyFromTheConfiguredAddressSubmitsNothing()
    {
        await using var rpc = new FakeEvmRpc(Chain) { StorageOwner = HotAddress };
        var provider = await Web3Core(rpc);
        var before = rpc.Methods.Count;
        var result = await provider.SendNFTAsync(new SendWeb3NFTRequest
        {
            FromWalletAddress = HotAddress, ToWalletAddress = RecipientAddress, TokenAddress = Contract, TokenId = "1", Amount = 1, OwnerPrivateKey = null!
        });
        Assert.IsTrue(result.IsError);
        Assert.AreEqual("OWNER_KEY_REQUIRED", result.ErrorCode, result.Message);
        Assert.AreEqual(before, rpc.Methods.Count, "the refusal comes before any RPC");
        Assert.AreEqual(0, rpc.Count("eth_sendRawTransaction"));
    }

    [TestMethod]
    public async Task Web3CoreNftLockAndUnlockFailExplicitlyWithoutRpc()
    {
        await using var rpc = new FakeEvmRpc(Chain) { StorageOwner = HotAddress };
        var provider = await Web3Core(rpc);
        var before = rpc.Methods.Count;
        var locked = await provider.LockNFTAsync(new LockWeb3NFTRequest { NFTTokenAddress = Contract, Web3NFTId = Guid.NewGuid(), LockedByAvatarId = From });
        var unlocked = await provider.UnlockNFTAsync(new UnlockWeb3NFTRequest { NFTTokenAddress = Contract, Web3NFTId = Guid.NewGuid(), UnlockedByAvatarId = From });
        Assert.AreEqual("OASIS_ESCROW_CAPABILITY_REQUIRED", locked.ErrorCode, locked.Message);
        Assert.AreEqual("OASIS_ESCROW_CAPABILITY_REQUIRED", unlocked.ErrorCode, unlocked.Message);
        Assert.IsTrue(locked.IsError && unlocked.IsError);
        Assert.AreEqual(before, rpc.Methods.Count);
    }

    [TestMethod]
    public async Task Web3CoreEscrowReleaseWithoutTheCallersKeysIsRefusedBeforeRpc()
    {
        await using var rpc = new FakeEvmRpc(Chain) { StorageOwner = HotAddress };
        var provider = await Web3Core(rpc);
        provider.TokenEscrowContractAddress = "0x" + new string('e', 40);
        var before = rpc.Methods.Count;
        // No SigningPrivateKeys: the provider must not look keys up from UnlockedByAvatarId itself.
        var result = await AsCaller(From, NewWalletManager(), () => provider.UnlockTokenAsync(new UnlockWeb3TokenRequest
        {
            LockId = Guid.NewGuid(), UnlockedByAvatarId = From, TokenAddress = "0x" + new string('5', 40), EscrowContractAddress = provider.TokenEscrowContractAddress
        }));
        Assert.IsTrue(result.IsError);
        Assert.AreEqual("OWNER_KEY_REQUIRED", result.ErrorCode, result.Message);
        Assert.AreEqual(before, rpc.Methods.Count);
    }

    // ---------------------------------------------------------------- legacy Arbitrum burns and NFT sends

    private static readonly string BurnSelector = FakeEvmRpc.Selector("burn(uint256)");
    private static readonly string DecimalsSelector = FakeEvmRpc.Selector("decimals()");
    private static readonly string BalanceOfSelector = FakeEvmRpc.Selector("balanceOf(address)");
    private static readonly string OwnerOfSelector = FakeEvmRpc.Selector("ownerOf(uint256)");
    private static readonly string SendNftSelector = FakeEvmRpc.Selector("sendNFT(address,address,uint256,string,string,uint256,string)");

    [TestMethod]
    public async Task ArbitrumBurnsExactlyTheRequestedAmountWithTheOwnersKey()
    {
        await using var rpc = new FakeEvmRpc(Chain) { StorageOwner = HotAddress };
        var provider = await Arbitrum(rpc);
        var owner = NewKey();
        rpc.Call = (_, data) => data.StartsWith("0x" + DecimalsSelector) ? FakeEvmRpc.Word(18) : data.StartsWith("0x" + BalanceOfSelector) ? FakeEvmRpc.Word(BigInteger.Parse("9000000000000000000")) : null;
        var result = await provider.BurnTokenAsync(new BurnWeb3TokenRequest { OwnerPublicKey = "", OwnerSeedPhrase = "", TokenAddress = "0x" + new string('5', 40), Amount = 1.5m, OwnerPrivateKey = owner, FromWalletAddress = AddressOf(owner) });
        Assert.IsFalse(result.IsError, result.Message);
        var sent = rpc.Submitted.Single();
        Assert.AreEqual(AddressOf(owner), sent.Sender, true);
        Assert.AreEqual("0x" + BurnSelector + FakeEvmRpc.Word(BigInteger.Parse("1500000000000000000"))[2..], sent.Data, true, "burns 1.5 tokens, not the balance");
    }

    [DataTestMethod]
    [DataRow("zero")] [DataRow("negative")] [DataRow("other-sender")] [DataRow("no-key")]
    public async Task ArbitrumBurnRefusesAnInvalidRequestBeforeRpc(string mode)
    {
        await using var rpc = new FakeEvmRpc(Chain) { StorageOwner = HotAddress };
        var provider = await Arbitrum(rpc);
        var owner = NewKey();
        var before = rpc.Methods.Count;
        var result = await provider.BurnTokenAsync(new BurnWeb3TokenRequest
        {
            OwnerPublicKey = "", OwnerSeedPhrase = "", TokenAddress = "0x" + new string('5', 40), Amount = mode == "zero" ? 0 : mode == "negative" ? -1 : 1,
            OwnerPrivateKey = mode == "no-key" ? null! : owner, FromWalletAddress = mode == "other-sender" ? HotAddress : AddressOf(owner)
        });
        Assert.IsTrue(result.IsError, result.Message);
        Assert.AreEqual(before, rpc.Methods.Count);
    }

    [TestMethod]
    public async Task ArbitrumNftSendIsSignedByTheOwnerWithNoValue()
    {
        await using var rpc = new FakeEvmRpc(Chain) { StorageOwner = HotAddress };
        var provider = await Arbitrum(rpc);
        var owner = NewKey();
        rpc.Call = (_, data) => data.StartsWith("0x" + OwnerOfSelector) ? FakeEvmRpc.Word(AddressOf(owner)) : null;
        var result = await provider.SendNFTAsync(new SendWeb3NFTRequest
        {
            FromWalletAddress = AddressOf(owner), ToWalletAddress = RecipientAddress, TokenId = "7", Amount = 1, OwnerPrivateKey = owner, MemoText = ""
        });
        Assert.IsFalse(result.IsError, result.Message);
        var sent = rpc.Submitted.Single();
        Assert.AreEqual(AddressOf(owner), sent.Sender, true);
        Assert.AreEqual(BigInteger.Zero, sent.Value, "an NFT send carries no native value");
        StringAssert.StartsWith(sent.Data, "0x" + SendNftSelector);
    }

    [DataTestMethod]
    [DataRow("not-owner")] [DataRow("no-key")] [DataRow("other-sender")]
    public async Task ArbitrumNftSendIsRefusedUnlessTheOwnersKeySigns(string mode)
    {
        await using var rpc = new FakeEvmRpc(Chain) { StorageOwner = HotAddress };
        var provider = await Arbitrum(rpc);
        var owner = NewKey();
        rpc.Call = (_, data) => data.StartsWith("0x" + OwnerOfSelector) ? FakeEvmRpc.Word(mode == "not-owner" ? RecipientAddress : AddressOf(owner)) : null;
        var result = await provider.SendNFTAsync(new SendWeb3NFTRequest
        {
            FromWalletAddress = mode == "other-sender" ? HotAddress : AddressOf(owner), ToWalletAddress = RecipientAddress, TokenId = "7", Amount = 1,
            OwnerPrivateKey = mode == "no-key" ? null! : owner, MemoText = ""
        });
        Assert.IsTrue(result.IsError, result.Message);
        if (mode == "no-key") Assert.AreEqual("OWNER_KEY_REQUIRED", result.ErrorCode);
        Assert.AreEqual(0, rpc.Count("eth_sendRawTransaction"));
    }

    [TestMethod]
    public async Task ArbitrumNftBurnIsSignedByTheOwnerNotTheConfiguredAccount()
    {
        await using var rpc = new FakeEvmRpc(Chain) { StorageOwner = HotAddress };
        var provider = await Arbitrum(rpc);
        var owner = NewKey();
        rpc.Call = (_, data) => data.StartsWith("0x" + OwnerOfSelector) ? FakeEvmRpc.Word(AddressOf(owner)) : null;
        var result = await provider.BurnNFTAsync(new BurnWeb3NFTRequest { OwnerPublicKey = "", OwnerSeedPhrase = "", TokenId = "7", NFTTokenAddress = Contract, OwnerPrivateKey = owner });
        Assert.IsFalse(result.IsError, result.Message);
        var sent = rpc.Submitted.Single();
        Assert.AreEqual(AddressOf(owner), sent.Sender, true);
        Assert.AreEqual(BigInteger.Zero, sent.Value);
        Assert.AreEqual("0x" + BurnSelector + FakeEvmRpc.Word(7)[2..], sent.Data, true);
    }

    [DataTestMethod]
    [DataRow("not-owner")] [DataRow("no-key")]
    public async Task ArbitrumNftBurnIsRefusedUnlessTheOwnersKeySigns(string mode)
    {
        await using var rpc = new FakeEvmRpc(Chain) { StorageOwner = HotAddress };
        var provider = await Arbitrum(rpc);
        var owner = NewKey();
        rpc.Call = (_, data) => data.StartsWith("0x" + OwnerOfSelector) ? FakeEvmRpc.Word(mode == "not-owner" ? HotAddress : AddressOf(owner)) : null;
        var result = await provider.BurnNFTAsync(new BurnWeb3NFTRequest { OwnerPublicKey = "", OwnerSeedPhrase = "", TokenId = "7", NFTTokenAddress = Contract, OwnerPrivateKey = mode == "no-key" ? null! : owner });
        Assert.IsTrue(result.IsError, result.Message);
        if (mode == "no-key") Assert.AreEqual("OWNER_KEY_REQUIRED", result.ErrorCode);
        Assert.AreEqual(0, rpc.Count("eth_sendRawTransaction"));
    }

    // ---------------------------------------------------------------- storage writes are sent and paid by the provider

    private static string Utf8Hex(string text) => Convert.ToHexString(Encoding.UTF8.GetBytes(text)).ToLowerInvariant();

    [TestMethod]
    public async Task ArbitrumAndAvalancheStorageWritesAreSentByTheConfiguredAccountWithTheAvatarInTheData()
    {
        await using var rpc = new FakeEvmRpc(Chain) { StorageOwner = HotAddress };
        var arbitrum = await Arbitrum(rpc);
        var legacy = await AvalancheLegacy(rpc);
        // The saving avatar's default wallet is its own key, not the configured account: the write must not depend on it.
        var manager = NewWalletManager(out var records);
        var holons = new List<Guid>();
        var avatars = new List<Guid>();
        foreach (var save in new Func<Task<bool>>[]
                 {
                     async () => { var h = new Holon { Id = Guid.NewGuid(), Name = "saved", CreatedByAvatarId = From }; holons.Add(h.Id); return !(await arbitrum.SaveHolonAsync(h)).IsError; },
                     async () => { var h = new Holon { Id = Guid.NewGuid(), Name = "saved", CreatedByAvatarId = From }; holons.Add(h.Id); return !(await legacy.SaveHolonAsync(h)).IsError; },
                     async () => { var a = new Avatar { Id = Guid.NewGuid(), Username = "saved-avatar" }; avatars.Add(a.Id); return !(await arbitrum.SaveAvatarAsync(a)).IsError; },
                     async () => { var a = new Avatar { Id = Guid.NewGuid(), Username = "saved-avatar" }; avatars.Add(a.Id); return !(await legacy.SaveAvatarAsync(a)).IsError; }
                 })
            Assert.IsTrue(await AsCaller(From, manager, save), "the storage write succeeds");

        var sent = rpc.Submitted.ToArray();
        Assert.AreEqual(4, sent.Length);
        foreach (var transaction in sent)
        {
            Assert.AreEqual(HotAddress, transaction.Sender, true, "the configured account sends and pays for the write");
            Assert.AreEqual(Chain, transaction.ChainId);
        }
        for (var i = 0; i < 2; i++)
        {
            StringAssert.Contains(sent[i].Data.ToLowerInvariant(), Utf8Hex(holons[i].ToString()), "the holon is in the data");
            StringAssert.Contains(sent[i].Data.ToLowerInvariant(), Utf8Hex(From.ToString()), "the saving avatar is named in the data");
            StringAssert.Contains(sent[i + 2].Data.ToLowerInvariant(), Utf8Hex(avatars[i].ToString()), "the avatar is in the data");
        }
        Assert.AreEqual(0, records.IdLoads(From), "no avatar wallet is read for a storage write");
    }

    [TestMethod]
    public async Task ArbitrumAndAvalancheStorageWritesThatRevertAreErrors()
    {
        await using var rpc = new FakeEvmRpc(Chain) { StorageOwner = HotAddress, ReceiptSucceeds = false };
        var arbitrum = await Arbitrum(rpc);
        var legacy = await AvalancheLegacy(rpc);
        foreach (var save in new Func<IHolon, Task<OASISResult<IHolon>>>[] { h => arbitrum.SaveHolonAsync(h), h => legacy.SaveHolonAsync(h) })
        {
            var result = await save(new Holon { Id = Guid.NewGuid(), Name = "reverted", CreatedByAvatarId = From });
            Assert.IsTrue(result.IsError, "a reverted write is not a save");
            Assert.IsFalse(result.IsSaved);
            Assert.AreEqual("NATIVE_TRANSACTION_REVERTED", result.ErrorCode, result.Message);
        }
    }

    [DataTestMethod]
    [DataRow(true)] [DataRow(false)]
    public async Task ArbitrumAndAvalancheAvatarDeletesCallTheContractAndAReversionIsAnError(bool receiptSucceeds)
    {
        await using var rpc = new FakeEvmRpc(Chain) { StorageOwner = HotAddress, ReceiptSucceeds = receiptSucceeds };
        var arbitrum = await Arbitrum(rpc);
        var legacy = await AvalancheLegacy(rpc);
        var deleteAvatar = "0x" + FakeEvmRpc.Selector("DeleteAvatar(uint256)");
        foreach (var delete in new Func<Guid, Task<OASISResult<bool>>>[] { id => arbitrum.DeleteAvatarAsync(id), id => legacy.DeleteAvatarAsync(id) })
        {
            var id = Guid.NewGuid();
            var before = rpc.Submitted.Count;
            var result = await delete(id);
            var sent = rpc.Submitted.Skip(before).Single();
            Assert.AreEqual(HotAddress, sent.Sender, true, "the configured account sends and pays for the delete");
            Assert.AreEqual(Chain, sent.ChainId);
            Assert.AreEqual(deleteAvatar + FakeEvmRpc.Word(new BigInteger(global::NextGenSoftware.OASIS.API.Core.Utilities.HashUtility.GetNumericHash(id.ToString())))[2..], sent.Data, true,
                "the contract's DeleteAvatar(uint256) is called with the avatar's entity id");
            if (receiptSucceeds)
            {
                Assert.IsFalse(result.IsError, result.Message);
                Assert.IsTrue(result.Result);
            }
            else
            {
                Assert.IsTrue(result.IsError, "a reverted delete is not a delete");
                Assert.IsFalse(result.Result);
                Assert.AreEqual("NATIVE_TRANSACTION_REVERTED", result.ErrorCode, result.Message);
            }
        }
    }

    // ---------------------------------------------------------------- token sends are signed by the sending wallet's key

    private static readonly string Token = "0x" + new string('5', 40);
    private static readonly string TransferSelector = FakeEvmRpc.Selector("transfer(address,uint256)");

    private static async Task<Func<SendWeb3TokenRequest, Task<OASISResult<ITransactionResponse>>>> TokenSender(string chain, FakeEvmRpc rpc)
    {
        if (chain == "arbitrum") { var provider = await Arbitrum(rpc); return r => provider.SendTokenAsync(r); }
        var legacy = await AvalancheLegacy(rpc);
        return r => legacy.SendTokenAsync(r);
    }

    [DataTestMethod]
    [DataRow("arbitrum")] [DataRow("avalanche")]
    public async Task TokenSendIsSignedForThisChainByTheSendingWalletsKey(string chain)
    {
        await using var rpc = new FakeEvmRpc(Chain) { StorageOwner = HotAddress };
        var send = await TokenSender(chain, rpc);
        var owner = NewKey();
        rpc.Call = (_, data) => data.StartsWith("0x" + DecimalsSelector) ? FakeEvmRpc.Word(18) : null;
        var result = await send(new SendWeb3TokenRequest { FromWalletAddress = AddressOf(owner), OwnerPrivateKey = owner, FromTokenAddress = Token, ToWalletAddress = RecipientAddress, Amount = 2.5m });
        Assert.IsFalse(result.IsError, result.Message);
        var sent = rpc.Submitted.Single();
        Assert.AreEqual(AddressOf(owner), sent.Sender, true, "the sending wallet's key signs");
        Assert.AreEqual(Chain, sent.ChainId, "the signature is bound to this chain");
        Assert.AreEqual(Token, sent.To, true);
        Assert.AreEqual(BigInteger.Zero, sent.Value);
        Assert.AreEqual("0x" + TransferSelector + FakeEvmRpc.Word(RecipientAddress)[2..] + FakeEvmRpc.Word(BigInteger.Parse("2500000000000000000"))[2..], sent.Data, true);
    }

    [DataTestMethod]
    [DataRow("arbitrum")] [DataRow("avalanche")]
    public async Task TokenSendWithAKeyForAnotherWalletIsRefusedBeforeRpc(string chain)
    {
        await using var rpc = new FakeEvmRpc(Chain) { StorageOwner = HotAddress };
        var send = await TokenSender(chain, rpc);
        var before = rpc.Methods.Count;
        var result = await send(new SendWeb3TokenRequest { FromWalletAddress = HotAddress, OwnerPrivateKey = NewKey(), FromTokenAddress = Token, ToWalletAddress = RecipientAddress, Amount = 1m });
        Assert.IsTrue(result.IsError, "a key that is not the sending wallet's is refused");
        Assert.AreEqual(before, rpc.Methods.Count, "the refusal comes before any RPC");
        Assert.AreEqual(0, rpc.Count("eth_sendRawTransaction"));
    }

    // ---------------------------------------------------------------- legacy NFT mints and NFT bridge steps refuse

    [TestMethod]
    public async Task LegacyNftMintsAreRefusedBeforeAnyRpc()
    {
        await using var rpc = new FakeEvmRpc(Chain) { StorageOwner = HotAddress };
        var arbitrum = await Arbitrum(rpc);
        var legacy = await AvalancheLegacy(rpc);
        var before = rpc.Methods.Count;
        foreach (var mint in new Func<MintWeb3NFTRequest, Task<OASISResult<IWeb3NFTTransactionResponse>>>[] { r => arbitrum.MintNFTAsync(r), r => legacy.MintNFTAsync(r) })
        {
            var result = await mint(new MintWeb3NFTRequest { MintedByAvatarId = From, JSONMetaDataURL = "ipfs://metadata", SendToAddressAfterMinting = RecipientAddress });
            Assert.IsTrue(result.IsError, "a mint the minter cannot sign is refused");
            Assert.AreEqual("OASIS_MINTER_SIGNED_MINT_UNSUPPORTED", result.ErrorCode, result.Message);
        }
        Assert.AreEqual(before, rpc.Methods.Count, "nothing is read or submitted");
    }

    [TestMethod]
    public async Task NftBridgeStepsWithoutAReviewedEscrowAreRefusedBeforeAnyRpc()
    {
        await using var rpc = new FakeEvmRpc(Chain) { StorageOwner = HotAddress };
        var arbitrum = await Arbitrum(rpc);
        var legacy = await AvalancheLegacy(rpc);
        var web3 = await Web3Core(rpc);
        var ethereum = new EthereumOASIS.EthereumOASIS(rpc.Url, HotKey, Chain, Contract);
        Assert.IsFalse((await ethereum.ActivateProviderAsync()).IsError);
        var owner = NewKey();
        var before = rpc.Methods.Count;
        foreach (var step in new Func<Task<OASISResult<BridgeTransactionResponse>>>[]
                 {
                     () => arbitrum.WithdrawNFTAsync(Contract, "7", AddressOf(owner), owner),
                     () => arbitrum.DepositNFTAsync(Contract, "7", RecipientAddress, "0x" + new string('a', 64)),
                     () => legacy.WithdrawNFTAsync(Contract, "7", AddressOf(owner), owner),
                     () => legacy.DepositNFTAsync(Contract, "7", RecipientAddress, "0x" + new string('a', 64)),
                     () => web3.WithdrawNFTAsync(Contract, "7", AddressOf(owner), owner),
                     () => ethereum.WithdrawNFTAsync(Contract, "7", AddressOf(owner), owner),
                     () => ethereum.DepositNFTAsync(Contract, "7", RecipientAddress, "0x" + new string('a', 64))
                 })
        {
            var result = await step();
            Assert.IsTrue(result.IsError, "the bridge step is refused");
            Assert.AreEqual("OASIS_ESCROW_CAPABILITY_REQUIRED", result.ErrorCode, result.Message);
            Assert.IsNotNull(result.Result);
            Assert.IsFalse(result.Result.IsSuccessful);
            Assert.AreEqual(BridgeTransactionStatus.Canceled, result.Result.Status);
        }
        Assert.AreEqual(before, rpc.Methods.Count, "nothing is read or submitted");
    }

    [TestMethod]
    public async Task Web3CoreEscrowReleaseWithABlankKeyIsAnErrorResultBeforeRpc()
    {
        await using var rpc = new FakeEvmRpc(Chain) { StorageOwner = HotAddress };
        var provider = await Web3Core(rpc);
        provider.TokenEscrowContractAddress = "0x" + new string('e', 40);
        var before = rpc.Methods.Count;
        var result = await provider.UnlockTokenAsync(new UnlockWeb3TokenRequest
        {
            LockId = Guid.NewGuid(), UnlockedByAvatarId = From, TokenAddress = Token, EscrowContractAddress = provider.TokenEscrowContractAddress,
            SigningPrivateKeys = new[] { NewKey(), " " }
        });
        Assert.IsTrue(result.IsError);
        Assert.AreEqual("OWNER_KEY_REQUIRED", result.ErrorCode, result.Message);
        Assert.IsNull(result.Exception, "a blank key is a refusal, not a thrown fault");
        Assert.AreEqual(before, rpc.Methods.Count);
    }

    // ---------------------------------------------------------------- sends by id, username or email check the caller first

    private sealed record Chains(ArbitrumOASIS.ArbitrumOASIS Arbitrum, AvalancheOASIS_Legacy Legacy, AvalancheOASIS.AvalancheOASIS Web3, EthereumOASIS.EthereumOASIS Ethereum);

    private static async Task<Chains> AllChains(FakeEvmRpc rpc, WalletManager manager)
    {
        var ethereum = new EthereumOASIS.EthereumOASIS(rpc.Url, HotKey, Chain, Contract);
        typeof(EthereumOASIS.EthereumOASIS).GetField("_walletManager", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(ethereum, manager);
        Assert.IsFalse((await ethereum.ActivateProviderAsync()).IsError);
        return new Chains(await Arbitrum(rpc), await AvalancheLegacy(rpc), await Web3Core(rpc), ethereum);
    }

    private static string UsernameOf(Guid id) => "avatar-" + id.ToString("N");
    private static string EmailOf(Guid id) => id.ToString("N") + "@example.invalid";

    [TestMethod]
    public async Task SendsForAnotherAvatarAreRefusedBeforeAnyWalletIsRead()
    {
        await using var rpc = new FakeEvmRpc(Chain) { StorageOwner = HotAddress };
        var manager = NewWalletManager(out var records);
        var c = await AllChains(rpc, manager);
        string fromName = UsernameOf(From), toName = UsernameOf(To), fromEmail = EmailOf(From), toEmail = EmailOf(To);
        var sends = new (string Name, Func<Task<OASISResult<ITransactionResponse>>> Send)[]
        {
            ("arbitrum by id", () => c.Arbitrum.SendTransactionByIdAsync(From, To, 1m)),
            ("arbitrum by username", () => c.Arbitrum.SendTransactionByUsernameAsync(fromName, toName, 1m)),
            ("arbitrum by email", () => c.Arbitrum.SendTransactionByEmailAsync(fromEmail, toEmail, 1m)),
            ("avalanche by id", () => c.Legacy.SendTransactionByIdAsync(From, To, 1m)),
            ("avalanche by username", () => c.Legacy.SendTransactionByUsernameAsync(fromName, toName, 1m)),
            ("avalanche by email", () => c.Legacy.SendTransactionByEmailAsync(fromEmail, toEmail, 1m)),
            ("web3core by id", () => c.Web3.SendTransactionByIdAsync(From, To, 1m)),
            ("web3core by username", () => c.Web3.SendTransactionByUsernameAsync(fromName, toName, 1m)),
            ("web3core by email", () => c.Web3.SendTransactionByEmailAsync(fromEmail, toEmail, 1m)),
            ("web3core token by id", () => c.Web3.SendTransactionByIdAsync(From, To, 1m, Token)),
            ("web3core token by username", () => c.Web3.SendTransactionByUsernameAsync(fromName, toName, 1m, Token)),
            ("web3core token by email", () => c.Web3.SendTransactionByEmailAsync(fromEmail, toEmail, 1m, Token)),
            ("ethereum by id", () => c.Ethereum.SendTransactionByIdAsync(From, To, 1m)),
            ("ethereum by username", () => c.Ethereum.SendTransactionByUsernameAsync(fromName, toName, 1m)),
            ("ethereum by email", () => c.Ethereum.SendTransactionByEmailAsync(fromEmail, toEmail, 1m)),
            ("ethereum token by id", () => c.Ethereum.SendTransactionByIdAsync(From, To, 1m, Token)),
            ("ethereum token by username", () => c.Ethereum.SendTransactionByUsernameAsync(fromName, toName, 1m, Token)),
            ("ethereum token by email", () => c.Ethereum.SendTransactionByEmailAsync(fromEmail, toEmail, 1m, Token)),
        };
        foreach (var (name, send) in sends)
        {
            var result = await AsCaller(Stranger, manager, send);
            Assert.IsTrue(result.IsError, name + ": the request is refused");
            Assert.AreEqual("OASIS_PRIVATE_KEY_ACCESS_DENIED", result.ErrorCode, name + ": " + result.Message);
        }
        Assert.AreEqual(0, rpc.Count("eth_sendRawTransaction"), "nothing is submitted");
        Assert.AreEqual(0, records.IdLoads(From), "the sender's wallets are never loaded, so nothing is decrypted");
    }

    [DataTestMethod]
    [DataRow("arbitrum", "username")] [DataRow("arbitrum", "email")]
    [DataRow("avalanche", "username")] [DataRow("avalanche", "email")]
    [DataRow("web3core", "username")] [DataRow("web3core", "email")]
    [DataRow("ethereum", "username")] [DataRow("ethereum", "email")]
    public async Task OwnSendsByUsernameOrEmailAreSignedByTheCallersKeyToTheReceiversWallet(string chain, string by)
    {
        await using var rpc = new FakeEvmRpc(Chain) { StorageOwner = HotAddress };
        var manager = NewWalletManager();
        var c = await AllChains(rpc, manager);
        bool byName = by == "username";
        string from = byName ? UsernameOf(From) : EmailOf(From), to = byName ? UsernameOf(To) : EmailOf(To);
        Func<Task<OASISResult<ITransactionResponse>>> send = chain switch
        {
            "arbitrum" => () => byName ? c.Arbitrum.SendTransactionByUsernameAsync(from, to, 1m) : c.Arbitrum.SendTransactionByEmailAsync(from, to, 1m),
            "avalanche" => () => byName ? c.Legacy.SendTransactionByUsernameAsync(from, to, 1m) : c.Legacy.SendTransactionByEmailAsync(from, to, 1m),
            "web3core" => () => byName ? c.Web3.SendTransactionByUsernameAsync(from, to, 1m) : c.Web3.SendTransactionByEmailAsync(from, to, 1m),
            _ => () => byName ? c.Ethereum.SendTransactionByUsernameAsync(from, to, 1m) : c.Ethereum.SendTransactionByEmailAsync(from, to, 1m)
        };
        var key = chain switch
        {
            "arbitrum" => SenderKeys[ProviderType.ArbitrumOASIS],
            "ethereum" => SenderKeys[ProviderType.EthereumOASIS],
            _ => SenderKeys[ProviderType.AvalancheOASIS]
        };
        AssertSignedOnlyBy(rpc, key, await AsCaller(From, manager, send));
    }
}
