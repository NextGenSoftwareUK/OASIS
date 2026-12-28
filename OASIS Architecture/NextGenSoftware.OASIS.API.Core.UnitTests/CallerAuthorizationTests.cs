using Moq;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.API.Core.UnitTests;

/// <summary>
/// Caller checks the managers apply for every API surface (REST, gRPC, GraphQL, MCP, STAR): who may register which
/// avatar type, who may read a stored file, and who may change a record a manager acts on by id. Each test runs the
/// real AvatarManager or HolonManager over a stubbed storage provider and fails against the code before these checks.
/// </summary>
public sealed class CallerAuthorizationTests
{
    private const string Email = "new.avatar@example.com";
    private const string Username = "newavatar";

    private sealed class World
    {
        public Mock<IOASISStorageProvider> Storage = null!;
        public ProviderManager Providers = null!;
        public OASISDNA Dna = null!;
        public readonly Dictionary<Guid, IHolon> Holons = new();
        public readonly Dictionary<Guid, IAvatar> Avatars = new();
        public readonly List<IAvatar> SavedAvatars = new();

        public AvatarManager Avatar() => new(Storage.Object, Dna, Providers);
        public HolonManager Holon() => new(Storage.Object, Dna, Providers);

        public Guid StoreAvatar(AvatarType type)
        {
            var avatar = new Avatar { Id = Guid.NewGuid(), Username = "stored" + Guid.NewGuid().ToString("N")[..8], Email = "stored@example.com",
                AvatarType = new EnumValue<AvatarType>(type) };
            Avatars[avatar.Id] = avatar;
            return avatar.Id;
        }

        public Holon StoreFile(Guid owner, bool isPublic = false, HolonType type = HolonType.Holon)
        {
            var holon = new Holon { Id = Guid.NewGuid(), Name = "file", HolonType = type, CreatedByAvatarId = owner, IsPublic = isPublic };
            holon.MetaData["data"] = new byte[] { 1, 2, 3 };
            Holons[holon.Id] = holon;
            return holon;
        }
    }

