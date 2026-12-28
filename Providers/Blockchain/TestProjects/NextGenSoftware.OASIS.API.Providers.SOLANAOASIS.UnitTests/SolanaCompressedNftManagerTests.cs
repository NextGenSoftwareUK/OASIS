using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using NextGenSoftware.OASIS.API.Core;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Requests;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Responses;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Objects.NFT;
using NextGenSoftware.OASIS.API.Core.Objects.NFT.Requests;
using NextGenSoftware.OASIS.API.Core.Objects.Wallets.Response;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.ONODE.Core.Managers;
using NextGenSoftware.OASIS.API.Providers.SOLANAOASIS.Infrastructure.Compression;
using NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;
using Solnet.Wallet;

namespace NextGenSoftware.OASIS.API.Providers.SOLANAOASIS.UnitTests;

/// <summary>
/// Retries through the real NFTManager, HolonManager and SQLite storage with the real compressed mint service, over a
/// chain that accepts a transaction and then loses the reply.
/// </summary>
public partial class SolanaCompressedNftTests
{
    [TestMethod, DoNotParallelize]
    public async Task ARetryWithTheSameKeyAfterALostReplyLeavesExactlyOneNft()
    {
        using var world = await ManagerWorld.CreateAsync();

        world.Rpc.LoseReplies = true;                       // the chain accepted it, the caller never heard
        var first = await world.MintAsync("order-1");
        Assert.IsTrue(first.IsError, first.Message);
        Assert.AreEqual(1, world.Minted);

        world.Rpc.LoseReplies = false;
        var retry = await world.MintAsync("order-1");       // a new request, as a client would send it
        Assert.IsFalse(retry.IsError, retry.Message);
        Assert.AreEqual(1, world.Minted, "the retry must not mint");

        var again = await world.MintAsync("order-1");       // after success
        Assert.IsFalse(again.IsError, again.Message);
        Assert.AreEqual(1, world.Minted, "a caller's key answers with the same NFT");
    }

    [TestMethod, DoNotParallelize]
    public async Task IdenticalRequestsWithoutAKeyAreSeparateOrders()
    {
        using var world = await ManagerWorld.CreateAsync();

        world.Rpc.LoseReplies = true;                       // even while the first is still unconfirmed
        await world.MintAsync(null);
        world.Rpc.LoseReplies = false;
        var second = await world.MintAsync(null);

        Assert.IsFalse(second.IsError, second.Message);
        Assert.AreEqual(2, world.Minted, "a second order must not be dropped");
    }

