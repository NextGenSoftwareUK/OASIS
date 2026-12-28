using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Controllers;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Helpers;
using NextGenSoftware.OASIS.API.Providers.LocalFileOASIS;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

/// <summary>
/// GET api/share/shared-with-me runs the real ShareController over a real HolonManager and a real local file store. It
/// lists the holons other avatars shared with the caller (private ones included, since sharing is what grants the read),
/// and nothing else.
/// </summary>
[Collection("COSMIC hosted global state")]
public sealed class ShareControllerSharedWithMeTests
{
    [Fact]
    public async Task SharedWithMe_ListsPrivateHolonsSharedWithTheCaller_AndNothingElse()
    {
        var folder = Directory.CreateTempSubdirectory("oasis-shared-with-me-");
        try
        {
            var dna = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS { HyperDriveMode = NextGenSoftware.OASIS.API.DNA.HyperDriveModes.Legacy, StorageProviders = new StorageProviderSettings() } };
            var store = new LocalFileOASIS(storageDirectory: folder.FullName);
            Assert.False((await store.ActivateProviderAsync()).IsError);
            var providers = new ProviderManager(null, dna)
                { IsAutoFailOverEnabled = false, IsAutoLoadBalanceEnabled = false, IsAutoReplicationEnabled = false };
            providers.RegisterProvider(store);
            Assert.False(providers.SetAndActivateCurrentStorageProvider(store).IsError);
            var manager = new HolonManager(store, dna, providers);

            var owner = Guid.NewGuid();
            var reader = Guid.NewGuid();
            var shared = new Holon { Id = Guid.NewGuid(), Name = "shared with the reader", IsPublic = false };
            HolonAccess.RecordShares(shared, new[] { reader });
            var sharedWithSomeoneElse = new Holon { Id = Guid.NewGuid(), Name = "shared with another avatar", IsPublic = false };
            HolonAccess.RecordShares(sharedWithSomeoneElse, new[] { Guid.NewGuid() });
            var unshared = new Holon { Id = Guid.NewGuid(), Name = "not shared", IsPublic = false };
            foreach (var holon in new[] { shared, sharedWithSomeoneElse, unshared })
                Assert.False((await manager.SaveHolonAsync(holon, owner)).IsError);

            var controller = new ShareController(manager)
            {
                ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
            };
            controller.Avatar = new NextGenSoftware.OASIS.API.Core.Holons.Avatar { Id = reader, AvatarType = new EnumValue<AvatarType>(AvatarType.User) };

            var result = await controller.SharedWithMe();

            Assert.False(result.IsError, result.Message);
            var listed = Assert.Single(result.Result);
            Assert.Equal(shared.Id, listed.Id);
            Assert.Equal("shared with the reader", listed.Name);
        }
        finally
        {
            folder.Delete(true);
        }
    }
}
