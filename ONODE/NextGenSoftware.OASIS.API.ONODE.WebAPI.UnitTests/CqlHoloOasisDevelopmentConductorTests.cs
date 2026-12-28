using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NextGenSoftware.Holochain.HoloNET.Client;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.Core.Configuration;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Cql;
using BootLoader = NextGenSoftware.OASIS.OASISBootLoader.OASISBootLoader;
using CanonicalHoloOasis = NextGenSoftware.OASIS.API.Providers.HoloOASIS.HoloOASIS;
using IoFile = System.IO.File;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

public sealed class HoloOasisLinuxConductorFactAttribute : FactAttribute
{
    public HoloOasisLinuxConductorFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("OASIS_CQL_HOLOOASIS_LINUX") != "1")
            Skip = "Requires the dedicated Linux conductor CI fixture.";
    }
}

[Collection("COSMIC hosted global state")]
public sealed class CqlHoloOasisDevelopmentConductorTests
{
    // Live's settings: the StorageProviders lists name HoloOASIS, V2's own lists do not.
    [Fact]
    public void SharesTheConductorOnlyWhileNoHyperDriveListInForceNamesHoloOasis()
    {
        var providers = ProviderManager.Instance;
        var legacy = new StorageProviderSettings
        {
            AutoFailOverEnabled = true, AutoLoadBalanceEnabled = true,
            AutoFailOverProviders = "MongoDBOASIS, HoloOASIS", AutoReplicationProviders = "MongoDBOASIS, HoloOASIS",
            AutoLoadBalanceProviders = "MongoDBOASIS, HoloOASIS", AutoFailOverLocalProviders = "SQLLiteDBOASIS, HoloOASIS",
            AutoFailOverLocalProvidersEnabled = true
        };
        try
        {
            Assert.False(providers.ApplyLegacyStorageProviderConfiguration(legacy).IsError);
            Assert.Equal(new[] { "failover", "load balancing" },
                HoloOasisDevelopmentConductor.HyperDriveListsNamingHoloOasis(providers));

            var v2 = providers.ApplyHyperDriveConfiguration(new OASISHyperDriveConfig
            {
                IsEnabled = true, AutoFailoverEnabled = true, AutoReplicationEnabled = false, AutoLoadBalancingEnabled = true,
                AutoFailoverProviders = new() { "MongoDBOASIS", "SQLLiteDBOASIS", "Neo4jOASIS" },
                LoadBalancingProviders = new() { "MongoDBOASIS", "SQLLiteDBOASIS" }
            });
            Assert.False(v2.IsError, v2.Message);
            Assert.Empty(HoloOasisDevelopmentConductor.HyperDriveListsNamingHoloOasis(providers));
        }
        finally
        {
            providers.ApplyLegacyStorageProviderConfiguration(new StorageProviderSettings());
        }
    }

    [Fact]
    public void LeavesTheConductorDisabledWithoutExplicitAdmission()
    {
        Assert.Null(HoloOasisDevelopmentConductor.CreateIfEnabled(new ConfigurationBuilder().Build()));
    }

    [Theory]
    [InlineData("/data/COSMIC/HoloOasisCql")]
    [InlineData("/data/COSMIC/HoloOasisCql/tools")]
    [InlineData("/data/COSMIC")]
    [InlineData("/data")]
    [InlineData("/data/COSMIC/HoloNETSandbox/state")]
    [InlineData("/data/COSMIC/HoloOasisCql/state/../../Other")]
    [InlineData("")]
    public void RefusesToDeleteAnythingButTheTeachingConductorFolders(string path)
    {
        Assert.ThrowsAny<Exception>(() => HoloOasisDevelopmentConductor.RemoveTeachingDirectory(path));
    }

