using FluentAssertions;
using Moq;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.API.Core.UnitTests;

/// <summary>Soft-deleted holons are left out of HolonManager's loads unless asked for. The real engines are in DeletedRecordsRealProviderTests.</summary>
public class DeletedHolonTests
{
    private static Holon NewHolon(bool deleted = false) => new()
    {
        Id = Guid.NewGuid(), Name = "holon", CreatedByAvatarId = Guid.NewGuid(), DeletedDate = deleted ? DateTime.UtcNow : DateTime.MinValue
    };

    private static HolonManager Create(bool v2, params Holon[] rows) => Create(v2, null, rows);

    private static HolonManager Create(bool v2, IAvatar? avatar, Holon[] rows)
    {
        var dna = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS {
            HyperDriveMode = v2 ? HyperDriveModes.V2 : HyperDriveModes.Legacy, StorageProviders = new StorageProviderSettings { LogSwitchingProviders = false } } };
        dna.OASIS.SubscriptionConfig.PlanType = "Gold";
        OASISResult<IHolon> Find(Guid id) => rows.FirstOrDefault(row => row.Id == id) is { } row ? new OASISResult<IHolon>(row) { IsLoaded = true }
            : new OASISResult<IHolon> { IsError = true, ErrorCode = OASISResultErrorCodes.RecordNotFound, Message = "Not found" };
        var mock = new Mock<IOASISStorageProvider>();
        mock.SetupAllProperties();
        mock.Object.ProviderType = new EnumValue<ProviderType>(ProviderType.MongoDBOASIS);
        mock.Object.ProviderCategory = new EnumValue<ProviderCategory>(ProviderCategory.Storage);
        mock.Object.ProviderName = "store"; mock.Object.IsProviderActivated = true;
        mock.Setup(provider => provider.ActivateProvider()).Returns(new OASISResult<bool>(true));
        mock.Setup(provider => provider.ActivateProviderAsync()).ReturnsAsync(new OASISResult<bool>(true));
        mock.Setup(provider => provider.LoadHolon(It.IsAny<Guid>(), false, It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
            .Returns((Guid id, bool a, bool b, int c, bool d, bool e, int f) => Find(id));
        mock.Setup(provider => provider.LoadHolonAsync(It.IsAny<Guid>(), false, It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
            .ReturnsAsync((Guid id, bool a, bool b, int c, bool d, bool e, int f) => Find(id));
        mock.Setup(provider => provider.LoadHolonAsync(It.IsAny<string>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
            .ReturnsAsync((string key, bool a, bool b, int c, bool d, bool e, int f) => Find(Guid.Parse(key)));
        OASISResult<IAvatar> FindAvatar(Guid id) => avatar != null && avatar.Id == id ? new OASISResult<IAvatar>(avatar) { IsLoaded = true }
            : new OASISResult<IAvatar> { IsError = true, ErrorCode = OASISResultErrorCodes.RecordNotFound, Message = "Not found" };
        mock.Setup(provider => provider.LoadAvatar(It.IsAny<Guid>(), It.IsAny<int>())).Returns((Guid id, int version) => FindAvatar(id));
        mock.Setup(provider => provider.LoadAvatarAsync(It.IsAny<Guid>(), It.IsAny<int>())).ReturnsAsync((Guid id, int version) => FindAvatar(id));
        var providers = new ProviderManager(null, dna) { IsAutoFailOverEnabled = false, IsAutoLoadBalanceEnabled = false, IsAutoReplicationEnabled = false };
        providers.RegisterProvider(mock.Object);
        providers.SetAndActivateCurrentStorageProvider(mock.Object).IsError.Should().BeFalse();
        return new HolonManager(mock.Object, dna, providers);
    }

    [Theory]
    [InlineData(true)] [InlineData(false)]
    public async Task ALoadByIdHidesADeletedHolonUnlessItIsAskedFor(bool v2)
    {
        var deleted = NewHolon(deleted: true); var live = NewHolon();
        var manager = Create(v2, deleted, live);

        foreach (var hidden in new[] { await manager.LoadHolonAsync(deleted.Id), manager.LoadHolon(deleted.Id), await manager.LoadHolonAsync(deleted.Id, allowMissing: true) })
        {
            hidden.Result.Should().BeNull(); hidden.IsError.Should().BeTrue("a caller that creates what it cannot find must stop here");
            hidden.ErrorCode.Should().Be(DeletedRecords.ErrorCode);
        }
        (await manager.LoadHolonAsync<Holon>(deleted.Id)).ErrorCode.Should().Be(DeletedRecords.ErrorCode);
        (await manager.LoadHolonAsync(Guid.NewGuid(), allowMissing: true)).ErrorCode.Should().Be(OASISResultErrorCodes.RecordNotFound);
        (await manager.LoadHolonAsync(live.Id)).Result.Id.Should().Be(live.Id);

        (await DeletedRecords.ReadAsync(() => manager.LoadHolonAsync(deleted.Id))).Result.IsDeleted.Should().BeTrue();
        DeletedRecords.Read(() => manager.LoadHolon(deleted.Id)).Result.IsDeleted.Should().BeTrue();
        (await manager.LoadHolonAsync(deleted.Id)).Result.Should().BeNull("asking covers one load only");
    }

    [Fact]
    public async Task ALoadByProviderKeyHidesADeletedHolonUnlessItIsAskedFor()
    {
        var deleted = NewHolon(deleted: true); var manager = Create(false, deleted); var key = deleted.Id.ToString();
        var hidden = await manager.LoadHolonAsync(key);
        hidden.Result.Should().BeNull(); hidden.ErrorCode.Should().Be(DeletedRecords.ErrorCode);
        (await DeletedRecords.ReadAsync(() => manager.LoadHolonAsync(key))).Result.IsDeleted.Should().BeTrue();
    }

    [Theory]
    [InlineData(true)] [InlineData(false)]
    public async Task ALoadOfSeveralIdsNamesTheDeletedOnes(bool v2)
    {
        var deleted = NewHolon(deleted: true); var live = NewHolon();
        var manager = Create(v2, deleted, live);

        var loaded = await manager.LoadHolonsByIdsAsync(new[] { deleted.Id, live.Id }, Guid.Empty, systemRead: true);
        loaded.IsError.Should().BeFalse(loaded.Message);
        loaded.Result.Holons.Select(holon => holon.Id).Should().Equal(live.Id); loaded.Result.DeletedIds.Should().Equal(deleted.Id);
        loaded.Result.MissingIds.Should().BeEmpty(); loaded.Result.RefusedIds.Should().BeEmpty();

        var all = await DeletedRecords.ReadAsync(() => manager.LoadHolonsByIdsAsync(new[] { deleted.Id, live.Id }, Guid.Empty, systemRead: true));
        all.Result.Holons.Select(holon => holon.Id).Should().Equal(deleted.Id, live.Id); all.Result.DeletedIds.Should().BeEmpty();

        // Someone who may not see the holon is not told that it is deleted.
        var stranger = await manager.LoadHolonsByIdsAsync(new[] { deleted.Id }, Guid.NewGuid());
        stranger.Result.RefusedIds.Should().Equal(deleted.Id); stranger.Result.DeletedIds.Should().BeEmpty();
    }

    [Fact]
    public void DeletedChildrenAreTakenOutAtEveryDepthAndLiveOnesStay()
    {
        var root = NewHolon(); var child = NewHolon(); var gone = NewHolon(deleted: true); var deep = NewHolon(); var deepGone = NewHolon(deleted: true);
        child.Children = new List<IHolon> { deep, deepGone }; root.Children = new List<IHolon> { gone, child };

        DeletedRecords.HideChildren(new[] { root });

        root.Children.Should().Equal(child); child.Children.Should().Equal(deep);
    }

    [Fact]
    public void AListLosesItsDeletedRecordsAndCountsWhatIsLeft()
    {
        var live = NewHolon();
        var list = new OASISResult<IEnumerable<IHolon>>(new IHolon[] { NewHolon(deleted: true), live }) { LoadedCount = 2 };
        var hidden = DeletedRecords.HideFromList(list);
        hidden.IsError.Should().BeFalse(); hidden.Result.Should().Equal(live); hidden.LoadedCount.Should().Be(1);
        DeletedRecords.HideFromList(new OASISResult<IEnumerable<IHolon>>(new IHolon[] { NewHolon(deleted: true) })).Result.Should().BeEmpty();
    }

    [Fact]
    public async Task AReaderOfSomeFieldsOnlyStillGetsTheDeletedMark()
    {
        var reader = Guid.NewGuid(); var deleted = NewHolon(deleted: true);
        deleted.MetaData["colour"] = "blue";
        deleted.MetaData[HolonPermissions.MetadataKey] = HolonPermissionSet.Empty
            .With(set => set.SetField(HolonPermissionSet.Public, "metadata.colour", HolonPermission.Read)).Encode().Result;
        var shown = await Create(true).ProjectForAvatarAsync(deleted, reader);
        shown.Should().NotBeNull().And.NotBeSameAs(deleted); shown.IsDeleted.Should().BeTrue();
    }

    [Theory]
    [InlineData(true)] [InlineData(false)]
    public async Task ADeletedParentPassesOnNoPermission(bool useAsync)
    {
        var reader = Guid.NewGuid(); var grandparent = NewHolon(); var parent = NewHolon(); var child = NewHolon();
        child.ParentHolonId = parent.Id; parent.ParentHolonId = grandparent.Id;
        foreach (var ancestor in new[] { grandparent, parent })
            ancestor.MetaData[HolonPermissions.MetadataKey] = HolonPermissionSet.Empty
                .With(set => set.SetInherit(reader.ToString(), HolonPermission.Read)).Encode().Result;
        async Task<bool> CanRead()
        {
            IHolon? Find(Guid id) => id == parent.Id ? parent : id == grandparent.Id ? grandparent : null;
            var access = new HolonAccessResolver(reader);
            if (useAsync) await access.PrimeAsync(new[] { child }, id => Task.FromResult(Find(id)!), _ => Task.FromResult(Enumerable.Empty<IHolon>()));
            else access.Prime(new[] { child }, id => Find(id)!, _ => Enumerable.Empty<IHolon>());
            return access.Resolve(child).CanSee;
        }

        (await CanRead()).Should().BeTrue();
        parent.DeletedDate = DateTime.UtcNow;
        (await CanRead()).Should().BeFalse("nothing is inherited from a deleted parent or through it");
    }

    [Theory]
    [InlineData(true)] [InlineData(false)]
    public async Task ADeletedGroupHasNoMembers(bool useAsync)
    {
        var reader = Guid.NewGuid(); var group = NewHolon(); var shared = NewHolon();
        group.CustomHolonType = HolonGroup.CustomType;
        HolonGroup.SetMembers(group, new[] { reader }).IsError.Should().BeFalse();
        shared.MetaData[HolonPermissions.MetadataKey] = HolonPermissionSet.Empty
            .With(set => set.SetGrant(group.Id.ToString(), HolonPermission.Read)).Encode().Result;
        IEnumerable<IHolon> GroupsOf(Guid member) => member == reader ? new IHolon[] { group } : Array.Empty<IHolon>();
        async Task<bool> CanRead()
        {
            var access = new HolonAccessResolver(reader);
            if (useAsync) await access.PrimeAsync(new[] { shared }, _ => Task.FromResult<IHolon>(null!), member => Task.FromResult(GroupsOf(member)));
            else access.Prime(new[] { shared }, _ => null!, GroupsOf);
            return access.Resolve(shared).CanSee;
        }

        (await CanRead()).Should().BeTrue(); HolonAccessResolver.GroupsOf(reader, GroupsOf).Should().Equal(group.Id);
        group.DeletedDate = DateTime.UtcNow;
        (await CanRead()).Should().BeFalse(); HolonAccessResolver.GroupsOf(reader, GroupsOf).Should().BeEmpty();
    }

    [Theory]
    [InlineData(true)] [InlineData(false)]
    public async Task ADeletedWizardIsNoLongerAWizard(bool v2)
    {
        var wizard = new Avatar { Id = Guid.NewGuid(), AvatarType = new EnumValue<AvatarType>(AvatarType.Wizard) };
        var manager = Create(v2, wizard, Array.Empty<Holon>());
        (await manager.IsAvatarWizardAsync(wizard.Id)).Should().BeTrue(); manager.IsAvatarWizard(wizard.Id).Should().BeTrue();
        (await manager.LoadStoredAvatarAsync(wizard.Id)).Result.Id.Should().Be(wizard.Id);

        wizard.DeletedDate = DateTime.UtcNow;
        (await manager.IsAvatarWizardAsync(wizard.Id)).Should().BeFalse(); manager.IsAvatarWizard(wizard.Id).Should().BeFalse();
        DeletedRecords.Read(() => manager.IsAvatarWizard(wizard.Id)).Should().BeFalse("asking for deleted records gives no rights back");
        var stored = await manager.LoadStoredAvatarAsync(wizard.Id);
        stored.IsError.Should().BeTrue(); stored.Result.Should().BeNull();
    }

    [Fact]
    public async Task AskingEndsWithTheLoadEvenWhenItFails()
    {
        await FluentActions.Awaiting(() => DeletedRecords.ReadAsync<int>(async () => { await Task.Yield(); throw new IOException(); })).Should().ThrowAsync<IOException>();
        FluentActions.Invoking(() => DeletedRecords.Read<int>(() => throw new IOException())).Should().Throw<IOException>();
        DeletedRecords.AreIncluded.Should().BeFalse();
    }
}

/// <summary>A deleted account is left out of AvatarManager's loads and answers every sign-in route like an account that does not exist.</summary>
public class DeletedAvatarTests
{
    private const string Ip = "127.0.0.1";
    private static void Delete(PasswordResetRig rig) => rig.Edit(avatar => { avatar.DeletedDate = DateTime.UtcNow; avatar.DeletedByAvatarId = avatar.Id; });

    [Fact]
    public async Task EveryLoadHidesADeletedAvatarUnlessItIsAskedFor()
    {
        var rig = new PasswordResetRig(); var manager = rig.Manager; Delete(rig);
        var loads = new Func<Task<OASISResult<IAvatar>>>[]
        {
            () => manager.LoadAvatarAsync(rig.AvatarId), () => Task.FromResult(manager.LoadAvatar(rig.AvatarId)),
            () => manager.LoadAvatarAsync("holder"), () => Task.FromResult(manager.LoadAvatar("holder")),
            () => manager.LoadAvatarByEmailAsync(PasswordResetRig.Email), () => Task.FromResult(manager.LoadAvatarByEmail(PasswordResetRig.Email)),
            () => Task.FromResult(manager.LoadAvatarByProviderKeyForProvider("holder"))
        };
        foreach (var load in loads)
        {
            var hidden = await load();
            Assert.True(hidden.IsError); Assert.Null(hidden.Result); Assert.Equal(DeletedRecords.ErrorCode, hidden.ErrorCode);
            Assert.True((await DeletedRecords.ReadAsync(load)).Result.IsDeleted);
        }
        Assert.Empty((await manager.LoadAllAvatarsAsync()).Result); Assert.Empty(manager.LoadAllAvatars().Result);
        Assert.Single((await DeletedRecords.ReadAsync(() => manager.LoadAllAvatarsAsync())).Result);
    }

    [Theory]
    [InlineData(true)] [InlineData(false)]
    public async Task SignInAnswersADeletedAccountExactlyLikeAWrongPassword(bool useAsync)
    {
        var rig = new PasswordResetRig();
        Task<OASISResult<IAvatar>> SignIn(string name, string password) => useAsync ? rig.Manager.AuthenticateAsync(name, password, Ip) : Task.FromResult(rig.Manager.Authenticate(name, password, Ip));
        var wrong = await SignIn("holder", "not-the-password");
        Delete(rig);
        foreach (var name in new[] { "holder", PasswordResetRig.Email })
            foreach (var password in new[] { PasswordResetRig.Password, "not-the-password" })
            {
                var refused = await SignIn(name, password);
                Assert.True(refused.IsError); Assert.Null(refused.Result);
                Assert.Equal((wrong.Message, wrong.ErrorCode, wrong.DetailedMessage, wrong.IsWarning), (refused.Message, refused.ErrorCode, refused.DetailedMessage, refused.IsWarning));
            }
        Assert.Equal(0, rig.StoredSaves);
    }

    [Fact]
    public async Task ADeletedAccountGetsNoNewSession()
    {
        var rig = new PasswordResetRig();
        var signedIn = await rig.Manager.AuthenticateAsync("holder", PasswordResetRig.Password, Ip);
        Assert.False(signedIn.IsError, signedIn.Message);
        var unknown = rig.Manager.RefreshToken("nobody-holds-this", Ip);
        Delete(rig); var saves = rig.StoredSaves;

        var refreshed = rig.Manager.RefreshToken(signedIn.Result.RefreshToken, Ip);
        Assert.True(refreshed.IsError); Assert.Null(refreshed.Result); Assert.Equal(unknown.Message, refreshed.Message);
        var issued = await rig.Manager.IssueSessionAsync(rig.AvatarId, Ip);
        Assert.True(issued.IsError); Assert.Equal((await rig.Manager.IssueSessionAsync(Guid.NewGuid(), Ip)).Message, issued.Message);
        Assert.Equal(saves, rig.StoredSaves);
    }

    /// <summary>Holds even where the deleted record itself was asked for, so it does not rest on the load hiding it.</summary>
    [Fact]
    public async Task ADeletedAccountHasNoDidSignIn()
    {
        var rig = new PasswordResetRig(); rig.Manager.OASISDNA.OASIS.Security.DIDEnabled = true;
        Task<OASISResult<IAvatar>> SignIn(Guid id) => DeletedRecords.ReadAsync(() => rig.Manager.AuthenticateWithDIDAsync("did:oasis:" + id, "challenge", "00", Ip));
        var live = await SignIn(rig.AvatarId); var unknown = await SignIn(Guid.NewGuid());
        Assert.NotEqual(unknown.Message, live.Message);
        Delete(rig);

        var refused = await SignIn(rig.AvatarId);
        Assert.True(refused.IsError); Assert.Null(refused.Result); Assert.Equal(unknown.Message, refused.Message);
        Assert.Equal(0, rig.StoredSaves);
    }

    [Theory]
    [InlineData(true)] [InlineData(false)]
    public async Task ADeletedAccountCannotResetItsPassword(bool useAsync)
    {
        var rig = new PasswordResetRig();
        var token = await rig.RequestTokenAsync();
        Delete(rig);

        Assert.Equal(PasswordResetRig.InvalidTokenMessage, (await rig.ResetAsync(useAsync, token, null, "a-new-password-2")).Message);
        Assert.True(rig.Manager.ValidateResetToken(token).IsError); Assert.True(rig.StoredPasswordIs(PasswordResetRig.Password));

        rig.Edit(avatar => { avatar.ResetToken = null; avatar.ResetTokenExpires = null; });
        using var log = PasswordResetRig.CaptureErrors();
        var forgot = await rig.ForgotAsync(useAsync);
        Assert.False(forgot.IsError); Assert.Single(rig.Mails); Assert.Null(rig.Stored.ResetToken);
        Assert.DoesNotContain(log.Lines, line => line.StartsWith("Forgot password", StringComparison.Ordinal));
    }

    [Fact]
    public async Task VerifyingDoesNotReactivateADeletedAccount()
    {
        var rig = new PasswordResetRig();
        rig.Edit(avatar => { avatar.VerificationToken = "verify-me"; avatar.Verified = null; avatar.IsActive = false; });
        Delete(rig);
        var verified = rig.Manager.VerifyEmail("verify-me");
        Assert.True(verified.IsError); Assert.False(verified.Result);
        Assert.True((await rig.Manager.VerifyAvatarAsync(rig.AvatarId, ProviderType.Default)).IsError);
        Assert.False(rig.Stored.IsActive); Assert.Null(rig.Stored.Verified);
    }

    [Fact]
    public void ADeletedAccountsEmailAndUsernameStayTaken()
    {
        var rig = new PasswordResetRig(); Delete(rig);
        Assert.True(rig.Manager.CheckIfEmailIsAlreadyInUse(PasswordResetRig.Email, sendMail: false).Result);
        Assert.True(rig.Manager.CheckIfUsernameIsAlreadyInUse("holder").Result);
        Assert.False(rig.Manager.CheckIfUsernameIsAlreadyInUse("someone-new").Result);
    }

    [Fact]
    public async Task SavingADeletedAccountKeepsItsPassword()
    {
        var rig = new PasswordResetRig(); Delete(rig);
        var avatar = (await DeletedRecords.ReadAsync(() => rig.Manager.LoadAvatarAsync(rig.AvatarId))).Result;
        Assert.Null(avatar.Password);
        avatar.FirstName = "Changed";
        var saved = await rig.Manager.SaveAvatarAsync(avatar);
        Assert.False(saved.IsError, saved.Message);
        Assert.Equal("Changed", rig.Stored.FirstName); Assert.True(rig.StoredPasswordIs(PasswordResetRig.Password)); Assert.True(rig.Stored.IsDeleted);
    }
}
