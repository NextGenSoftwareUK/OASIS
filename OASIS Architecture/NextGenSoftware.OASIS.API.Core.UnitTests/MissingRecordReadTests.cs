using FluentAssertions;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS;
using NextGenSoftware.OASIS.Common;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.UnitTests;

/// <summary>A record that does not exist yet can be created and read as empty, and a store that cannot be read is an
/// error. Real SQLite database, both HyperDrive modes.</summary>
public sealed class MissingRecordReadTests
{
    [Theory]
    [InlineData(HyperDriveModes.Legacy)]
    [InlineData(HyperDriveModes.V2)]
    public Task TheFirstSystemRecordUpdateCreatesTheRecord(HyperDriveModes mode) => WithStoreAsync(mode, async (holons, provider, _) =>
    {
        var id = Guid.NewGuid();

        var result = await UpdateAsync(holons, id);

        result.IsError.Should().BeFalse(result.Message);
        (await provider.LoadHolonAsync(id)).Result.Should().NotBeNull();
    });

    [Theory]
    [InlineData(HyperDriveModes.Legacy)]
    [InlineData(HyperDriveModes.V2)]
    public Task SettingsNeverSavedReadAsEmpty(HyperDriveModes mode) => WithStoreAsync(mode, async (holons, _, _) =>
    {
        var result = await holons.ReadAllSettingsFromWriteAuthorityAsync(Guid.NewGuid(), "karma");

        result.IsError.Should().BeFalse(result.Message);
        result.Result.Should().BeEmpty();
    });

    [Theory]
    [InlineData(HyperDriveModes.Legacy)]
    [InlineData(HyperDriveModes.V2)]
    public Task AStoreThatCannotBeReadIsAnErrorAndNothingIsWritten(HyperDriveModes mode) => WithStoreAsync(mode, async (holons, _, file) =>
    {
        var junk = Enumerable.Repeat((byte)7, 4096).ToArray();
        File.WriteAllBytes(file, junk);

        var updated = await UpdateAsync(holons, Guid.NewGuid());
        var read = await holons.ReadAllSettingsFromWriteAuthorityAsync(Guid.NewGuid(), "karma");

        updated.IsError.Should().BeTrue();
        read.IsError.Should().BeTrue();
        File.ReadAllBytes(file).Should().Equal(junk);
    });

    private static Task<OASISResult<bool>> UpdateAsync(HolonManager holons, Guid id)
        => holons.UpdateSystemRecordAsync<bool>(id, Guid.NewGuid(), stored =>
            new OASISResult<SystemRecordDecision<bool>>(SystemRecordDecision<bool>.Write(stored ?? new Holon { Id = id, Name = "record" }, true)));

    private static async Task WithStoreAsync(HyperDriveModes mode, Func<HolonManager, SQLLiteDBOASIS, string, Task> verify)
    {
        var folder = Directory.CreateTempSubdirectory("oasis-missing-record-");
        var file = Path.Combine(folder.FullName, "holons.db");
        SQLLiteDBOASIS? provider = null;
        try
        {
            provider = new SQLLiteDBOASIS($"Data Source={file};Pooling=False");
            var activated = await provider.ActivateProviderAsync();
            activated.IsError.Should().BeFalse(activated.Message);
            var dna = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS
            {
                HyperDriveMode = mode,
                StorageProviders = new StorageProviderSettings { LogSwitchingProviders = false }
            } };
            var runtime = new ProviderManager(null, dna) { IsAutoFailOverEnabled = false, IsAutoLoadBalanceEnabled = false, IsAutoReplicationEnabled = false };
            runtime.RegisterProvider(provider);
            runtime.SetAndActivateCurrentStorageProvider(provider).IsError.Should().BeFalse();
            await verify(new HolonManager(provider, dna, runtime), provider, file);
            await provider.DeActivateProviderAsync();
        }
        finally
        {
            (provider as IDisposable)?.Dispose();
            folder.Delete(recursive: true);
        }
    }
}
