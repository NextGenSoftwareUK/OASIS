using System.Text.Json.Nodes;
using FluentAssertions;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.OASISBootLoader;

namespace NextGenSoftware.OASIS.OASISBootLoader.IntegrationTests;

/// <summary>Boots the real loader from a DNA file whose only storage provider is a SQLite database in a temporary folder.</summary>
public sealed class BootLoaderIntegrationTests
{
    [Fact]
    public async Task BootsFromADnaFileActivatesSqliteStoresAHolonAndShutsDown()
    {
        var folder = Directory.CreateTempSubdirectory("oasis-boot-it-");
        var previousPath = Environment.GetEnvironmentVariable(OASISDNAManager.OASISDNAPathEnvironmentVariable);
        var database = Path.Combine(folder.FullName, "boot.db");
        var dnaPath = Path.Combine(folder.FullName, "OASIS_DNA.json");
        try
        {
            Environment.SetEnvironmentVariable(OASISDNAManager.OASISDNAPathEnvironmentVariable, null);
            var dna = JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "template", "OASIS_DNA.json")))!;
            var storage = dna["OASIS"]!["StorageProviders"]!.AsObject();
            foreach (var list in storage.Select(p => p.Key).Where(k => k.StartsWith("AutoFailOver") || k.StartsWith("AutoLoadBalanceProviders") || k == "AutoReplicationProviders").ToList())
                if (storage[list] is JsonValue value && value.TryGetValue<string>(out _))
                    storage[list] = "SQLLiteDBOASIS";
            storage["SQLLiteDBOASIS"]!["ConnectionString"] = $"Data Source={database};Pooling=False";
            File.WriteAllText(dnaPath, dna.ToJsonString());

            var booted = await OASISBootLoader.BootOASISAsync(dnaPath);
            booted.IsError.Should().BeFalse(booted.Message);
            OASISBootLoader.IsOASISBooted.Should().BeTrue();
            ProviderManager.Instance.CurrentStorageProviderType.Value.Should().Be(ProviderType.SQLLiteDBOASIS);

            var avatarId = Guid.NewGuid();
            var holon = new Holon { Id = Guid.NewGuid(), Name = "Stored through the booted loader" };
            var saved = await HolonManager.Instance.SaveHolonAsync(holon, avatarId, saveChildren: false);
            saved.IsError.Should().BeFalse(saved.Message);
            var loaded = await HolonManager.Instance.LoadHolonAsync(holon.Id, loadChildren: false, recursive: false);
            loaded.IsError.Should().BeFalse(loaded.Message);
            loaded.Result.Name.Should().Be(holon.Name);
            new FileInfo(database).Length.Should().BeGreaterThan(0);

            var shutdown = await OASISBootLoader.ShutdownOASISAsync();
            shutdown.IsError.Should().BeFalse(shutdown.Message);
            OASISBootLoader.IsOASISBooted.Should().BeFalse();
        }
        finally
        {
            if (OASISBootLoader.IsOASISBooted)
                await OASISBootLoader.ShutdownOASISAsync();
            Environment.SetEnvironmentVariable(OASISDNAManager.OASISDNAPathEnvironmentVariable, previousPath);
            folder.Delete(recursive: true);
        }
    }
}
