using System.Reflection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.ONODE.Core.UnitTests;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Controllers;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

/// <summary>
/// The key-record routes work only on the signed-in avatar's own records, the key-to-avatar-id lookups are for Wizards,
/// and the wallet token routes answer a missing body with 400. The key-record tests run the controller over an in-memory
/// store installed as the HolonManager the controller uses by default.
/// </summary>
[Collection("COSMIC hosted global state")]
public sealed class KeyRecordAndTokenRouteTests : IDisposable
{
    private static readonly FieldInfo HolonManagerInstance = typeof(HolonManager).GetField("_instance", BindingFlags.Static | BindingFlags.NonPublic)!;
    private readonly object? _previousHolonManager = HolonManagerInstance.GetValue(null);
    private readonly NFTTestWorld _world = new();

    public KeyRecordAndTokenRouteTests() => HolonManagerInstance.SetValue(null, new HolonManager(_world.Provider, _world.Dna));

    public void Dispose()
    {
        HolonManagerInstance.SetValue(null, _previousHolonManager);
        _world.Dispose();
    }

    private static T SignedIn<T>(T controller, Guid avatarId, AvatarType type = AvatarType.User) where T : ControllerBase
    {
        var http = new DefaultHttpContext();
        http.Items["Avatar"] = new global::NextGenSoftware.OASIS.API.Core.Holons.Avatar { Id = avatarId, Username = "caller", AvatarType = new EnumValue<AvatarType>(type) };
        controller.ControllerContext = new ControllerContext { HttpContext = http };
        return controller;
    }

    private static Dictionary<string, object> KeyRecord(string type) => new() { ["oasisKeyRecord"] = true, ["keyType"] = type };

    [Fact]
    public async Task A_record_another_avatar_planted_under_you_is_not_listed_or_counted()
    {
        var avatar = Guid.NewGuid();
        var planter = Guid.NewGuid();
        _world.Seed(planter, HolonType.Holon, avatar, KeyRecord("planted"));
        var own = _world.Seed(avatar, HolonType.Holon, avatar, KeyRecord("own"));
        var controller = SignedIn(new KeysController(), avatar);

        var listed = await controller.GetAllKeysForAvatar();
        var stats = await controller.GetKeyStats();

        Assert.False(listed.IsError, listed.Message);
        Assert.Equal(new[] { own.Id }, listed.Result.Select(k => k.Id));
        Assert.False(stats.IsError, stats.Message);
        Assert.Equal(1, Convert.ToInt32(stats.Result["totalKeys"]));
    }

    [Fact]
    public async Task Deleting_or_updating_a_holon_that_is_not_your_key_record_changes_nothing()
    {
        var avatar = Guid.NewGuid();
        var planter = Guid.NewGuid();
        var planted = _world.Seed(planter, HolonType.Holon, avatar, KeyRecord("planted"));
        var plain = _world.Seed(planter, HolonType.Holon, avatar);
        string plantedBefore = _world.Snapshot(planted.Id);
        string plainBefore = _world.Snapshot(plain.Id);
        var controller = SignedIn(new KeysController(), avatar);

        var deletePlanted = await controller.DeleteKey(planted.Id);
        var deletePlain = await controller.DeleteKey(plain.Id);
        var updatePlain = await controller.UpdateKey(plain.Id, new UpdateKeyRequest { Name = "renamed", Type = "x" });

        Assert.True(deletePlanted.IsError);
        Assert.True(deletePlain.IsError);
        Assert.True(updatePlain.IsError);
        Assert.Equal(deletePlanted.Message, deletePlain.Message);
        Assert.Equal(plantedBefore, _world.Snapshot(planted.Id));
        Assert.Equal(plainBefore, _world.Snapshot(plain.Id));
        Assert.Equal(0, _world.Deletes);
    }

    [Fact]
    public async Task A_wizard_cannot_change_or_delete_another_avatars_key_record()
    {
        var owner = Guid.NewGuid();
        var wizard = _world.NewWizard();
        var record = _world.Seed(owner, HolonType.Holon, owner, KeyRecord("owner's"));
        string before = _world.Snapshot(record.Id);
        var controller = SignedIn(new KeysController(), wizard, AvatarType.Wizard);

        var update = await controller.UpdateKey(record.Id, new UpdateKeyRequest { Name = "taken", Type = "x" });
        var delete = await controller.DeleteKey(record.Id);

        Assert.True(update.IsError);
        Assert.True(delete.IsError);
        Assert.Equal(before, _world.Snapshot(record.Id));
    }

    [Theory]
    [InlineData(nameof(KeysController.GetAvatarIdForProviderPublicKey))]
    [InlineData(nameof(KeysController.GetAvatarIdForProviderUniqueStorageKey))]
    public void A_key_to_avatar_id_lookup_is_refused_for_a_non_wizard(string action)
    {
        // The key manager reads the in-memory store, so nothing here reaches a configured node.
        var controller = SignedIn(new KeysController(new KeyManager(_world.Provider, _world.Dna)), Guid.NewGuid());

        var result = (NextGenSoftware.OASIS.Common.OASISResult<Guid>)typeof(KeysController).GetMethod(action)!.Invoke(controller, new object[] { "some-key" })!;

        Assert.True(result.IsError);
        Assert.Equal(Guid.Empty, result.Result);
        Assert.Equal(StatusCodes.Status403Forbidden, controller.Response.StatusCode);
    }

    [Fact]
    public async Task A_missing_token_request_body_answers_400()
    {
        var caller = Guid.NewGuid();
        var controller = SignedIn(new WalletTokenController(), caller);

        var burn = await controller.BurnToken(null!);
        Assert.True(burn.IsError);
        Assert.Equal(StatusCodes.Status400BadRequest, controller.Response.StatusCode);

        controller = SignedIn(new WalletTokenController(), caller);
        var lockResult = await controller.LockToken(null!);
        Assert.True(lockResult.IsError);
        Assert.Equal(StatusCodes.Status400BadRequest, controller.Response.StatusCode);

        controller = SignedIn(new WalletTokenController(), caller);
        var unlock = await controller.UnlockToken(null!);
        Assert.True(unlock.IsError);
        Assert.Equal(StatusCodes.Status400BadRequest, controller.Response.StatusCode);

        controller = SignedIn(new WalletTokenController(), caller);
        var create = await controller.CreateToken(null!);
        Assert.True(create.IsError);
        Assert.Equal(StatusCodes.Status400BadRequest, controller.Response.StatusCode);
    }

    [Fact]
    public void Describing_an_nft_provider_needs_a_signed_in_avatar()
    {
        var method = typeof(NftController).GetMethod(nameof(NftController.GetNFTProviderFromProviderType))!;

        Assert.NotNull(method.GetCustomAttributes().FirstOrDefault(a => a.GetType().Name == "AuthorizeAttribute"));
    }
}
