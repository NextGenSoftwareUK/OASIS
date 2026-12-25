using System.Diagnostics;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using NextGenSoftware.Holochain.HoloNET.Client;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Cql;
using CanonicalHoloOasis = NextGenSoftware.OASIS.API.Providers.HoloOASIS.HoloOASIS;
using IoFile = System.IO.File;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

/// <summary>What the teaching conductor and a second, data conductor use when they run together, each with a local relay.</summary>
[Collection("COSMIC hosted global state")]
public sealed class CqlHoloOasisTwoConductorMemoryTests
{
    private const string SecondAdmin = "ws://127.0.0.1:65466";

    [HoloOasisLinuxConductorFact]
    public async Task ReportsTheMemoryOfTwoConductorsRunningTogether()
    {
        var ids = Enumerable.Range(0, 3).Select(_ => Guid.NewGuid()).ToArray();
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["RAILWAY_ENVIRONMENT_ID"] = "a31011a2-d047-4057-b5e8-57d52ebcfefe",
            ["RAILWAY_SERVICE_ID"] = "5123199a-43c4-4439-9921-e10e2aec7841",
            ["CQL_HOLOOASIS_LOCAL_DEMO:Enabled"] = "true",
            [CqlPublicReadCatalogue.ConfigurationKey] = JsonSerializer.Serialize(
                new Dictionary<string, Guid[]> { [nameof(ProviderType.HoloOASIS)] = ids })
        }).Build();
        var folder = Directory.CreateTempSubdirectory("holo-second-").FullName;
        var teaching = HoloOasisDevelopmentConductor.CreateIfEnabled(configuration)!;
        HoloOasisLocalRelay? relay = null;
        HoloNETClientAdmin? admin = null;
        HoloNETClientAppAgent? app = null;
        try
        {
            await teaching.StartAndProvisionAsync(configuration, default);
            var alone = Report("the teaching conductor alone");

            relay = await HoloOasisLocalRelay.StartAsync(Path.Combine(folder, "relay"), default);
            var config = Path.Combine(folder, "conductor-config.yaml");
            await IoFile.WriteAllTextAsync(config, HoloOasisDevelopmentConductor.ConductorConfiguration(relay.Url, relay.Url, offline: true)
                .Replace(HoloOasisDevelopmentConductor.ConductorDataDirectory, Path.Combine(folder, "state"))
                .Replace("65464", "65466"));
            Directory.CreateDirectory(Path.Combine(folder, "state"));
            admin = new HoloNETClientAdmin(new HoloNETDNA
            {
                HolochainConductorMode = HolochainConductorModeEnum.UseSystemGlobal,
                HolochainConductorAdminURI = SecondAdmin,
                HolochainConductorConfigPath = config,
                HolochainConductorVersion = "0.7.1",
                AutoStartHolochainConductor = true,
                AutoShutdownHolochainConductor = true,
                AutoDownloadConductor = true,
                SecondsToWaitForHolochainConductorToStart = 60,
                LogToConsole = false,
                LogToFile = false
            });
            var connected = await admin.ConnectAsync(SecondAdmin);
            Assert.True(connected.IsConnected && !connected.IsError, connected.Message);
            var installed = await admin.InstallEnableSignAttachAndConnectToHappAsync("two-conductor-memory",
                Path.Combine(AppContext.BaseDirectory, "OASIS_hAPP", "oasis.happ"), "oasis",
                CapGrantAccessType.Assigned, uninstallhAppIfAlreadyInstalled: false, log: false);
            app = Assert.IsType<HoloNETClientAppAgent>(installed.HoloNETClientAppAgent);
            var provider = new CanonicalHoloOasis(null, app, useHoloNetwork: false);
            var activated = await provider.ActivateProviderAsync();
            Assert.True(activated.Result && !activated.IsError, activated.Message);
            Report("both, before any data");
            for (var i = 0; i < 200; i++)
            {
                var saved = await provider.SaveHolonAsync(new Holon { Id = Guid.NewGuid(), Name = $"record {i}" }, saveChildren: false);
                Assert.False(saved.IsError, saved.Message);
            }
            var both = Report("both, after 200 records");
            Assert.Equal(2, both.Conductors);
            Console.WriteLine($"[two conductors] the second adds {both.TotalMb - alone.TotalMb} MB");
        }
        finally
        {
            if (app != null) await app.DisconnectAsync();
            if (admin != null) await admin.DisconnectAsync();
            relay?.Dispose();
            await teaching.StopAsync();
            Directory.Delete(folder, recursive: true);
        }
    }

    private static (int Conductors, long TotalMb) Report(string when)
    {
        int conductors = 0;
        long total = 0;
        var parts = new List<string>();
        foreach (var process in Process.GetProcesses())
            using (process)
            {
                if (process.ProcessName != "holochain" && !process.ProcessName.StartsWith("kitsune2", StringComparison.Ordinal)) continue;
                var mb = HoloOasisDevelopmentConductor.AnonymousMemoryMb(IoFile.ReadAllText($"/proc/{process.Id}/status"));
                if (process.ProcessName == "holochain") conductors++;
                total += mb;
                parts.Add($"{process.ProcessName} {mb} MB");
            }
        Console.WriteLine($"[two conductors] {when}: {string.Join(", ", parts)}; total {total} MB");
        return (conductors, total);
    }
}
