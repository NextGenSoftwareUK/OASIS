using NextGenSoftware.OASIS.API.Core.Objects.NFT;
using Moq;
using Newtonsoft.Json;
using NextGenSoftware.OASIS.API.Core;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.ONODE.Core.Managers;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.API.ONODE.Core.UnitTests;

/// <summary>
/// A throwaway in-memory storage provider for NFTManager tests: holons round-trip through JSON, avatars have a stored
/// role (Wizard or User), and lookups by parent and by metadata read the same store. Managers are given this provider
/// directly. It changes settings of the ProviderManager singleton (its DNA, auto load balancing, the MongoDB
/// registration), so tests using it run in a collection that does not run in parallel ("ProviderManagerSingleton" here,
/// "COSMIC hosted global state" in the WebAPI tests). Dispose restores auto load balancing and the request caller.
/// </summary>
internal sealed class NFTTestWorld : IDisposable
{
    private readonly Dictionary<Guid, (Type Type, string Json)> _store = new();
    private readonly Mock<IOASISStorageProvider> _provider = new();
    private static readonly JsonSerializerSettings Json = new() { ReferenceLoopHandling = ReferenceLoopHandling.Ignore, TypeNameHandling = TypeNameHandling.None };
    private readonly bool _loadBalancing;
    private readonly IAvatar? _previousAvatar = OASISRequestContext.CurrentAvatar;
    private readonly Guid? _previousAvatarId = OASISRequestContext.CurrentAvatarId;
    private readonly Func<Task<bool?>>? _previousPaidPlanCheck = OASISRequestContext.PaidPlanCheck;
    // A host that counts mints (without one only Wizards may mint). Set once and left set: test classes run in parallel.
    static NFTTestWorld() => NFTManager.MintAllowance = new NoLimit();
    private readonly HashSet<Guid> _wizards = new();
    private readonly HashSet<Guid> _avatars = new();

    public OASISDNA Dna { get; }
    public int Writes;
    public int Deletes;

