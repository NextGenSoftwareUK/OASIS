using System.Diagnostics;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Cql;
using Xunit.Abstractions;
using BootLoader = NextGenSoftware.OASIS.OASISBootLoader.OASISBootLoader;
using CanonicalHoloOasis = NextGenSoftware.OASIS.API.Providers.HoloOASIS.HoloOASIS;
using IoFile = System.IO.File;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

/// <summary>How long kept conductor state takes to open again, and how much it reads, as the number of records grows.</summary>
[Collection("COSMIC hosted global state")]
public sealed class CqlHoloOasisKeptStartTimeTests(ITestOutputHelper output)
{
    [HoloOasisLinuxConductorFact]
    public async Task ReportsStartTimeOfKeptStateByRecordCount()
    {
        var configuration = Configuration();
        RemoveState();
        var conductor = HoloOasisDevelopmentConductor.CreateIfEnabled(configuration)!;
        var boot = await BootLoader.BootOASISForAdmittedStorageAsync(
            CqlHoloOasisConductorTests.CreateFixtureDna(new Uri("ws://127.0.0.1:65464")));
        Assert.True(boot.Result && !boot.IsError, boot.Message);
        var provider = Assert.IsType<CanonicalHoloOasis>(ProviderManager.Instance.GetStorageProvider(ProviderType.HoloOASIS));
        try
        {
            await conductor.StartAndProvisionAsync(configuration, default);
            var saved = 0;
            foreach (var (count, killed) in new[] { (1, false), (100, false), (100, true), (500, false), (500, true), (2000, false), (2000, true) })
            {
                var activated = await provider.ActivateProviderAsync();
                Assert.True(activated.Result && !activated.IsError, activated.Message);
                for (; saved < count; saved++)
                {
                    var result = await provider.SaveHolonAsync(new Holon { Id = Guid.NewGuid(), Name = $"record {saved}" }, saveChildren: false);
                    Assert.False(result.IsError, result.Message);
                }
                await provider.DeActivateProviderAsync();
                if (killed)
                    foreach (var process in Process.GetProcessesByName("holochain"))
                        using (process)
                        {
                            process.Kill();
                            await process.WaitForExitAsync();
                        }
                await conductor.StopAsync();

                var watch = Stopwatch.StartNew();
                await conductor.StartAndProvisionAsync(configuration, default);
                watch.Stop();
                long read = 0, disk = 0;
                foreach (var process in Process.GetProcessesByName("holochain"))
                    using (process)
                        foreach (var line in IoFile.ReadAllLines($"/proc/{process.Id}/io"))
                        {
                            if (line.StartsWith("rchar:")) read += long.Parse(line[6..]);
                            if (line.StartsWith("read_bytes:")) disk += long.Parse(line[11..]);
                        }
                var files = new DirectoryInfo(HoloOasisDevelopmentConductor.ConductorDataDirectory)
                    .EnumerateFiles("*", SearchOption.AllDirectories).ToArray();
                var size = files.Sum(file => file.Length);
                var largest = string.Join(", ", files.OrderByDescending(file => file.Length).Take(4)
                    .Select(file => $"{file.Directory!.Name}/{file.Name[..Math.Min(12, file.Name.Length)]}{file.Extension}={file.Length / 1048576}MB"));
                output.WriteLine($"[kept start] records={count} killed={killed} seconds={watch.Elapsed.TotalSeconds:F0} stateMB={size / 1048576} readMB={read / 1048576} diskReadMB={disk / 1048576} largest=[{largest}]");
            }
        }
        finally
        {
            if (provider.IsProviderActivated) await provider.DeActivateProviderAsync();
            await conductor.StopAsync();
            RemoveState();
        }
    }

    // The release before this one wrote the state that live nodes already hold.
    [HoloOasisLinuxConductorFact]
    public async Task OpensStateWrittenByThePreviousRelease()
    {
        var configuration = Configuration();
        RemoveState();
        var record = new Holon { Id = Guid.NewGuid(), Name = "Written by the previous release" };
        var conductor = HoloOasisDevelopmentConductor.CreateIfEnabled(configuration)!;
        conductor.ConductorVersion = "0.7.1";
        var boot = await BootLoader.BootOASISForAdmittedStorageAsync(
            CqlHoloOasisConductorTests.CreateFixtureDna(new Uri("ws://127.0.0.1:65464")));
        Assert.True(boot.Result && !boot.IsError, boot.Message);
        var provider = Assert.IsType<CanonicalHoloOasis>(ProviderManager.Instance.GetStorageProvider(ProviderType.HoloOASIS));
        try
        {
            await conductor.StartAndProvisionAsync(configuration, default);
            await ActivateAsync();
            var saved = await provider.SaveHolonAsync(record, saveChildren: false);
            Assert.False(saved.IsError, saved.Message);
            await provider.DeActivateProviderAsync();
            await conductor.StopAsync();

            conductor = HoloOasisDevelopmentConductor.CreateIfEnabled(configuration)!;
            await conductor.StartAndProvisionAsync(configuration, default);
            await ActivateAsync();
            var loaded = await provider.LoadHolonAsync(record.Id, loadChildren: false, recursive: false);
            Assert.False(loaded.IsError, loaded.Message);
            Assert.Equal(record.Name, loaded.Result.Name);
        }
        finally
        {
            if (provider.IsProviderActivated) await provider.DeActivateProviderAsync();
            await conductor.StopAsync();
            RemoveState();
        }

        async Task ActivateAsync()
        {
            var activated = await provider.ActivateProviderAsync();
            Assert.True(activated.Result && !activated.IsError, activated.Message);
        }
    }

    private static IConfiguration Configuration()
    {
        var ids = Enumerable.Range(0, 3).Select(_ => Guid.NewGuid()).ToArray();
        return new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["RAILWAY_ENVIRONMENT_ID"] = "a31011a2-d047-4057-b5e8-57d52ebcfefe",
            ["RAILWAY_SERVICE_ID"] = "5123199a-43c4-4439-9921-e10e2aec7841",
            ["CQL_HOLOOASIS_LOCAL_DEMO:Enabled"] = "true",
            [CqlPublicReadCatalogue.ConfigurationKey] = JsonSerializer.Serialize(
                new Dictionary<string, Guid[]> { [nameof(ProviderType.HoloOASIS)] = ids })
        }).Build();
    }

    private static void RemoveState()
    {
        if (Directory.Exists(HoloOasisDevelopmentConductor.ConductorDataDirectory))
            HoloOasisDevelopmentConductor.RemoveTeachingDirectory(HoloOasisDevelopmentConductor.ConductorDataDirectory);
    }
}