    [HoloOasisLinuxConductorFact]
    public void DeletesOnlyTheTeachingStateFolderAndKeepsTheDownloadedConductor()
    {
        Assert.True(OperatingSystem.IsLinux());
        var state = HoloOasisDevelopmentConductor.ConductorDataDirectory;
        var tools = "/data/COSMIC/HoloOasisCql/tools/keep-test";
        Directory.CreateDirectory(Path.Combine(state, "databases"));
        IoFile.WriteAllText(Path.Combine(state, "databases", "wasm.db"), "old");
        Directory.CreateDirectory(Path.GetDirectoryName(tools)!);
        IoFile.WriteAllText(tools, "keep");
        try
        {
            HoloOasisDevelopmentConductor.RemoveTeachingDirectory(state);
            Assert.False(Directory.Exists(state));
            Assert.True(IoFile.Exists(tools));

            // Teaching records only: wiped. Holding data, or no record of what it holds: kept.
            foreach (var (kind, kept) in new (string?, bool)[] { (HoloOasisDevelopmentConductor.TeachingOnly, false),
                (HoloOasisDevelopmentConductor.HoldsData, true), ("", true), (null, true) })
            {
                Directory.CreateDirectory(state);
                IoFile.WriteAllText(Path.Combine(state, "kept"), "data");
                if (kind == null) IoFile.Delete(HoloOasisDevelopmentConductor.StateKindFile);
                else IoFile.WriteAllText(HoloOasisDevelopmentConductor.StateKindFile, kind);
                HoloOasisDevelopmentConductor.PrepareState();
                Assert.Equal(kept, IoFile.Exists(Path.Combine(state, "kept")));
                Assert.Equal(kept, HoloOasisDevelopmentConductor.StateHoldsData);
                HoloOasisDevelopmentConductor.RemoveTeachingDirectory(state);
            }
            IoFile.Delete(HoloOasisDevelopmentConductor.StateKindFile);
            HoloOasisDevelopmentConductor.RemoveTeachingDirectory(state); // already gone: nothing to do
        }
        finally
        {
            IoFile.Delete(tools);
        }
    }

    [Fact]
    public void StartupMilestoneReportsTheFurthestKnownStageWithoutCopyingNativeOutput()
    {
        Assert.Equal("no startup marker retained",
            HoloOasisDevelopmentConductor.DescribeNativeStartup("private native error details"));
        Assert.Equal("app interfaces restored", HoloOasisDevelopmentConductor.DescribeNativeStartup(
            "INFO Conductor startup: app interfaces started.\nINFO Conductor startup: admin interface(s) added."));
        Assert.Equal("cell creation started", HoloOasisDevelopmentConductor.DescribeNativeStartup(
            "Conductor startup: app interfaces started.\nCreating a cell cell_id=private"));
        Assert.Equal("apps enabled",
            HoloOasisDevelopmentConductor.DescribeNativeStartup("INFO Conductor startup: apps enabled."));
    }

