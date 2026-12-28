using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using Xunit;
using Boot = NextGenSoftware.OASIS.OASISBootLoader.OASISBootLoader;

/// <summary>A HyperDrive V2 node whose only store is LocalFile, the main store of older installs without MongoDB.</summary>
[Collection("sqlite-only-boot")]
public sealed class LocalFileMainStoreTests
{
    private const string LocalFile = "LocalFileOASIS";

    [Fact]
    [Trait("Category", "LocalFileMain")]
    public async Task SignsUpSignsInSavesLoadsListsAndDeletes()
    {
        var folder = Directory.CreateTempSubdirectory("oasis-localfile-main-").FullName;
        try
        {
            var path = Path.Combine(folder, "OASIS_DNA.json");
            File.WriteAllText(path, LocalFileDna(folder));

            var boot = await Boot.BootOASISAsync(path);
            Assert.False(boot.IsError, boot.Message);
            Assert.True(boot.Result, boot.Message);
            Assert.Equal(ProviderType.LocalFileOASIS, ProviderManager.Instance.CurrentStorageProviderType.Value);

            var avatars = AvatarManager.Instance;
            const string email = "local-file@example.test";
            const string password = "Local-File-Test-1!";

            var registered = await avatars.RegisterAsync("Mr", "Local", "File", email, password, "localfile",
                AvatarType.User, OASISType.OASISAPIREST);
            Assert.False(registered.IsError, registered.Message);
            var id = registered.Result.Id;

            var stored = await avatars.LoadAvatarAsync(id, hideAuthDetails: false);
            Assert.False(stored.IsError, stored.Message);
            var verified = avatars.VerifyEmail(stored.Result.VerificationToken);
            Assert.False(verified.IsError, verified.Message);

            var signedIn = await avatars.AuthenticateAsync(email, password, "127.0.0.1");
            Assert.False(signedIn.IsError, signedIn.Message);
            Assert.Equal(id, signedIn.Result.Id);

            var all = await avatars.LoadAllAvatarsAsync();
            Assert.False(all.IsError, all.Message);
            Assert.Contains(all.Result, a => a.Id == id);

            var holons = HolonManager.Instance;
            var saved = await holons.SaveHolonAsync(new Holon { Name = "kept" }, id);
            Assert.False(saved.IsError, saved.Message);
            var loaded = await holons.LoadHolonAsync(saved.Result.Id, loadChildren: false);
            Assert.False(loaded.IsError, loaded.Message);
            Assert.Equal("kept", loaded.Result.Name);

            var listed = await holons.LoadAllHolonsAsync(avatarId: id);
            Assert.False(listed.IsError, listed.Message);
            Assert.Contains(listed.Result, h => h.Id == saved.Result.Id);

            var deleted = await holons.DeleteHolonAsync(saved.Result.Id, id, softDelete: false);
            Assert.False(deleted.IsError, deleted.Message);
            Assert.Null((await holons.LoadHolonAsync(saved.Result.Id, loadChildren: false, allowMissing: true)).Result);

            var removed = await avatars.DeleteAvatarAsync(id);
            Assert.False(removed.IsError, removed.Message);
        }
        finally
        {
            await Boot.ShutdownOASISAsync();
            Directory.Delete(folder, recursive: true);
        }
    }

    // The shipped default DNA with only the settings a single local store needs changed.
    private static string LocalFileDna(string folder)
    {
        var dna = JObject.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "OASIS_DNA.json")));
        var oasis = (JObject)dna["OASIS"]!;
        oasis["HyperDriveMode"] = HyperDriveModes.V2;
        oasis["Email"]!["DisableAllEmails"] = true;

        var hyperDrive = (JObject)oasis["OASISHyperDriveConfig"]!;
        hyperDrive["IsEnabled"] = true;
        hyperDrive["AutoFailoverEnabled"] = true;
        hyperDrive["AutoFailoverProviders"] = new JArray(LocalFile);
        hyperDrive["AutoLoadBalancingEnabled"] = true;
        hyperDrive["LoadBalancingProviders"] = new JArray(LocalFile);
        hyperDrive["AutoReplicationEnabled"] = false;
        hyperDrive["AutoReplicationProviders"] = new JArray();

        var storage = (JObject)oasis["StorageProviders"]!;
        storage["AutoReplicationEnabled"] = false;
        storage["AutoReplicationProviders"] = "";
        foreach (var list in new[] { "AutoFailOverProviders", "AutoLoadBalanceProviders", "AutoFailOverLocalProviders",
            "AutoFailOverProvidersForAvatarLogin", "AutoFailOverProvidersForCheckIfEmailAlreadyInUse",
            "AutoFailOverProvidersForCheckIfUsernameAlreadyInUse", "AutoFailOverProvidersForCheckIfOASISSystemAccountExists" })
            storage[list] = LocalFile;
        storage[LocalFile]!["StorageDirectory"] = Path.Combine(folder, "store");

        return dna.ToString();
    }
}
