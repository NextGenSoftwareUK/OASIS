using System.Reflection;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.Providers.LocalFileOASIS;

namespace NextGenSoftware.OASIS.API.ONODE.Core.IntegrationTests;

/// <summary>The shipping LocalFile provider over a throwaway folder, set as the current storage provider.</summary>
internal sealed class LocalFileRig : IDisposable
{
    public string Folder { get; } = Path.Combine(Path.GetTempPath(), "onode-localfile-" + Guid.NewGuid().ToString("N"));
    public OASISDNA Dna { get; } = new();
    public LocalFileOASIS Store { get; private set; } = null!;
    public ProviderManager Providers { get; private set; } = null!;

    public static async Task<LocalFileRig> StartAsync()
    {
        var rig = new LocalFileRig();
        Directory.CreateDirectory(rig.Folder);
        rig.Dna.OASIS.HyperDriveMode = HyperDriveModes.Legacy;
        rig.Dna.OASIS.StorageProviders = new StorageProviderSettings { ProviderMethodCallTimeOutSeconds = 30 };
        rig.Dna.OASIS.Security ??= new SecuritySettings();
        rig.Store = new LocalFileOASIS(storageDirectory: Path.Combine(rig.Folder, "store"));
        var activated = await rig.Store.ActivateProviderAsync();
        Assert.False(activated.IsError, activated.Message);

        rig.Providers = ProviderManager.Instance;
        rig.Providers.OASISDNA = rig.Dna;
        rig.Providers.IsAutoFailOverEnabled = rig.Providers.IsAutoReplicationEnabled = rig.Providers.IsAutoLoadBalanceEnabled = false;
        rig.Providers.UnRegisterProvider(ProviderType.LocalFileOASIS);
        Assert.True(rig.Providers.RegisterProvider(rig.Store));
        Assert.False(rig.Providers.SetAndActivateCurrentStorageProvider(rig.Store).IsError);
        typeof(AvatarManager).GetField("_instance", BindingFlags.NonPublic | BindingFlags.Static)!.SetValue(null, null);
        typeof(ClanManager).GetField("_instance", BindingFlags.NonPublic | BindingFlags.Static)!.SetValue(null, null);
        return rig;
    }

    public void Dispose()
    {
        if (Directory.Exists(Folder)) Directory.Delete(Folder, true);
    }
}
