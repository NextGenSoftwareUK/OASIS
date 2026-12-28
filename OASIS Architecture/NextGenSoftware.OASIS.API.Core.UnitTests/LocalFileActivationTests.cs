using System;
using System.IO;
using FluentAssertions;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.Providers.LocalFileOASIS;
using Xunit;

/// <summary>Activating LocalFile through a ProviderManager that has no storage settings used to throw a
/// NullReferenceException instead of activating.</summary>
public sealed class LocalFileActivationTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("oasis-localfile-activation-").FullName;

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    private LocalFileOASIS Store(string name) => new(storageDirectory: Path.Combine(_directory, name));

    private static ProviderManager WithoutSettings()
    {
        var manager = new ProviderManager(null, new OASISDNA());
        manager.OASISDNA = null;
        return manager;
    }

    [Fact]
    public void ActivatesAndDeactivatesWithoutAnySettings()
    {
        var manager = WithoutSettings();
        var store = Store("alone");

        var activated = manager.ActivateProvider(store);

        activated.IsError.Should().BeFalse(activated.Message);
        store.IsProviderActivated.Should().BeTrue();
        manager.DeActivateProvider(store).IsError.Should().BeFalse();
    }

    [Fact]
    public void ActivatesASecondStoreAfterAnother()
    {
        var manager = WithoutSettings();
        manager.ActivateProvider(Store("first")).IsError.Should().BeFalse();
        var second = Store("second");

        var activated = manager.ActivateProvider(second);

        activated.IsError.Should().BeFalse(activated.Message);
        second.IsProviderActivated.Should().BeTrue();
    }

    [Fact]
    public void ReportsAStorageFolderItCannotUse()
    {
        var file = Path.Combine(_directory, "not-a-folder");
        File.WriteAllText(file, "x");

        var activated = WithoutSettings().ActivateProvider(new LocalFileOASIS(storageDirectory: file));

        activated.IsError.Should().BeTrue();
        activated.Message.Should().Contain("cannot read and write its storage directory");
    }
}