    private static World Build()
    {
        var world = new World();
        var storage = new Mock<IOASISStorageProvider>();
        // Stands for SQLite, which is a private account store.
        storage.As<IPrivateAccountStore>();
        storage.SetupAllProperties();
        storage.Object.ProviderType = new EnumValue<ProviderType>(ProviderType.SQLLiteDBOASIS);
        storage.Object.ProviderCategory = new EnumValue<ProviderCategory>(ProviderCategory.Storage);
        storage.Object.ProviderName = "caller-authorization-test";
        storage.Object.IsProviderActivated = true;
        storage.Setup(p => p.ActivateProvider()).Returns(new OASISResult<bool>(true));
        storage.Setup(p => p.ActivateProviderAsync()).ReturnsAsync(new OASISResult<bool>(true));

        OASISResult<IHolon> LoadHolon(Guid id) => world.Holons.TryGetValue(id, out var h)
            ? new OASISResult<IHolon>(h) { IsLoaded = true }
            : new OASISResult<IHolon> { IsError = true, Message = "No Holon Found.", ErrorCode = OASISResultErrorCodes.RecordNotFound };
        storage.Setup(p => p.LoadHolon(It.IsAny<Guid>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
            .Returns((Guid id, bool a, bool b, int c, bool d, bool e, int v) => LoadHolon(id));
        storage.Setup(p => p.LoadHolonAsync(It.IsAny<Guid>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
            .ReturnsAsync((Guid id, bool a, bool b, int c, bool d, bool e, int v) => LoadHolon(id));

        // Stored files have no child holons.
        storage.Setup(p => p.LoadHolonsForParent(It.IsAny<Guid>(), It.IsAny<HolonType>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
            .Returns(() => new OASISResult<IEnumerable<IHolon>>(new List<IHolon>()) { IsLoaded = true });
        storage.Setup(p => p.LoadHolonsForParentAsync(It.IsAny<Guid>(), It.IsAny<HolonType>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
            .ReturnsAsync(() => new OASISResult<IEnumerable<IHolon>>(new List<IHolon>()) { IsLoaded = true });

        OASISResult<IAvatar> LoadAvatar(Guid id) => world.Avatars.TryGetValue(id, out var a)
            ? new OASISResult<IAvatar>(a) { IsLoaded = true }
            : new OASISResult<IAvatar> { IsError = true, Message = "Avatar not found.", ErrorCode = OASISResultErrorCodes.RecordNotFound };
        storage.Setup(p => p.LoadAvatar(It.IsAny<Guid>(), It.IsAny<int>())).Returns((Guid id, int v) => LoadAvatar(id));
        storage.Setup(p => p.LoadAvatarAsync(It.IsAny<Guid>(), It.IsAny<int>())).ReturnsAsync((Guid id, int v) => LoadAvatar(id));

        storage.Setup(p => p.LoadAvatarByEmail(It.IsAny<string>(), It.IsAny<int>())).Returns(() => new OASISResult<IAvatar>());
        storage.Setup(p => p.LoadAvatarByEmailAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(() => new OASISResult<IAvatar>());
        storage.Setup(p => p.LoadAvatarByUsername(It.IsAny<string>(), It.IsAny<int>())).Returns(() => new OASISResult<IAvatar>());
        storage.Setup(p => p.LoadAvatarByUsernameAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(() => new OASISResult<IAvatar>());
        OASISResult<IAvatar> SaveAvatar(IAvatar a) { world.SavedAvatars.Add(a); return new OASISResult<IAvatar>(a) { IsSaved = true }; }
        storage.Setup(p => p.SaveAvatar(It.IsAny<IAvatar>())).Returns((IAvatar a) => SaveAvatar(a));
        storage.Setup(p => p.SaveAvatarAsync(It.IsAny<IAvatar>())).ReturnsAsync((IAvatar a) => SaveAvatar(a));
        storage.Setup(p => p.SaveAvatarDetail(It.IsAny<IAvatarDetail>())).Returns((IAvatarDetail d) => new OASISResult<IAvatarDetail>(d) { IsSaved = true });
        storage.Setup(p => p.SaveAvatarDetailAsync(It.IsAny<IAvatarDetail>())).ReturnsAsync((IAvatarDetail d) => new OASISResult<IAvatarDetail>(d) { IsSaved = true });

        var dna = new OASISDNA();
        dna.OASIS.HyperDriveMode = HyperDriveModes.V2;
        dna.OASIS.StorageProviders = new StorageProviderSettings { LogSwitchingProviders = false };
        dna.OASIS.Email = new EmailSettings { SendVerificationEmail = false, DisableAllEmails = true };
        var providers = new ProviderManager(null, dna) { IsAutoFailOverEnabled = false, IsAutoLoadBalanceEnabled = false, IsAutoReplicationEnabled = false };
        providers.RegisterProvider(storage.Object);
        providers.SetAndActivateCurrentStorageProvider(storage.Object);

        world.Storage = storage;
        world.Providers = providers;
        world.Dna = dna;
        return world;
    }

    // ---- PB-2: who may register which avatar type ------------------------------------------------------------

    [Theory]
    [InlineData(AvatarType.Wizard, false)]
    [InlineData(AvatarType.System, false)]
    [InlineData(AvatarType.Wizard, true)]
    [InlineData(AvatarType.System, true)]
    public async Task SelfRegistrationCannotCreateAWizardOrSystemAvatar(AvatarType type, bool synchronous)
    {
        var world = Build();

        var result = synchronous
            ? world.Avatar().Register("", "New", "Avatar", Email, "correct horse battery", Username, type, OASISType.OASISAPIREST, suppressVerificationEmail: true)
            : await world.Avatar().RegisterAsync("", "New", "Avatar", Email, "correct horse battery", Username, type, OASISType.OASISAPIREST, suppressVerificationEmail: true);

        Assert.True(result.IsError);
        Assert.Equal(AvatarManager.RegistrationTypeForbiddenErrorCode, result.ErrorCode);
        Assert.Empty(world.SavedAvatars);
    }

    [Fact]
    public async Task SelfRegistrationStillCreatesAUserAvatar()
    {
        var world = Build();

        var result = await world.Avatar().RegisterAsync("", "New", "Avatar", Email, "correct horse battery", Username, AvatarType.User, OASISType.OASISAPIREST, suppressVerificationEmail: true);

        Assert.False(result.IsError, result.Message + " " + result.Exception);
        var saved = Assert.Single(world.SavedAvatars);
        Assert.Equal(AvatarType.User, saved.AvatarType.Value);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TheAdminPathRefusesACallerWhoseStoredRoleIsNotWizard(bool synchronous)
    {
        var world = Build();
        var user = world.StoreAvatar(AvatarType.User);

        var result = synchronous
            ? world.Avatar().RegisterAvatarAsWizard(user, "", "New", "Wizard", Email, "correct horse battery", Username, AvatarType.Wizard, OASISType.OASISAPIREST, suppressVerificationEmail: true)
            : await world.Avatar().RegisterAvatarAsWizardAsync(user, "", "New", "Wizard", Email, "correct horse battery", Username, AvatarType.Wizard, OASISType.OASISAPIREST, suppressVerificationEmail: true);

        Assert.True(result.IsError);
        Assert.Equal(AvatarManager.RegistrationTypeForbiddenErrorCode, result.ErrorCode);
        Assert.Empty(world.SavedAvatars);
    }

    [Fact]
    public async Task TheAdminPathRefusesAWizardIdThatIsNotTheAuthenticatedCaller()
    {
        var world = Build();
        var wizard = world.StoreAvatar(AvatarType.Wizard);
        var previous = OASISRequestContext.CurrentAvatarId;
        try
        {
            OASISRequestContext.CurrentAvatarId = world.StoreAvatar(AvatarType.User);

            var result = await world.Avatar().RegisterAvatarAsWizardAsync(wizard, "", "New", "Wizard", Email, "correct horse battery", Username, AvatarType.Wizard, OASISType.OASISAPIREST, suppressVerificationEmail: true);

            Assert.Equal(AvatarManager.RegistrationTypeForbiddenErrorCode, result.ErrorCode);
            Assert.Empty(world.SavedAvatars);
        }
        finally
        {
            OASISRequestContext.CurrentAvatarId = previous;
        }
    }

    [Fact]
    public async Task AStoredWizardCanRegisterAWizardButNotASystemAvatar()
    {
        var world = Build();
        var wizard = world.StoreAvatar(AvatarType.Wizard);

        var system = await world.Avatar().RegisterAvatarAsWizardAsync(wizard, "", "New", "System", "system.avatar@example.com", "correct horse battery", "newsystem", AvatarType.System, OASISType.OASISAPIREST, suppressVerificationEmail: true);
        var created = await world.Avatar().RegisterAvatarAsWizardAsync(wizard, "", "New", "Wizard", Email, "correct horse battery", Username, AvatarType.Wizard, OASISType.OASISAPIREST, suppressVerificationEmail: true);

        Assert.Equal(AvatarManager.RegistrationTypeForbiddenErrorCode, system.ErrorCode);
        Assert.False(created.IsError, created.Message + " " + created.Exception);
        var saved = Assert.Single(world.SavedAvatars);
        Assert.Equal(AvatarType.Wizard, saved.AvatarType.Value);
    }

    // ---- PB-7: who may read a stored file ----------------------------------------------------------------------

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnotherAvatarCannotReadAPrivateFile(bool synchronous)
    {
        var world = Build();
        var owner = world.StoreAvatar(AvatarType.User);
        var reader = world.StoreAvatar(AvatarType.User);
        var file = world.StoreFile(owner);

        var result = synchronous ? world.Holon().LoadFile(file.Id, reader) : await world.Holon().LoadFileAsync(file.Id, reader);

        Assert.True(result.IsError);
        Assert.Equal(HolonManager.FileReadForbiddenErrorCode, result.ErrorCode);
        Assert.Null(result.Result);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AFileReadWithNoAvatarIsRefused(bool synchronous)
    {
        var world = Build();
        var file = world.StoreFile(world.StoreAvatar(AvatarType.User), isPublic: true);

        var result = synchronous ? world.Holon().LoadFile(file.Id, Guid.Empty) : await world.Holon().LoadFileAsync(file.Id, Guid.Empty);

        Assert.Equal(HolonManager.FileReadForbiddenErrorCode, result.ErrorCode);
        Assert.Null(result.Result);
    }

    public enum Reader { Owner, AnyoneForAPublicFile, Wizard }

    [Theory]
    [InlineData(Reader.Owner, false)]
    [InlineData(Reader.Owner, true)]
    [InlineData(Reader.AnyoneForAPublicFile, false)]
    [InlineData(Reader.AnyoneForAPublicFile, true)]
    [InlineData(Reader.Wizard, false)]
    [InlineData(Reader.Wizard, true)]
    public async Task TheOwnerAPublicFilesReadersAndAWizardCanReadAFile(Reader reader, bool synchronous)
    {
        var world = Build();
        var owner = world.StoreAvatar(AvatarType.User);
        var file = world.StoreFile(owner, isPublic: reader == Reader.AnyoneForAPublicFile);
        var readerId = reader switch
        {
            Reader.Owner => owner,
            Reader.Wizard => world.StoreAvatar(AvatarType.Wizard),
            _ => world.StoreAvatar(AvatarType.User)
        };

        var result = synchronous ? world.Holon().LoadFile(file.Id, readerId) : await world.Holon().LoadFileAsync(file.Id, readerId);

        Assert.False(result.IsError, result.Message + " " + result.Exception);
        Assert.Equal(new byte[] { 1, 2, 3 }, result.Result);
    }

    // ---- PB-7: a chunked file exposes only chunks its own creator stored -----------------------------------------

    private static Holon StoreChunk(World world, Guid owner, params byte[] data)
    {
        var chunk = world.StoreFile(owner);
        chunk.MetaData["data"] = data;
        return chunk;
    }

    [Fact]
    public async Task AReadableFileCannotExposeARecordStoredByAnotherAvatar()
    {
        // A file's chunk list is data its writers control. Reading the chunks as the file's creator let a Wizard's
        // public file (or any file a Wizard created) expose any record named in its list.
        var world = Build();
        var wizard = world.StoreAvatar(AvatarType.Wizard);
        var reader = world.StoreAvatar(AvatarType.User);
        var file = world.StoreFile(wizard, isPublic: true);
        var secret = world.StoreFile(world.StoreAvatar(AvatarType.User));

        var one = await world.Holon().LoadFileChunkAsync(file.Id, secret.Id, reader);
        var all = await world.Holon().LoadFileChunksAsync(file.Id, new[] { secret.Id }, reader);

        Assert.Equal(HolonManager.FileChunkForbiddenErrorCode, one.ErrorCode);
        Assert.Null(one.Result);
        Assert.Equal(HolonManager.FileChunkForbiddenErrorCode, all.ErrorCode);
        Assert.Null(all.Result);
    }

    [Fact]
    public async Task AFileReaderGetsTheChunksTheFilesCreatorStoredInOrder()
    {
        var world = Build();
        var owner = world.StoreAvatar(AvatarType.User);
        var reader = world.StoreAvatar(AvatarType.User);
        var file = world.StoreFile(owner, isPublic: true);
        var first = StoreChunk(world, owner, 1, 2);
        var second = StoreChunk(world, owner, 3);

        var all = await world.Holon().LoadFileChunksAsync(file.Id, new[] { first.Id, second.Id }, reader);
        var one = await world.Holon().LoadFileChunkAsync(file.Id, second.Id, reader);

        Assert.False(all.IsError, all.Message);
        Assert.Equal(new byte[] { 1, 2, 3 }, all.Result);
        Assert.False(one.IsError, one.Message);
        Assert.Equal(new byte[] { 3 }, one.Result);
    }

    [Fact]
    public async Task ChunksOfAFileTheCallerCannotReadAreRefused()
    {
        var world = Build();
        var owner = world.StoreAvatar(AvatarType.User);
        var file = world.StoreFile(owner);
        var chunk = StoreChunk(world, owner, 9);

        var stranger = await world.Holon().LoadFileChunkAsync(file.Id, chunk.Id, world.StoreAvatar(AvatarType.User));
        var anonymous = await world.Holon().LoadFileChunkAsync(file.Id, chunk.Id, Guid.Empty);

        Assert.Equal(HolonManager.FileReadForbiddenErrorCode, stranger.ErrorCode);
        Assert.Null(stranger.Result);
        Assert.Equal(HolonManager.FileReadForbiddenErrorCode, anonymous.ErrorCode);
    }

    [Fact]
    public async Task DeletingAFilesChunksRemovesOnlyRecordsItsCreatorStored()
    {
        var world = Build();
        world.Storage.Setup(p => p.DeleteHolonAsync(It.IsAny<Guid>()))
            .ReturnsAsync((Guid id) => new OASISResult<IHolon>(world.Holons[id]) { IsSaved = true });
        world.Storage.Setup(p => p.DeleteHolon(It.IsAny<Guid>()))
            .Returns((Guid id) => new OASISResult<IHolon>(world.Holons[id]) { IsSaved = true });
        var owner = world.StoreAvatar(AvatarType.User);
        var foreign = world.StoreFile(world.StoreAvatar(AvatarType.User));
        var chunk = StoreChunk(world, owner, 1);

        var refused = await world.Holon().DeleteFileChunkAsync(foreign.Id, owner, owner);

        Assert.Equal(HolonManager.FileChunkForbiddenErrorCode, refused.ErrorCode);
        Assert.DoesNotContain(world.Storage.Invocations, call => call.Method.Name.StartsWith("DeleteHolon"));

        var deleted = await world.Holon().DeleteFileChunkAsync(chunk.Id, owner, owner);

        Assert.False(deleted.IsError, deleted.Message);
        Assert.Contains(world.Storage.Invocations, call => call.Method.Name.StartsWith("DeleteHolon") && Equals(call.Arguments[0], chunk.Id));
        Assert.DoesNotContain(world.Storage.Invocations, call => call.Method.Name.StartsWith("DeleteHolon") && Equals(call.Arguments[0], foreign.Id));
    }

    // ---- PB-6 / PB-10: who may change a record a manager acts on by id -----------------------------------------

    [Fact]
    public async Task AnotherAvatarCannotChangeARecord()
    {
        var world = Build();
        var record = world.StoreFile(world.StoreAvatar(AvatarType.User), type: HolonType.Web4NFT);

        var result = await world.Holon().AuthorizeHolonChangeAsync(record.Id, world.StoreAvatar(AvatarType.User), ProviderType.Default, HolonType.Web4NFT);

        Assert.True(result.IsError);
        Assert.Equal(CallerHolonWrites.ForbiddenCode, result.ErrorCode);
    }

    [Theory]
    [InlineData(HolonType.Web3NFT, null)]
    [InlineData(HolonType.Holon, "NFT.WEB3NFT")]
    [InlineData(HolonType.Holon, "nft.nfttokenaddress")]
    public void AnOrdinaryCallerCannotWriteOrChangeAChainNftRecord(HolonType type, string key)
    {
        var caller = Guid.NewGuid();
        var record = new Holon(type) { Id = Guid.NewGuid(), CreatedByAvatarId = caller };
        if (key != null)
            record.MetaData = new Dictionary<string, object> { [key] = "value" };
        var stored = new OASISResult<IHolon>(record) { IsLoaded = true };

        Assert.True(CallerHolonWrites.ValidateLookup(stored, record.Id, caller).IsError);
        Assert.False(CallerHolonWrites.ValidateLookup(stored, record.Id, caller, callerIsWizard: true).IsError);
    }

    [Fact]
    public async Task AChangeWithNoAvatarIsRefused()
    {
        var world = Build();
        var record = world.StoreFile(world.StoreAvatar(AvatarType.User), type: HolonType.Web4NFT);

        var result = await world.Holon().AuthorizeHolonChangeAsync(record.Id, Guid.Empty, ProviderType.Default, HolonType.Web4NFT);

        Assert.Equal(CallerHolonWrites.ForbiddenCode, result.ErrorCode);
    }

    [Fact]
    public async Task TheOwnerAndAWizardCanChangeARecord()
    {
        var world = Build();
        var owner = world.StoreAvatar(AvatarType.User);
        var record = world.StoreFile(owner, type: HolonType.Web4NFT);

        var byOwner = await world.Holon().AuthorizeHolonChangeAsync(record.Id, owner, ProviderType.Default, HolonType.Web4NFT);
        var byWizard = await world.Holon().AuthorizeHolonChangeAsync(record.Id, world.StoreAvatar(AvatarType.Wizard), ProviderType.Default, HolonType.Web4NFT);

        Assert.False(byOwner.IsError, byOwner.Message);
        Assert.Equal(record.Id, byOwner.Result.Id);
        Assert.False(byWizard.IsError, byWizard.Message);
    }

    [Fact]
    public async Task ARecordOfAnotherTypeOrAMissingRecordIsNotFound()
    {
        var world = Build();
        var owner = world.StoreAvatar(AvatarType.User);
        var note = world.StoreFile(owner, type: HolonType.Holon);

        var wrongType = await world.Holon().AuthorizeHolonChangeAsync(note.Id, owner, ProviderType.Default, HolonType.Web4NFT);
        var missing = await world.Holon().AuthorizeHolonChangeAsync(Guid.NewGuid(), owner, ProviderType.Default, HolonType.Web4NFT);

        Assert.Equal(OASISResultErrorCodes.RecordNotFound, wrongType.ErrorCode);
        Assert.Equal(OASISResultErrorCodes.RecordNotFound, missing.ErrorCode);
    }
}