    public NFTTestWorld()
    {
        Dna = new OASISDNA
        {
            OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS
            {
                NFT = new NFTSettings(),
                Security = new SecuritySettings { RecordIdKey = "nft-test-world-record-id-key" },
                StorageProviders = new StorageProviderSettings { LogSwitchingProviders = false, ActivateProviderTimeOutSeconds = 5, ProviderMethodCallTimeOutSeconds = 10 }
            }
        };
        ProviderManager.Instance.OASISDNA = Dna;
        ProviderManager.Instance.UnRegisterProvider(ProviderType.MongoDBOASIS);
        ProviderManager.Instance.DefaultGlobalStorageProvider = null;
        ProviderManager.Instance.OverrideProviderType = false;
        _loadBalancing = ProviderManager.Instance.IsAutoLoadBalanceEnabled;
        ProviderManager.Instance.IsAutoLoadBalanceEnabled = false;

        // The server's own records only go to a private store, as the real database providers are.
        _provider.As<IPrivateAccountStore>();
        _provider.SetupAllProperties();
        _provider.Object.ProviderType = new EnumValue<ProviderType>(ProviderType.MongoDBOASIS);
        _provider.Object.ProviderCategory = new EnumValue<ProviderCategory>(ProviderCategory.Storage);
        _provider.Object.ProviderName = "nft-test-world";
        _provider.Object.IsProviderActivated = true;
        _provider.Setup(x => x.ActivateProvider()).Returns(new OASISResult<bool>(true));
        _provider.Setup(x => x.ActivateProviderAsync()).ReturnsAsync(new OASISResult<bool>(true));

        _provider.Setup(x => x.SaveHolon(It.IsAny<IHolon>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>()))
            .Returns((IHolon h, bool a, bool b, int c, bool d, bool e) => new OASISResult<IHolon>(Write(h)) { IsSaved = true });
        _provider.Setup(x => x.SaveHolonAsync(It.IsAny<IHolon>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>()))
            .ReturnsAsync((IHolon h, bool a, bool b, int c, bool d, bool e) => new OASISResult<IHolon>(Write(h)) { IsSaved = true });
        _provider.Setup(x => x.DeleteHolon(It.IsAny<Guid>())).Returns((Guid id) => Remove(id));
        _provider.Setup(x => x.DeleteHolonAsync(It.IsAny<Guid>())).ReturnsAsync((Guid id) => Remove(id));
        _provider.Setup(x => x.LoadHolon(It.IsAny<Guid>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
            .Returns((Guid id, bool a, bool b, int c, bool d, bool e, int v) => LoadById(id));
        _provider.Setup(x => x.LoadHolonAsync(It.IsAny<Guid>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
            .ReturnsAsync((Guid id, bool a, bool b, int c, bool d, bool e, int v) => LoadById(id));
        _provider.Setup(x => x.LoadHolonsForParent(It.IsAny<Guid>(), It.IsAny<HolonType>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
            .Returns((Guid id, HolonType type, bool a, bool b, int c, int d, bool e, bool f, int v) => Find(h => h.ParentHolonId == id, type));
        _provider.Setup(x => x.LoadHolonsForParentAsync(It.IsAny<Guid>(), It.IsAny<HolonType>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
            .ReturnsAsync((Guid id, HolonType type, bool a, bool b, int c, int d, bool e, bool f, int v) => Find(h => h.ParentHolonId == id, type));
        _provider.Setup(x => x.LoadHolonsByMetaData(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<HolonType>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
            .Returns((string key, string value, HolonType type, bool a, bool b, int c, int d, bool e, bool f, int v) => Find(h => HasMeta(h, key, value), type));
        _provider.Setup(x => x.LoadHolonsByMetaDataAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<HolonType>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
            .ReturnsAsync((string key, string value, HolonType type, bool a, bool b, int c, int d, bool e, bool f, int v) => Find(h => HasMeta(h, key, value), type));

        // Only the ids a test uses as avatars have an account; any other id, such as a new holon's, does not.
        OASISResult<IAvatar> LoadAvatar(Guid id) => !_avatars.Contains(id) && !_wizards.Contains(id)
            ? new() { IsError = true, ErrorCode = OASISResultErrorCodes.RecordNotFound }
            : new(new Avatar
        {
            Id = id, Username = "avatar-" + id.ToString("N")[..8],
            AvatarType = new EnumValue<AvatarType>(_wizards.Contains(id) ? AvatarType.Wizard : AvatarType.User)
        });
        _provider.Setup(x => x.LoadAvatar(It.IsAny<Guid>(), It.IsAny<int>())).Returns((Guid id, int v) => LoadAvatar(id));
        _provider.Setup(x => x.LoadAvatarAsync(It.IsAny<Guid>(), It.IsAny<int>())).ReturnsAsync((Guid id, int v) => LoadAvatar(id));

        OASISRequestContext.CurrentAvatar = null;
        OASISRequestContext.CurrentAvatarId = null;
    }

    private sealed class NoLimit : IMintAllowance
    {
        public Task<OASISResult<MintReserveOutcome>> ReserveAsync(Guid avatarId, MintMeter meter, int count, string idempotencyKey,
            string requestFingerprint, bool retrySafe = false)
            => Task.FromResult(new OASISResult<MintReserveOutcome>(new MintReserveOutcome(
                new MintReservation(avatarId, meter, "2026-12", idempotencyKey ?? "once", count), null)));

        public Task<OASISResult<bool>> SettleAsync(MintReservation reservation, int minted, int provenFailed, string completedResult)
            => Task.FromResult(new OASISResult<bool>(true));

        public Task<OASISResult<MintAllowanceView>> GetAsync(Guid avatarId, MintMeter meter) => throw new NotSupportedException();
    }

    public void Dispose()
    {
        ProviderManager.Instance.IsAutoLoadBalanceEnabled = _loadBalancing;
        OASISRequestContext.CurrentAvatar = _previousAvatar;
        OASISRequestContext.CurrentAvatarId = _previousAvatarId;
        OASISRequestContext.PaidPlanCheck = _previousPaidPlanCheck;
    }

    public IOASISStorageProvider Provider => _provider.Object;

    /// <summary>Gives <paramref name="avatarId"/> a stored account without signing it in.</summary>
    public void HasAccount(Guid avatarId) => _avatars.Add(avatarId);

    public NFTManager NFTs(Guid avatarId)
    {
        _avatars.Add(avatarId);
        return new(_provider.Object, avatarId, Dna);
    }

    /// <summary>A new avatar id whose stored role is Wizard.</summary>
    public Guid NewWizard()
    {
        var id = Guid.NewGuid();
        _wizards.Add(id);
        return id;
    }

    /// <summary>Makes <paramref name="avatarId"/> the caller of the current request, as the API middleware does.</summary>
    public void SignIn(Guid avatarId)
    {
        OASISRequestContext.PaidPlanCheck = () => Task.FromResult<bool?>(true);
        OASISRequestContext.CurrentAvatarId = avatarId;
        OASISRequestContext.CurrentAvatar = new Avatar
        {
            Id = avatarId, Username = "caller",
            AvatarType = new EnumValue<AvatarType>(_wizards.Contains(avatarId) ? AvatarType.Wizard : AvatarType.User)
        };
    }

    public Holon Seed(Guid createdBy, HolonType type, Guid parent = default, IDictionary<string, object>? metaData = null)
    {
        var holon = new Holon(type) { Id = Guid.NewGuid(), Name = type.ToString(), CreatedByAvatarId = createdBy, ParentHolonId = parent };
        if (metaData != null)
            foreach (var pair in metaData)
                holon.MetaData[pair.Key] = pair.Value;
        Put(holon);
        return holon;
    }

    public void Put(IHolon holon)
    {
        if (holon.Id == Guid.Empty) holon.Id = Guid.NewGuid();
        _store[holon.Id] = (holon.GetType(), JsonConvert.SerializeObject(holon, Json));
    }

    public bool Contains(Guid id) => _store.ContainsKey(id);
    public string Snapshot(Guid id) => _store[id].Json;
    public IHolon Load(Guid id) => (IHolon)JsonConvert.DeserializeObject(_store[id].Json, _store[id].Type, Json)!;
    public IReadOnlyList<IHolon> All() => _store.Keys.Select(Load).ToList();

    private static bool HasMeta(IHolon holon, string key, string value) =>
        holon.MetaData != null && holon.MetaData.TryGetValue(key, out var stored) && string.Equals(stored?.ToString(), value, StringComparison.Ordinal);

    private OASISResult<IEnumerable<IHolon>> Find(Func<IHolon, bool> match, HolonType type) =>
        new(All().Where(h => (type == HolonType.All || h.HolonType == type) && match(h)).ToList()) { IsLoaded = true };

    private IHolon Write(IHolon holon)
    {
        Writes++;
        Put(holon);
        return holon;
    }

    private OASISResult<IHolon> Remove(Guid id)
    {
        Deletes++;
        if (!_store.TryGetValue(id, out var entry))
            return new OASISResult<IHolon> { IsError = true, Message = "No Holon Found.", ErrorCode = OASISResultErrorCodes.RecordNotFound };
        var holon = (IHolon)JsonConvert.DeserializeObject(entry.Json, entry.Type, Json)!;
        _store.Remove(id);
        return new OASISResult<IHolon>(holon);
    }

    private OASISResult<IHolon> LoadById(Guid id) =>
        _store.TryGetValue(id, out var e)
            ? new OASISResult<IHolon>((IHolon)JsonConvert.DeserializeObject(e.Json, e.Type, Json)!) { IsLoaded = true }
            : new OASISResult<IHolon> { IsError = true, Message = "No Holon Found.", ErrorCode = OASISResultErrorCodes.RecordNotFound };
}
