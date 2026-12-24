using System.Reflection;
using Microsoft.AspNetCore.Http;
using Moq;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Grpc;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.GrpcServices;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;
using CoreAvatar = NextGenSoftware.OASIS.API.Core.Holons.Avatar;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

/// <summary>The gRPC data calls save and load for the signed-in avatar, over the real AvatarManager, and never for anyone else.</summary>
[Collection("COSMIC hosted global state")]
public sealed class GrpcDataCallerTests : IDisposable
{
    private static readonly FieldInfo ManagerInstance = typeof(AvatarManager).GetField("_instance", BindingFlags.Static | BindingFlags.NonPublic)!;
    private readonly object? _previous = ManagerInstance.GetValue(null);
    private readonly Dictionary<Guid, IAvatar> _avatars = new();
    private readonly CoreAvatar _caller = NewAvatar("caller");
    private readonly CoreAvatar _other = NewAvatar("other");
    private readonly DataGrpcService _service = new();

    public GrpcDataCallerTests()
    {
        foreach (var avatar in new[] { _caller, _other })
            _avatars[avatar.Id] = avatar;

        var store = new Mock<IOASISStorageProvider>();
        store.SetupAllProperties();
        store.Object.ProviderType = new EnumValue<ProviderType>(ProviderType.SQLLiteDBOASIS);
        store.Object.ProviderCategory = new EnumValue<ProviderCategory>(ProviderCategory.StorageLocal);
        store.Object.ProviderName = "grpc-data-test";
        store.Object.IsProviderActivated = true;
        store.Setup(x => x.ActivateProvider()).Returns(new OASISResult<bool>(true));
        store.Setup(x => x.ActivateProviderAsync()).ReturnsAsync(new OASISResult<bool>(true));
        store.Setup(x => x.LoadAvatar(It.IsAny<Guid>(), It.IsAny<int>())).Returns((Guid id, int v) => Load(id));
        store.Setup(x => x.LoadAvatarAsync(It.IsAny<Guid>(), It.IsAny<int>())).ReturnsAsync((Guid id, int v) => Load(id));
        store.Setup(x => x.SaveAvatar(It.IsAny<IAvatar>())).Returns((IAvatar a) => Save(a));
        store.Setup(x => x.SaveAvatarAsync(It.IsAny<IAvatar>())).ReturnsAsync((IAvatar a) => Save(a));

        var dna = new OASISDNA();
        dna.OASIS.StorageProviders = new StorageProviderSettings { LogSwitchingProviders = false, ActivateProviderTimeOutSeconds = 5, ProviderMethodCallTimeOutSeconds = 10 };
        var providers = new ProviderManager(null, dna) { IsAutoFailOverEnabled = false, IsAutoLoadBalanceEnabled = false, IsAutoReplicationEnabled = false };
        Assert.True(providers.RegisterProvider(store.Object));
        providers.SetAndActivateCurrentStorageProvider(store.Object);
        ManagerInstance.SetValue(null, new AvatarManager(store.Object, dna, providers));
    }

    public void Dispose() => ManagerInstance.SetValue(null, _previous);

    private static CoreAvatar NewAvatar(string name) => new()
    {
        Id = Guid.NewGuid(), Username = name, Email = name + "@example.test", Password = "$2a$11$" + new string('a', 53),
        AvatarType = new EnumValue<AvatarType>(AvatarType.User)
    };

    private OASISResult<IAvatar> Load(Guid id) => _avatars.TryGetValue(id, out var avatar)
        ? new OASISResult<IAvatar>(avatar) { IsLoaded = true } : new OASISResult<IAvatar> { IsError = true, Message = "not found" };

    private OASISResult<IAvatar> Save(IAvatar avatar)
    {
        _avatars[avatar.Id] = avatar;
        return new OASISResult<IAvatar>(avatar) { IsSaved = true };
    }

    private static MessagingCallerOnlyTests.TestCallContext As(IAvatar? caller, string method)
    {
        var http = new DefaultHttpContext();
        if (caller != null) http.Items["Avatar"] = caller;
        return new MessagingCallerOnlyTests.TestCallContext("/oasis.web4.DataService/" + method, http);
    }

    [Fact]
    public async Task Saved_data_is_stored_for_the_caller_and_read_back_only_by_the_caller()
    {
        var saved = await _service.SaveData(new SaveDataGrpcRequest { Key = "colour", Value = "blue" }, As(_caller, "SaveData"));
        var mine = await _service.LoadData(new LoadDataGrpcRequest { Key = "colour" }, As(_caller, "LoadData"));
        var theirs = await _service.LoadData(new LoadDataGrpcRequest { Key = "colour" }, As(_other, "LoadData"));

        Assert.False(saved.IsError, saved.Message);
        Assert.False(mine.IsError, mine.Message);
        Assert.Equal("blue", mine.Value);
        Assert.Equal("blue", _avatars[_caller.Id].MetaData["colour"]);
        Assert.True(theirs.IsError);
        Assert.Contains("No data is saved under the key 'colour'", theirs.Message);
        Assert.False(_avatars[_other.Id].MetaData.ContainsKey("colour"));
    }

    [Fact]
    public async Task Without_a_signed_in_avatar_nothing_is_saved_or_loaded()
    {
        var saved = await _service.SaveData(new SaveDataGrpcRequest { Key = "colour", Value = "blue" }, As(null, "SaveData"));
        var loaded = await _service.LoadData(new LoadDataGrpcRequest { Key = "colour" }, As(null, "LoadData"));

        Assert.True(saved.IsError);
        Assert.Contains("authenticated request avatar", saved.Message, StringComparison.OrdinalIgnoreCase);
        Assert.True(loaded.IsError);
        Assert.Contains("authenticated request avatar", loaded.Message, StringComparison.OrdinalIgnoreCase);
        Assert.All(_avatars.Values, avatar => Assert.False(avatar.MetaData.ContainsKey("colour")));
    }

    [Theory]
    [InlineData("oasis_pending_email")]
    [InlineData("OASIS_session_revoked_before_utc")]
    [InlineData(" oasis_pending_email_token_hash")]
    public async Task A_key_that_oasis_keeps_for_itself_is_refused(string key)
    {
        var saved = await _service.SaveData(new SaveDataGrpcRequest { Key = key, Value = "mine" }, As(_caller, "SaveData"));

        Assert.True(saved.IsError);
        Assert.Contains("is reserved", saved.Message);
        Assert.False(_avatars[_caller.Id].MetaData.ContainsKey(key));
    }
}
