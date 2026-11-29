using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using Provider=NextGenSoftware.OASIS.API.Providers.CloudflareD1OASIS.CloudflareD1OASIS;

namespace NextGenSoftware.OASIS.API.Providers.CloudflareD1OASIS.IntegrationTests;

[TestClass,DoNotParallelize]
public sealed class D1DeletionCompatibilityTests
{
    [DataTestMethod,DataRow(false),DataRow(true),Timeout(120000)]
    public async Task DefaultRetainsOwnedRecordsAndExplicitPurgeRemovesThem(bool synchronous)
    {
        Assert.AreEqual("true",Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        var fixture=Path.GetFullPath(Environment.GetEnvironmentVariable("OASIS_D1_CI_FIXTURE")!);
        Assert.AreEqual(Path.GetFullPath(Environment.GetEnvironmentVariable("RUNNER_TEMP")!),Path.GetDirectoryName(fixture));
        StringAssert.StartsWith(Path.GetFileName(fixture),"oasis-d1-");
        var api=new Uri(Environment.GetEnvironmentVariable("OASIS_D1_NATIVE_ENDPOINT")!);
        Assert.IsTrue(api.IsLoopback);
        using var provider=Provider.FromLocalExplorer(api,"oasis-ci");
        IOASISStorageProvider contract=provider;
        var activated=synchronous?provider.ActivateProvider():await provider.ActivateProviderAsync();
        Assert.IsFalse(activated.IsError);
        var owner=Guid.NewGuid();
        var avatar=new Avatar{Id=owner,Username="d1-delete-"+owner.ToString("N"),Email=owner.ToString("N")+"@example.invalid",IsActive=true};
        var root=new Holon{Id=Guid.NewGuid(),Name="owned D1 soft parent",CreatedByAvatarId=owner,IsActive=true};
        var child=new Holon{Id=Guid.NewGuid(),Name="owned D1 soft child",CreatedByAvatarId=owner,IsActive=true};
        root.Children.Add(child);
        var avatarSaved=false;var childPurged=false;var rootPurged=false;
        try
        {
            var savedAvatar=synchronous?provider.SaveAvatar(avatar):await provider.SaveAvatarAsync(avatar);
            Assert.IsFalse(savedAvatar.IsError);avatarSaved=true;
            var saved=synchronous?provider.SaveHolon(root):await provider.SaveHolonAsync(root);
            Assert.IsFalse(saved.IsError);
            var selected=synchronous?provider.LoadHolon(child.Id,loadChildren:false):await provider.LoadHolonAsync(child.Id,loadChildren:false);
            Assert.IsFalse(selected.IsError);Assert.IsNotNull(selected.Result);
            var key=selected.Result.ProviderUniqueStorageKey[ProviderType.CloudflareD1OASIS];
            var byKey=synchronous?contract.DeleteHolon(key):await contract.DeleteHolonAsync(key);
            Assert.IsFalse(byKey.IsError);Assert.IsTrue(byKey.IsDeleted);Assert.AreEqual(1,byKey.DeletedCount);
            var tombstone=synchronous?provider.LoadHolon(child.Id,loadChildren:false):await provider.LoadHolonAsync(child.Id,loadChildren:false);
            Assert.IsFalse(tombstone.IsError);Assert.IsNotNull(tombstone.Result);
            Assert.IsTrue(tombstone.Result.IsDeleted);Assert.IsFalse(tombstone.Result.IsActive);
            Assert.AreEqual(child.Name,tombstone.Result.Name);Assert.AreEqual(owner,tombstone.Result.CreatedByAvatarId);
            Assert.IsTrue(tombstone.Result.DeletedDate>DateTime.MinValue);
            var children=synchronous?provider.LoadHolonsForParent(root.Id,loadChildren:false):await provider.LoadHolonsForParentAsync(root.Id,loadChildren:false);
            Assert.IsFalse(children.IsError);Assert.IsTrue(children.Result.All(x=>x.Id!=child.Id));
            using(var fresh=Provider.FromLocalExplorer(api,"oasis-ci")){
                var reopened=synchronous?fresh.ActivateProvider():await fresh.ActivateProviderAsync();Assert.IsFalse(reopened.IsError);
                var retained=synchronous?fresh.LoadHolon(key,loadChildren:false):await fresh.LoadHolonAsync(key,loadChildren:false);
                Assert.IsFalse(retained.IsError);Assert.IsNotNull(retained.Result);
                Assert.AreEqual(child.Id,retained.Result.Id);Assert.IsTrue(retained.Result.IsDeleted);
            }
            var hardChild=synchronous?provider.DeleteHolon(child.Id,softDelete:false):await provider.DeleteHolonAsync(child.Id,softDelete:false);
            Assert.IsFalse(hardChild.IsError);Assert.IsTrue(hardChild.IsDeleted);childPurged=true;
            var absentChild=synchronous?provider.LoadHolon(child.Id,loadChildren:false):await provider.LoadHolonAsync(child.Id,loadChildren:false);
            Assert.IsNull(absentChild.Result);
            var byGuid=synchronous?contract.DeleteHolon(root.Id):await contract.DeleteHolonAsync(root.Id);
            Assert.IsFalse(byGuid.IsError);Assert.IsTrue(byGuid.IsDeleted);Assert.AreEqual(1,byGuid.DeletedCount);
            var retainedRoot=synchronous?provider.LoadHolon(root.Id,loadChildren:false):await provider.LoadHolonAsync(root.Id,loadChildren:false);
            Assert.IsFalse(retainedRoot.IsError);Assert.IsNotNull(retainedRoot.Result);
            Assert.IsTrue(retainedRoot.Result.IsDeleted);Assert.AreEqual(owner,retainedRoot.Result.CreatedByAvatarId);
            var hardRoot=synchronous?provider.DeleteHolon(root.Id,softDelete:false):await provider.DeleteHolonAsync(root.Id,softDelete:false);
            Assert.IsFalse(hardRoot.IsError);Assert.IsTrue(hardRoot.IsDeleted);rootPurged=true;
            var absentRoot=synchronous?provider.LoadHolon(root.Id,loadChildren:false):await provider.LoadHolonAsync(root.Id,loadChildren:false);
            Assert.IsNull(absentRoot.Result);
            await File.WriteAllTextAsync(Path.Combine(fixture,"deletion-"+(synchronous?"sync":"async")+".json"),JsonSerializer.Serialize(new{
                provider="CloudflareD1OASIS",sync=synchronous,defaultGuidRetained=true,defaultKeyRetained=true,
                deletedChildExcluded=true,freshTombstonePersisted=true,explicitHardPurgeAbsent=true,preservedOwner=true,completed=true,
                nativeCoreSuiteReplayed=false}));
        }
        finally
        {
            foreach(var id in new[]{child.Id,root.Id}){
                if(id==child.Id&&childPurged||id==root.Id&&rootPurged)continue;
                var existing=await provider.LoadHolonAsync(id,loadChildren:false);
                if(existing.Result!=null){
                    Assert.AreEqual(owner,existing.Result.CreatedByAvatarId);
                    var cleaned=await provider.DeleteHolonAsync(id,softDelete:false);Assert.IsFalse(cleaned.IsError);
                }
            }
            if(avatarSaved){var cleaned=await provider.DeleteAvatarAsync(owner,softDelete:false);Assert.IsFalse(cleaned.IsError);}
        }
    }
}
