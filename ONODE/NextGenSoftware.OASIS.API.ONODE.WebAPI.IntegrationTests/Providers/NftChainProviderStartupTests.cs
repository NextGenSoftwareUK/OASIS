using System.Net;
using System.Net.Sockets;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using MongoDB.Driver;
using Newtonsoft.Json;
using NextGenSoftware.OASIS.API.Core;
using NextGenSoftware.OASIS.API.Core.Configuration;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.HyperDrive;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.IntegrationTests.Providers
{
    [CollectionDefinition("OASIS boot globals", DisableParallelization = true)]
    public sealed class OASISBootGlobals { }

    /// <summary>
    /// WEB4 start-up under HyperDrive V2 with the provider lists production and staging run: the NFT chain is
    /// registered for minting, is left inactive and never becomes a place account data is stored.
    /// </summary>
    [Collection("OASIS boot globals")]
    public sealed class NftChainProviderStartupTests
    {
        private sealed class Errors : ILogger<OASISInitializationHostedService>
        {
            public List<string> Messages { get; } = new();
            public List<string> Notes { get; } = new();
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
            public bool IsEnabled(LogLevel logLevel) => true;
            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            {
                if (logLevel >= LogLevel.Error) Messages.Add(formatter(state, exception) + exception);
                else if (logLevel == LogLevel.Information) Notes.Add(formatter(state, exception) + exception);
            }
        }

        [Fact]
        public async Task StartUpRegistersTheMintingChainWithoutMakingItAStorageTarget()
        {
            string uri = Environment.GetEnvironmentVariable("SUBSCRIPTION_TEST_MONGODB_URI") is { Length: > 0 } value
                ? value : throw new InvalidOperationException("SUBSCRIPTION_TEST_MONGODB_URI must name the owned test fixture.");
            string database = "nft_chain_startup_" + Guid.NewGuid().ToString("N");
            string files = Directory.CreateTempSubdirectory("nft-chain-startup").FullName;
            var dna = ProductionLists(uri, database, files);
            var errors = new Errors();
            using var chain = new ChainEndpoint();
            dna.OASIS.StorageProviders.SolanaOASIS.ConnectionString = chain.Address;
            dna.OASIS.SubscriptionConfig = new() { PlanType = null };
            var solana = dna.OASIS.StorageProviders.SolanaOASIS;
            var (endpoint, privateKey, publicKey) = (solana.ConnectionString, solana.PrivateKey, solana.PublicKey);

            try
            {
                var boot = await OASISBootLoader.OASISBootLoader.BootOASISAsync(dna, activateDefaultStorageProvider: false);
                boot.IsError.Should().BeFalse(boot.Message);
                ProviderManager.Instance.IsProviderRegistered(ProviderType.SolanaOASIS).Should().BeFalse(
                    "the HyperDrive V2 lists do not name it, so boot alone leaves minting without a provider");

                // Without keys nothing is registered.
                solana.PrivateKey = "";
                NftChainProviderRegistration.Register(dna, errors);
                ProviderManager.Instance.IsProviderRegistered(ProviderType.SolanaOASIS).Should().BeFalse();
                errors.Messages.Should().BeEmpty();

                // A registration that fails is logged once, without any setting, and does not stop start-up.
                (solana.PrivateKey, solana.ConnectionString) = (privateKey, "not an address " + privateKey);
                NftChainProviderRegistration.Register(dna, errors);
                ProviderManager.Instance.IsProviderRegistered(ProviderType.SolanaOASIS).Should().BeFalse();
                errors.Messages.Should().ContainSingle().Which.Should().Contain("SolanaOASIS")
                    .And.NotContain(privateKey).And.NotContain(publicKey).And.NotContain("not an address");
                errors.Messages.Clear();
                solana.ConnectionString = endpoint;

                var start = new OASISInitializationHostedService(new HyperDriveHostedProviderAccessor(), errors,
                    new CommittedOwnerReplicationPolicy());
                await start.StartAsync(CancellationToken.None);

                errors.Messages.Should().BeEmpty();
                // The registration is logged, naming the provider and none of its settings.
                errors.Notes.Where(x => x.Contains("SolanaOASIS")).Should().Equal("SolanaOASIS registered at start-up.");
                var registered = ProviderManager.Instance.GetAllRegisteredProviders()
                    .Single(x => x.ProviderType.Value == ProviderType.SolanaOASIS);
                registered.IsProviderActivated.Should().BeFalse();

                NftChainProviderRegistration.Register(dna, errors);
                ProviderManager.Instance.GetAllRegisteredProviders()
                    .Where(x => x.ProviderType.Value == ProviderType.SolanaOASIS).Should().ContainSingle().Which.Should().BeSameAs(registered);

                var id = Guid.NewGuid();
                var saved = await AvatarManager.Instance.SaveAvatarAsync(new NextGenSoftware.OASIS.API.Core.Holons.Avatar
                {
                    Id = id, Username = "chain-" + id.ToString("N"), Email = id.ToString("N") + "@example.invalid"
                });
                saved.IsError.Should().BeFalse(saved.Message);
                registered.IsProviderActivated.Should().BeFalse("an account save must not reach the chain");

                foreach (var list in new[]
                         {
                             ProviderManager.Instance.GetProviderAutoFailOverList(),
                             ProviderManager.Instance.GetProvidersThatAreAutoReplicating(),
                             ProviderManager.Instance.GetProviderAutoLoadBalanceList()
                         })
                    list.Select(x => x.Value).Should().NotContain(ProviderType.SolanaOASIS);
                errors.Messages.Should().BeEmpty();

                await AnAvatarCannotRouteItsAccountToTheChain(registered, chain);
                await ANodeThatNamesTheChainStillStoresToIt(chain);
            }
            finally
            {
                await OASISBootLoader.OASISBootLoader.ShutdownOASISAsync();
                await new MongoClient(uri).DropDatabaseAsync(database);
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                Directory.Delete(files, true);
            }
        }

        /// <summary>Solana is registered for minting and the node's lists do not name it, with no plan set.</summary>
        private static async Task AnAvatarCannotRouteItsAccountToTheChain(
            NextGenSoftware.OASIS.API.Core.Interfaces.IOASISProvider registered, ChainEndpoint chain)
        {
            var providers = ProviderManager.Instance;
            var chosen = new Dictionary<string, object>
            {
                [AvatarHyperDriveSettings.AutoFailoverProviders] = "SolanaOASIS",
                [AvatarHyperDriveSettings.AutoReplicationProviders] = "SolanaOASIS, SQLLiteDBOASIS",
                [AvatarHyperDriveSettings.LoadBalancingProviders] = "SolanaOASIS, MongoDBOASIS"
            };

            var refused = await SettingsManager.Instance.UpdateHyperDriveSettingsAsync(Guid.NewGuid(), new(chosen));
            refused.IsError.Should().BeTrue();
            refused.Message.Should().Contain("SolanaOASIS").And.Contain("does not store to");

            var nodeFailover = providers.GetProviderAutoFailOverList().Select(x => x.Value).ToList();

            // Settings saved before this rule are still on the account; they are ignored when applied.
            OASISRequestContext.AvatarRoutingOverrides = AvatarHyperDriveSettings.FromSettings(chosen).Result;
            try
            {
                foreach (var manager in new[] { providers, providers.CreateRoutingScope(new ProviderRoutingOverrides()).Result })
                {
                    manager.GetProviderAutoFailOverList().Select(x => x.Value).Should().Equal(nodeFailover);
                    manager.GetProvidersThatAreAutoReplicating().Select(x => x.Value).Should().Equal(ProviderType.SQLLiteDBOASIS);
                    manager.GetProviderAutoLoadBalanceList().Select(x => x.Value).Should().Equal(ProviderType.MongoDBOASIS);
                }

                var saved = await AvatarManager.Instance.SaveAvatarAsync(NewAvatar());
                saved.IsError.Should().BeFalse(saved.Message);
            }
            finally { OASISRequestContext.AvatarRoutingOverrides = null; }

            var preferred = await AvatarManager.Instance.SaveAvatarAsync(NewAvatar(), providerType: ProviderType.SolanaOASIS);
            preferred.IsError.Should().BeTrue($"an account is never written to a chain the node does not name: {preferred.Message}");
            preferred.IsSaved.Should().BeFalse();

            registered.IsProviderActivated.Should().BeFalse();
            chain.Connections.Should().Be(0, "nothing may be sent to the chain");
        }

        private static async Task ANodeThatNamesTheChainStillStoresToIt(ChainEndpoint chain)
        {
            var providers = ProviderManager.Instance;
            var named = providers.PublishRoutingOverrides(new ProviderRoutingOverrides(replicationProviders:
                new[] { ProviderType.SolanaOASIS }));
            named.IsError.Should().BeFalse(named.Message);

            providers.GetProvidersThatAreAutoReplicating().Select(x => x.Value).Should().Equal(ProviderType.SolanaOASIS);
            providers.IsChainOutsideNodeRouting(ProviderType.SolanaOASIS).Should().BeFalse();
            var saved = await AvatarManager.Instance.SaveAvatarAsync(NewAvatar(), providerType: ProviderType.SolanaOASIS);
            chain.Connections.Should().BeGreaterThan(0, "a chain the node names is used as before: " + saved.Message);
        }

        private static NextGenSoftware.OASIS.API.Core.Holons.Avatar NewAvatar()
        {
            var id = Guid.NewGuid();
            return new() { Id = id, Username = "chain-" + id.ToString("N"), Email = id.ToString("N") + "@example.invalid", Password = Guid.NewGuid().ToString("N") };
        }

        /// <summary>A local port standing for the chain: it counts who connects and answers nothing.</summary>
        private sealed class ChainEndpoint : IDisposable
        {
            private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
            private int _connections;

            public ChainEndpoint()
            {
                _listener.Start();
                _ = CountAsync();
            }

            public string Address => "http://127.0.0.1:" + ((IPEndPoint)_listener.LocalEndpoint).Port;
            public int Connections => Volatile.Read(ref _connections);

            private async Task CountAsync()
            {
                try
                {
                    while (true)
                    {
                        using var client = await _listener.AcceptTcpClientAsync();
                        Interlocked.Increment(ref _connections);
                    }
                }
                catch (Exception e) when (e is SocketException or ObjectDisposedException) { }
            }

            public void Dispose() => _listener.Stop();
        }

        /// <summary>The shipped DNA with the provider lists production runs. Only the test's own MongoDB and files are
        /// reachable; the chain address is a closed local port and its keys are made up.</summary>
        private static OASISDNA ProductionLists(string uri, string database, string files)
        {
            var dna = JsonConvert.DeserializeObject<OASISDNA>(System.IO.File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "OASIS_DNA.json")))!;
            var oasis = dna.OASIS;
            var storage = oasis.StorageProviders;
            const string all = "MongoDBOASIS, ArbitrumOASIS, LocalFileOASIS, SQLLiteDBOASIS, Neo4jOASIS, IPFSOASIS, HoloOASIS, SolanaOASIS, TelosOASIS, EOSIOOASIS, EthereumOASIS, ThreeFoldOASIS";

            oasis.HyperDriveMode = "OASISHyperDrive2";
            storage.AutoFailOverEnabled = true;
            storage.AutoLoadBalanceEnabled = true;
            storage.AutoReplicationEnabled = false;
            storage.AutoFailOverProviders = all;
            storage.AutoReplicationProviders = all + ", PolygonOASIS, RootstockOASIS";
            storage.AutoLoadBalanceProviders = all + ", PolygonOASIS, RootstockOASIS";
            storage.OASISProviderBootType = "Warm";
            storage.MongoDBOASIS = new() { ConnectionString = uri, DBName = database, NativeImportDBName = database };
            storage.SQLLiteDBOASIS.ConnectionString = "Data Source=" + Path.Combine(files, "start.db");
            (storage.Neo4jOASIS.ConnectionString, storage.Neo4jOASIS.Username, storage.Neo4jOASIS.Password) = ("bolt://127.0.0.1:1", "neo4j", "made-up");
            var key = new Solnet.Wallet.Account();
            storage.SolanaOASIS.PrivateKey = key.PrivateKey.Key;
            storage.SolanaOASIS.PublicKey = key.PublicKey.Key;

            var hyperDrive = oasis.OASISHyperDriveConfig;
            hyperDrive.EnabledProviders = new() { "MongoDBOASIS", "SQLLiteDBOASIS", "Neo4jOASIS" };
            hyperDrive.AutoFailoverProviders = new() { "MongoDBOASIS", "SQLLiteDBOASIS", "Neo4jOASIS" };
            hyperDrive.AutoReplicationProviders = new() { "SQLLiteDBOASIS" };
            hyperDrive.LoadBalancingProviders = new() { "MongoDBOASIS", "SQLLiteDBOASIS" };
            hyperDrive.AutoFailoverEnabled = hyperDrive.AutoReplicationEnabled = hyperDrive.AutoLoadBalancingEnabled = true;
            oasis.ONET.EnableHyperDriveSyncHost = false;
            oasis.ONET.EnableMDNS = false;
            oasis.ONET.AutoRegisterOnBootstrap = false;
            oasis.ONET.BootstrapServers = new();
            oasis.Security.SecretKey = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(64));
            return dna;
        }
    }
}
