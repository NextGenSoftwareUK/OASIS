using NextGenSoftware.OASIS.API.Core.Configuration;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.Common;
using Moq;

namespace NextGenSoftware.OASIS.API.Core.UnitTests;

/// <summary>Setting names that would make a system record, copies without secrets coming back, and replication targets.</summary>
public sealed partial class PublicStoreAccountRecordTests
{
    public static TheoryData<bool, bool, string, string> ReservedSettings()
    {
        var data = new TheoryData<bool, bool, string, string>();
        foreach (bool sync in new[] { true, false })
            foreach (bool many in new[] { true, false })
            {
                data.Add(sync, many, "Web6ChannelBindingKey", "chat:1");
                data.Add(sync, many, "a2aRecordId", "record");
                data.Add(sync, many, "oasisEntityType", "chatSession");
            }
        return data;
    }

    [Theory]
    [MemberData(nameof(ReservedSettings))]
    public async Task ASettingNameCannotTurnSettingsIntoASystemRecord(bool sync, bool many, string name, string value)
    {
        using var rig = new Rig(HyperDriveModes.V2);
        var holons = new HolonManager(rig.Stores[Main], rig.Dna, rig.Providers);
        var settings = new Dictionary<string, object> { [name] = value };

        OASISResult<bool> saved = sync
            ? many ? holons.SaveSettings(Guid.NewGuid(), "subscription", settings) : holons.SaveSetting(Guid.NewGuid(), "subscription", name, value)
            : many ? await holons.SaveSettingsAsync(Guid.NewGuid(), "subscription", settings)
                : await holons.SaveSettingAsync(Guid.NewGuid(), "subscription", name, value);

        Assert.True(saved.IsError);
        Assert.Equal("SYSTEM_HOLON_WRITE_DENIED", saved.ErrorCode);
        Assert.DoesNotContain(rig.Written, h => h.MetaData.TryGetValue(name, out var written) && written?.ToString() == value);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AnOrdinarySettingIsStillSaved(bool sync)
    {
        using var rig = new Rig(HyperDriveModes.V2);
        var holons = new HolonManager(rig.Stores[Main], rig.Dna, rig.Providers);
        var settings = new Dictionary<string, object> { ["plan"] = "free" };

        OASISResult<bool> saved = sync ? holons.SaveSettings(Guid.NewGuid(), "subscription", settings)
            : await holons.SaveSettingsAsync(Guid.NewGuid(), "subscription", settings);

        Assert.False(saved.IsError, saved.Message);
        Assert.Contains(rig.Written, h => h.MetaData.ContainsKey("plan"));
    }

    [Theory]
    [MemberData(nameof(Paths))]
    public async Task ACopyWithoutSecretsIsNotSavedAsTheAccount(string mode, bool sync)
    {
        using var rig = new Rig(mode);
        IAvatar copy = AccountStoreRecord.WithoutSecrets(Create());

        var saved = await rig.SaveAsync(copy, sync);

        Assert.True(saved.IsError);
        Assert.Equal("AVATAR_COPY_WITHOUT_SECRETS", saved.ErrorCode);
        Assert.Empty(rig.Received[Main]);
    }

    [Theory]
    [MemberData(nameof(Paths))]
    public async Task CredentialsAreNotTakenFromACopyWithoutSecrets(string mode, bool sync)
    {
        Avatar avatar = Create();
        IAvatar copy = AccountStoreRecord.WithoutSecrets(avatar);
        OASISResult<IAvatar> Load() => new(copy) { IsLoaded = true };
        using var rig = new Rig(mode, configure: (store, _) =>
        {
            store.Setup(p => p.LoadAvatar(It.IsAny<Guid>(), It.IsAny<int>())).Returns(() => Load());
            store.Setup(p => p.LoadAvatarAsync(It.IsAny<Guid>(), It.IsAny<int>())).ReturnsAsync(() => Load());
        });
        avatar.Password = null;

        var saved = await rig.SaveAsync(avatar, sync);

        Assert.True(saved.IsError);
        Assert.Equal("AVATAR_COPY_WITHOUT_SECRETS", saved.ErrorCode);
        Assert.Empty(rig.Received[Main]);
    }

    // The main store cannot be read while an outside store answers: the save must not take credentials from that
    // answer, and the account in the private store that takes over stays as it was.
    [Theory]
    [MemberData(nameof(Paths))]
    public async Task AFailedMainReadDoesNotBlankTheStoredPassword(string mode, bool sync)
    {
        const ProviderType Spare = ProviderType.Neo4jOASIS;
        Avatar avatar = Create();
        IAvatar copy = AccountStoreRecord.WithoutSecrets(avatar);
        int outsideReads = 0;
        OASISResult<IAvatar> Failed() => new() { IsError = true, Message = "unavailable" };
        OASISResult<IAvatar> Outsider() { outsideReads++; return new(copy) { IsLoaded = true }; }
        using var rig = new Rig(mode, replicas: new[] { Outside, Spare }, failover: true, configure: (store, type) =>
        {
            Func<OASISResult<IAvatar>> load = type == Outside ? Outsider : Failed;
            store.Setup(p => p.LoadAvatar(It.IsAny<Guid>(), It.IsAny<int>())).Returns(() => load());
            store.Setup(p => p.LoadAvatarAsync(It.IsAny<Guid>(), It.IsAny<int>())).ReturnsAsync(() => load());
        });
        avatar.Password = null;

        var saved = await rig.SaveAsync(avatar, sync);

        Assert.True(saved.IsError);
        Assert.Equal(0, outsideReads);
        Assert.Empty(rig.Received[Main]);
        Assert.Empty(rig.Received[Spare]);
    }

    // With the main store down, the private store after the outside one answers, and the save keeps its secrets.
    [Theory]
    [MemberData(nameof(Paths))]
    public async Task TheStoredPasswordComesFromAPrivateStoreWhenTheMainOneIsDown(string mode, bool sync)
    {
        const ProviderType Spare = ProviderType.Neo4jOASIS;
        Avatar avatar = Create();
        IAvatar stripped = AccountStoreRecord.WithoutSecrets(avatar);
        IAvatar whole = AvatarAuthResponse.DetachForProfile(avatar);
        int outsideReads = 0;
        using var rig = new Rig(mode, replicas: new[] { Outside, Spare }, failover: true, configure: (store, type) =>
        {
            OASISResult<IAvatar> Load() => type == Spare ? new(whole) { IsLoaded = true }
                : type == Outside ? Count() : new() { IsError = true, Message = "unavailable" };
            OASISResult<IAvatar> Count() { outsideReads++; return new(stripped) { IsLoaded = true }; }
            store.Setup(p => p.LoadAvatar(It.IsAny<Guid>(), It.IsAny<int>())).Returns(() => Load());
            store.Setup(p => p.LoadAvatarAsync(It.IsAny<Guid>(), It.IsAny<int>())).ReturnsAsync(() => Load());
        });
        avatar.Password = null;

        var saved = await rig.SaveAsync(avatar, sync);

        Assert.False(saved.IsError, saved.Message);
        Assert.Equal(0, outsideReads);
        Assert.Equal("hash", avatar.Password);
    }

    [Fact]
    public void ASystemRecordIsNotPlannedForAStoreThatIsNotPrivate()
    {
        using var rig = new Rig(HyperDriveModes.V2, replicas: new[] { Outside, ProviderType.Neo4jOASIS }, replicate: true);

        Assert.Equal(new[] { Outside, ProviderType.Neo4jOASIS }, HolonReplicationRoutes.Targets(rig.Providers, Main));
        using (SystemHolonWrites.Enter())
            Assert.Equal(new[] { ProviderType.Neo4jOASIS }, HolonReplicationRoutes.Targets(rig.Providers, Main));
    }
}
