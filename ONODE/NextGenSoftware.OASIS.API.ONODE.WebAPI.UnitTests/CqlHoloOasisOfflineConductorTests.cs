using System.Diagnostics;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Cql;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

[Collection("COSMIC hosted global state")]
public sealed class CqlHoloOasisOfflineConductorTests
{
    [Theory]
    [InlineData(null, true)]
    [InlineData("""{"OASIS":{"StorageProviders":{"HoloOASIS":{}}}}""", true)]
    [InlineData("""{"OASIS":{"StorageProviders":{"HoloOASIS":{"HostedConductorNetwork":"Offline"}}}}""", true)]
    [InlineData("""{"OASIS":{"StorageProviders":{"HoloOASIS":{"HostedConductorNetwork":"Public"}}}}""", false)]
    public void HostedConductorIsOfflineUnlessTheDnaSaysPublic(string? dna, bool offline) =>
        Assert.Equal(offline, HoloOasisDevelopmentConductor.IsOffline(dna));

    [Fact]
    public void RefusesAnUnknownNetworkSetting() => Assert.Throws<InvalidOperationException>(() =>
        HoloOasisDevelopmentConductor.IsOffline("""{"OASIS":{"StorageProviders":{"HoloOASIS":{"HostedConductorNetwork":"offline?"}}}}"""));

    [Fact]
    public void OnlyTheOfflineConfigurationAllowsAPlainTextRelay()
    {
        var offline = HoloOasisDevelopmentConductor.ConductorConfiguration("http://127.0.0.1:1", "http://127.0.0.1:1", offline: true);
        Assert.Contains("  relay_url: http://127.0.0.1:1", offline);
        Assert.Contains("relayAllowPlainText: true", offline);
        Assert.DoesNotContain("relayAllowPlainText",
            HoloOasisDevelopmentConductor.ConductorConfiguration("https://a", "https://b", offline: false));
    }

    // Real conductor and relay. The workflow runs this again with no route off the machine and records every packet that tries to leave.
    [HoloOasisLinuxConductorFact]
    public async Task OfflineConductorSavesLoadsRecoversFromKillsAndStopsWhenIdle()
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
        var conductor = HoloOasisDevelopmentConductor.CreateIfEnabled(configuration);
        var now = DateTime.UtcNow;
        var log = new List<string>();
        using var onDemand = new HoloOasisOnDemand(token => conductor.StartAndProvisionAsync(configuration, token),
            conductor.StopAsync, TimeSpan.FromMinutes(10), () => now, log.Add, () => conductor.IsAlive);
        try
        {
            await UseAsync();
            foreach (var kill in new Action[] { () => Kill("holochain"), () => Kill(conductor.RelayProcessId!.Value) })
            {
                await onDemand.AcquireAsync(default);       // in use when its process dies
                kill();
                for (var i = 0; i < 100 && conductor.IsAlive; i++) await Task.Delay(100);
                Assert.False(conductor.IsAlive);
                onDemand.Release();
                await UseAsync();
            }
            Assert.Equal(2, log.Count(line => line.StartsWith("SIDECAR crash")));

            now = now.AddMinutes(11);
            await onDemand.SweepAsync();
            Assert.Contains(log, line => line.Contains("reason=idle"));
            Assert.False(conductor.IsAlive);
            Assert.Empty(Process.GetProcessesByName("holochain"));
            Assert.Null(conductor.RelayProcessId);
            await UseAsync();       // wakes again after the idle stop
        }
        finally
        {
            await conductor.StopAsync();
        }

        // Provisioning saves the three records, and a second pass loads them back and checks them.
        async Task UseAsync()
        {
            await onDemand.AcquireAsync(default);
            try
            {
                Assert.NotNull(conductor.RelayProcessId);
                Assert.NotEmpty(await conductor.ProvisionAsync(configuration, default));
                using var relay = Process.GetProcessById(conductor.RelayProcessId!.Value);
                Console.WriteLine($"[offline conductor] relay resident memory {relay.WorkingSet64 / 1048576} MB");
            }
            finally { onDemand.Release(); }
        }
    }

    private static void Kill(int id)
    {
        using var process = Process.GetProcessById(id);
        process.Kill();
        process.WaitForExit(10000);
    }

    private static void Kill(string name)
    {
        var processes = Process.GetProcessesByName(name);
        Assert.NotEmpty(processes);
        foreach (var process in processes)
            Kill(process.Id);
    }
}