    [HoloOasisLinuxConductorFact]
    public async Task StartsAnOfficialLoopbackConductorAndReleasesTheStateLease()
    {
        Assert.True(OperatingSystem.IsLinux());
        var ids = Enumerable.Range(0, 3).Select(_ => Guid.NewGuid()).ToArray();
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["RAILWAY_ENVIRONMENT_NAME"] = "dev",
            ["RAILWAY_ENVIRONMENT_ID"] = "a31011a2-d047-4057-b5e8-57d52ebcfefe",
            ["RAILWAY_SERVICE_ID"] = "5123199a-43c4-4439-9921-e10e2aec7841",
            ["CQL_HOLOOASIS_LOCAL_DEMO:Enabled"] = "true",
            [CqlPublicReadCatalogue.ConfigurationKey] = JsonSerializer.Serialize(
                new Dictionary<string, Guid[]> { [nameof(ProviderType.HoloOASIS)] = ids })
        }).Build();
        configuration["RAILWAY_ENVIRONMENT_ID"] = Guid.Empty.ToString();
        Assert.Throws<InvalidOperationException>(() => HoloOasisDevelopmentConductor.CreateIfEnabled(configuration));
        configuration["RAILWAY_ENVIRONMENT_ID"] = "a31011a2-d047-4057-b5e8-57d52ebcfefe";
        configuration["RAILWAY_SERVICE_ID"] = Guid.Empty.ToString();
        Assert.Throws<InvalidOperationException>(() => HoloOasisDevelopmentConductor.CreateIfEnabled(configuration));
        configuration["RAILWAY_SERVICE_ID"] = "5123199a-43c4-4439-9921-e10e2aec7841";

        configuration["CQL_HOLOOASIS_LOCAL_DEMO:UseBootLoader"] = "true";
        Assert.Throws<InvalidOperationException>(() => HoloOasisDevelopmentConductor.CreateIfEnabled(configuration));
        configuration["OASIS_DNA_JSON"] = """
            {"OASIS":{"StorageProviders":{"HoloOASIS":{
              "LocalNodeURI":"ws://127.0.0.1:65464",
              "UseLocalNode":true,
              "UseHoloNetwork":false,
              "HoloNETORMUseReflection":true
            }}}}
            """;
        Assert.NotNull(HoloOasisDevelopmentConductor.CreateIfEnabled(configuration));
        configuration["CQL_HOLOOASIS_LOCAL_DEMO:UseBootLoader"] = "false";

        var hosted = Assert.IsType<HoloOasisDevelopmentConductor>(
            HoloOasisDevelopmentConductor.CreateIfEnabled(configuration));
        var managed = Environment.GetEnvironmentVariable("OASIS_CQL_HOLOOASIS_MANAGED_NATIVE") == "1";
        (string Dna, string Agent) originalCell = default;
        await hosted.StartAsync(default);
        try
        {
            const string endpoint = "ws://127.0.0.1:65464";
            var inspector = new HoloNETClientAdmin(new HoloNETDNA
            {
                HolochainConductorAdminURI = endpoint,
                AutoStartHolochainConductor = false,
                AutoShutdownHolochainConductor = false,
                LogToConsole = false,
                LogToFile = false
            });
            try
            {
                var connection = await inspector.ConnectAsync(endpoint);
                Assert.True(connection.IsConnected && !connection.IsError);
                var listed = await inspector.ListAppsAsync(AppStatusFilter.All);
                Assert.False(listed.IsError);
            }
            finally
            {
                await inspector.DisconnectAsync();
            }

            if (managed)
                originalCell = await VerifyManagedReaderAsync(hosted, configuration, ids);
        }
        finally
        {
            await hosted.StopAsync();
        }

        using (IoFile.Open("/data/COSMIC/HoloOasisCql/web4.lock", FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
        }

        if (managed)
        {
            await hosted.StartAsync(default);
            try
            {
                // Every start begins with empty teaching state: the same hApp (same DNA) under a new agent.
                var restarted = await VerifyManagedReaderAsync(hosted, configuration, ids);
                Assert.Equal(originalCell.Dna, restarted.Dna);
                Assert.NotEqual(originalCell.Agent, restarted.Agent);
            }
            finally
            {
                await hosted.StopAsync();
            }
            await VerifyManagedBootLoaderAsync(configuration, ids);
        }
    }

    private static async Task VerifyManagedBootLoaderAsync(IConfiguration configuration, Guid[] ids)
    {
        configuration["CQL_HOLOOASIS_LOCAL_DEMO:UseBootLoader"] = "true";
        var hosted = Assert.IsType<HoloOasisDevelopmentConductor>(
            HoloOasisDevelopmentConductor.CreateIfEnabled(configuration));
        CanonicalHoloOasis? provider = null;
        try
        {
            var dna = CqlHoloOasisConductorTests.CreateFixtureDna(new Uri("ws://127.0.0.1:65464"));
            var boot = await BootLoader.BootOASISForAdmittedStorageAsync(dna);
            Assert.True(boot.Result && !boot.IsError, boot.Message);
            provider = Assert.IsType<CanonicalHoloOasis>(
                ProviderManager.Instance.GetStorageProvider(ProviderType.HoloOASIS));
            var services = new ServiceCollection();
            CqlPublicReadCatalogue.Enroll(services, configuration);
            using var container = services.BuildServiceProvider();
            var catalogues = container.GetServices<CqlPublicReadCatalogue>().ToArray();
            var provisions = 0;
            var registry = new CqlHostedSourceRegistry([], NullLogger<CqlHostedSourceRegistry>.Instance, catalogues,
                provisionManagedHoloOasis: token =>
                {
                    provisions++;
                    return hosted.StartAndProvisionAsync(configuration, token);
                });
            Assert.Equal(0, provisions);
            await registry.ActivateReadSourceAsync(ProviderType.HoloOASIS, default);
            Assert.Equal(1, provisions);
            var inspector = new HoloNETClientAdmin(new HoloNETDNA
            {
                HolochainConductorAdminURI = "ws://127.0.0.1:65464",
                AutoStartHolochainConductor = false,
                AutoShutdownHolochainConductor = false,
                LogToConsole = false,
                LogToFile = false
            });
            try
            {
                var connected = await inspector.ConnectAsync("ws://127.0.0.1:65464");
                Assert.True(connected.IsConnected && !connected.IsError);
                var interfaces = await inspector.ListInterfacesAsync();
                Assert.False(interfaces.IsError, interfaces.Message);
                Assert.Equal(CanonicalHoloOasis.OASIS_HAPP_ID, Assert.Single(interfaces.AppInterfaces).InstalledAppId);
            }
            finally
            {
                await inspector.DisconnectAsync();
            }
            Assert.Same(provider, registry.Find(ProviderType.HoloOASIS));
            var catalogue = Assert.Single(catalogues);
            await VerifyCatalogueAsync(provider, catalogue, ids);
            await VerifyCatalogueAsync(provider, catalogue, ids[..2]);
        }
        finally
        {
            try
            {
                if (provider?.IsProviderActivated == true)
                {
                    var closed = await provider.DeActivateProviderAsync();
                    Assert.True(closed.Result && !closed.IsError, closed.Message);
                }
            }
            finally
            {
                await hosted.StopAsync();
            }
        }
    }

    private static async Task<(string Dna, string Agent)> VerifyManagedReaderAsync(HoloOasisDevelopmentConductor hosted,
        IConfiguration configuration, Guid[] ids)
    {
        var generated = await hosted.ProvisionAsync(configuration, default);
        var settings = new ConfigurationBuilder().AddConfiguration(configuration)
            .AddInMemoryCollection(generated).Build();
        var services = new ServiceCollection();
        CqlPublicReadCatalogue.Enroll(services, settings);
        CqlHoloOasisReadSourceRegistration.AddHoloOasisReadSource(services, settings);
        var provider = services.BuildServiceProvider();
        var reader = Assert.IsType<HoloOasisReadSource>(
            Assert.Single(provider.GetServices<CqlReadSourceProfile>()).Storage);
        try
        {
            var activation = await reader.ActivateQuerySourceAsync(default);
            Assert.True(activation.Result && !activation.IsError, activation.ErrorCode);
            await VerifyCatalogueAsync(reader, Assert.Single(provider.GetServices<CqlPublicReadCatalogue>()), ids);
            return (generated["CQL_HOLOOASIS_QUERY:DnaHash"], generated["CQL_HOLOOASIS_QUERY:AgentKey"]);
        }
        finally
        {
            provider.Dispose();
            Assert.False(reader.IsProviderActivated);
        }
    }

    private static async Task VerifyCatalogueAsync(ICosmicQueryStorageProvider provider, CqlPublicReadCatalogue catalogue, Guid[] ids)
    {
        const ProviderType authority = ProviderType.HoloOASIS;
        var access = catalogue.Authorize(Guid.NewGuid(), authority);
        Assert.False(access.IsError, access.ErrorCode);
        var query = CosmicQuery<Holon>.Create(CosmicQueryScope.Named(authority).Result)
            .WithReadAccess(access.Result).Where(row => ids.Contains(row.Id));
        Assert.False(query.IsError, query.ErrorCode);
        var plan = CosmicQueryPlanner.Plan(query.Result, authority, [new(authority, provider.QueryCapabilities)]);
        Assert.False(plan.IsError, plan.ErrorCode);
        var result = await provider.ExecuteCosmicQueryAsync(plan.Result);
        Assert.False(result.IsError, result.ErrorCode);
        Assert.Equal(ids.Order(), result.Result.Select(holon => holon.Id).Order());
    }
}
