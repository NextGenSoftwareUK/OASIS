using System.Reflection;
using System.Text.Json;
using Moq;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.UnitTests;

/// <summary>An account its owner deleted names itself as the deleter. Loading it and writing it out reads the store a
/// bounded number of times.</summary>
public sealed class SelfDeletedAccountLoadTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task LoadingAnAccountItsOwnerDeletedEnds(bool useAsync)
    {
        var id = Guid.NewGuid();
        int loads = 0;
        var store = new Mock<IOASISStorageProvider>();
        store.SetupAllProperties();
        store.Object.ProviderType = new EnumValue<ProviderType>(ProviderType.MongoDBOASIS);
        store.Object.ProviderCategory = new EnumValue<ProviderCategory>(ProviderCategory.StorageAndNetwork);
        store.Object.ProviderName = "self-deleted";
        store.Object.IsProviderActivated = true;
        store.Setup(p => p.ActivateProvider()).Returns(new OASISResult<bool>(true));
        store.Setup(p => p.ActivateProviderAsync()).ReturnsAsync(new OASISResult<bool>(true));
        OASISResult<IAvatar> Load()
        {
            if (++loads % 100 == 0) Console.Error.WriteLine($"loads {loads}");
            return new OASISResult<IAvatar>(new Avatar
            {
                Id = id, Username = "made-up", Email = "made-up@example.test", DeletedDate = DateTime.UtcNow, DeletedByAvatarId = id,
                AvatarType = new EnumValue<AvatarType>(AvatarType.User)
            }) { IsLoaded = true };
        }
        store.Setup(p => p.LoadAvatar(It.IsAny<Guid>(), It.IsAny<int>())).Returns(() => Load());
        store.Setup(p => p.LoadAvatarAsync(It.IsAny<Guid>(), It.IsAny<int>())).ReturnsAsync(() => Load());
        var dna = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS
        {
            HyperDriveMode = HyperDriveModes.V2,
            StorageProviders = new StorageProviderSettings { LogSwitchingProviders = false },
            Security = new SecuritySettings()
        } };
        var providers = new ProviderManager(null, dna) { IsAutoFailOverEnabled = false, IsAutoLoadBalanceEnabled = false, IsAutoReplicationEnabled = false };
        providers.RegisterProvider(store.Object);
        Assert.False(providers.SetAndActivateCurrentStorageProvider(store.Object).IsError);
        var avatars = new AvatarManager(store.Object, dna, providers);
        var shared = typeof(AvatarManager).GetField("_instance", BindingFlags.NonPublic | BindingFlags.Static)!;
        var before = shared.GetValue(null);
        shared.SetValue(null, avatars);
        try
        {
            var loaded = useAsync ? await avatars.LoadAvatarAsync(id) : avatars.LoadAvatar(id);
            Console.Error.WriteLine($"after load: loads {loads}, error {loaded.IsError}, result {loaded.Result != null}");
            if (loaded.Result != null)
                JsonSerializer.Serialize((Avatar)loaded.Result);
            Console.Error.WriteLine($"after write: loads {loads}");
            Assert.True(loads <= 3, $"the store was read {loads} times");
        }
        finally
        {
            shared.SetValue(null, before);
        }
    }
}