    [TestMethod, DoNotParallelize]
    public async Task ConcurrentRequestsWithTheSameKeySendOneTransaction()
    {
        using var world = await ManagerWorld.CreateAsync();
        world.Rpc.LoseReplies = true;
        await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Task.Run(() => world.MintAsync("order-2"))));
        Assert.AreEqual(1, world.Minted);
    }

    [TestMethod, DoNotParallelize]
    [DataRow("order-3")]
    [DataRow(null)]
    public async Task EveryNftOfABatchIsItsOwnMint(string key)
    {
        using var world = await ManagerWorld.CreateAsync();
        var result = await world.MintAsync(key, 3);
        Assert.IsFalse(result.IsError, result.Message);
        Assert.AreEqual(3, world.Minted);
    }

    private sealed class ManagerWorld : IDisposable
    {
        public readonly Rpc Rpc = new() { NewBlockhashes = true };
        private readonly string _database = Path.Combine(Path.GetTempPath(), $"oasis-cnft-{Guid.NewGuid():N}.db");
        private readonly Guid _avatar = Guid.NewGuid();
        private readonly string _buyer = new Account().PublicKey.Key;
        private SQLLiteDBOASIS.SQLLiteDBOASIS _storage = null!;
        private OASISDNA _dna = null!;

        /// <summary>Different signed transactions the chain has accepted: each would be one NFT.</summary>
        public int Minted { get { lock (Rpc.Sent) return Rpc.Sent.Select(Convert.ToBase64String).Distinct().Count(); } }

        public static async Task<ManagerWorld> CreateAsync()
        {
            var world = new ManagerWorld();
            var settings = Settings();
            world.Rpc.Trees[settings.MerkleTree] = (262144, 7);
            world._dna = new OASISDNA
            {
                OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS
                {
                    // The mint journal's record ids are derived from this key. A throwaway value, for this test only.
                    Security = new SecuritySettings { RecordIdKey = Guid.NewGuid().ToString("N") },
                    StorageProviders = new StorageProviderSettings
                    {
                        SolanaOASIS = settings, LogSwitchingProviders = false, AutoFailOverEnabled = false,
                        AutoReplicationEnabled = false, AutoLoadBalanceEnabled = false
                    }
                }
            };
            world._storage = new SQLLiteDBOASIS.SQLLiteDBOASIS($"Data Source={world._database}");
            var activated = await world._storage.ActivateProviderAsync();
            Assert.IsFalse(activated.IsError, activated.Message);

            var payer = new Account();
            var nft = new Mock<IOASISNFTProvider>();
            var provider = nft.As<IOASISProvider>();
            provider.SetupAllProperties();
            provider.Object.ProviderType = new EnumValue<ProviderType>(ProviderType.SolanaOASIS);
            provider.Object.ProviderCategory = new EnumValue<ProviderCategory>(ProviderCategory.Blockchain);
            provider.Object.IsProviderActivated = true;
            nft.Setup(x => x.MintNFTAsync(It.IsAny<IMintWeb3NFTRequest>())).Returns(async (IMintWeb3NFTRequest request) =>
            {
                var minted = await Service(world.Rpc, settings).MintAsync(request);
                if (minted.IsError)
                    return new OASISResult<IWeb3NFTTransactionResponse> { IsError = true, ErrorCode = minted.ErrorCode, Message = minted.Message };
                return new OASISResult<IWeb3NFTTransactionResponse>(new Web3NFTTransactionResponse
                {
                    TransactionResult = minted.Result.Signature, SendNFTTransactionResult = minted.Result.Signature,
                    Web3NFT = new Web3NFT { NFTTokenAddress = minted.Result.Signature, OASISMintWalletAddress = payer.PublicKey.Key,
                        MetaData = new Dictionary<string, string>() }
                });
            });

            ProviderManager.Instance.OASISDNA = world._dna;
            ProviderManager.Instance.UnRegisterProvider(ProviderType.SQLLiteDBOASIS);
            ProviderManager.Instance.UnRegisterProvider(ProviderType.SolanaOASIS);
            ProviderManager.Instance.OverrideProviderType = false;
            ProviderManager.Instance.IsAutoFailOverEnabled = ProviderManager.Instance.IsAutoReplicationEnabled =
                ProviderManager.Instance.IsAutoLoadBalanceEnabled = false;
            ProviderManager.Instance.RegisterProvider(world._storage);
            ProviderManager.Instance.RegisterProvider(provider.Object);
            await ProviderManager.Instance.SetAndActivateCurrentStorageProviderAsync(world._storage);
            return world;
        }

        public async Task<OASISResult<IWeb4NFT>> MintAsync(string key, int count = 1)
        {
            OASISRequestContext.CurrentAvatar = new Avatar { Id = _avatar, AvatarType = new EnumValue<AvatarType>(AvatarType.Wizard) };
            var manager = new NFTManager(_storage, _avatar, _dna);
            return await manager.MintNftAsync(new MintWeb4NFTRequest
            {
                MintedByAvatarId = _avatar, IdempotencyKey = key, NumberToMint = count, Title = "N", Symbol = "S",
                JSONMetaDataURL = "https://example.invalid/n.json", SendToAddressAfterMinting = _buyer,
                OnChainProvider = new EnumValue<ProviderType>(ProviderType.SolanaOASIS),
                OffChainProvider = new EnumValue<ProviderType>(ProviderType.SQLLiteDBOASIS),
                NFTOffChainMetaType = new EnumValue<NFTOffChainMetaType>(NFTOffChainMetaType.ExternalJSONURL),
                NFTStandardType = new EnumValue<NFTStandardType>(NFTStandardType.SPL),
                MetaData = new Dictionary<string, string>(), Tags = new List<string>()
            });
        }

        public void Dispose()
        {
            ProviderManager.Instance.UnRegisterProvider(ProviderType.SolanaOASIS);
            ProviderManager.Instance.UnRegisterProvider(ProviderType.SQLLiteDBOASIS);
            _storage.DeActivateProvider();
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            File.Delete(_database);
        }
    }
}
