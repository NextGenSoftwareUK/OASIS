using FluentAssertions;
using Moq;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Managers.OASISHyperDrive;
using NextGenSoftware.OASIS.API.Core.Serialization;
using NextGenSoftware.OASIS.API.Core.Services.Subscriptions;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.API.Core.UnitTests;

/// <summary>How <see cref="HolonManager.LoadHolonsByIdsAsync"/> reads, filters and reports. The real engines are in HolonsByIdsRealProviderTests.</summary>
public class HolonsByIdsTests
{
    private static readonly Guid Owner = Guid.NewGuid();
    private static readonly Guid Reader = Guid.NewGuid();

    internal sealed class Store
    {
        internal readonly Dictionary<Guid, IHolon> Rows = new();
        internal readonly List<int> Batches = new();
        internal readonly List<Guid> Singles = new();
        internal Func<IReadOnlyCollection<Guid>, OASISResult<IEnumerable<IHolon>>>? AnswerBatch;
        internal Guid Unreadable;
        internal Func<Guid, OASISResult<IHolon>>? AnswerSingle;
        internal Mock<IOASISStorageProvider> Provider = null!;
        internal ProviderManager Providers = null!;
        internal HolonManager Manager = null!;

        internal Holon Add(Guid creator, bool isPublic = false)
        {
            var holon = new Holon { Id = Guid.NewGuid(), CreatedByAvatarId = creator, Name = "holon " + Rows.Count };
            if (isPublic)
                holon.MetaData[HolonPermissions.MetadataKey] = HolonPermissionSet.Empty
                    .With(set => set.SetGrant(HolonPermissionSet.Public, HolonPermission.Read)).Encode().Result;
            Rows.Add(holon.Id, holon);
            return holon;
        }
    }

    internal static Store Create(bool batch = true, bool v2 = true)
    {
        var store = new Store();
        var dna = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS {
            HyperDriveMode = v2 ? HyperDriveModes.V2 : HyperDriveModes.Legacy, StorageProviders = new StorageProviderSettings { LogSwitchingProviders = false } } };
        dna.OASIS.SubscriptionConfig.PlanType = "Gold";
        var mock = store.Provider = new Mock<IOASISStorageProvider>();
        if (batch)
            mock.As<IOASISBatchHolonReader>().Setup(reader => reader.LoadHolonsByIdsAsync(It.IsAny<IReadOnlyCollection<Guid>>()))
                .ReturnsAsync((IReadOnlyCollection<Guid> ids) =>
                {
                    store.Batches.Add(ids.Count);
                    // Reversed: the manager, not the provider, decides the order.
                    return store.AnswerBatch != null ? store.AnswerBatch(ids)
                        : new OASISResult<IEnumerable<IHolon>>(ids.Where(store.Rows.ContainsKey).Select(id => store.Rows[id]).Reverse().ToList()) { IsLoaded = true };
                });
        mock.SetupAllProperties();
        mock.Object.ProviderType = new EnumValue<ProviderType>(ProviderType.MongoDBOASIS);
        mock.Object.ProviderCategory = new EnumValue<ProviderCategory>(ProviderCategory.Storage);
        mock.Object.ProviderName = "store"; mock.Object.IsProviderActivated = true;
        mock.Setup(provider => provider.ActivateProvider()).Returns(new OASISResult<bool>(true));
        mock.Setup(provider => provider.ActivateProviderAsync()).ReturnsAsync(new OASISResult<bool>(true));
        mock.Setup(provider => provider.LoadHolonAsync(It.IsAny<Guid>(), false, It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
            .ReturnsAsync((Guid id, bool a, bool b, int c, bool d, bool e, int f) =>
            {
                store.Singles.Add(id);
                if (store.AnswerSingle != null) return store.AnswerSingle(id);
                if (id == store.Unreadable) return new OASISResult<IHolon> { IsError = true, Message = "disk failed", Exception = new IOException("disk failed") };
                return store.Rows.TryGetValue(id, out var row) ? new OASISResult<IHolon>(row) { IsLoaded = true }
                    : new OASISResult<IHolon> { IsError = true, ErrorCode = OASISResultErrorCodes.RecordNotFound, Message = "Not found" };
            });
        store.Providers = new ProviderManager(null, dna) { IsAutoFailOverEnabled = false, IsAutoLoadBalanceEnabled = false, IsAutoReplicationEnabled = false };
        store.Providers.RegisterProvider(mock.Object);
        store.Providers.SetAndActivateCurrentStorageProvider(mock.Object).IsError.Should().BeFalse();
        store.Manager = new HolonManager(mock.Object, dna, store.Providers);
        return store;
    }

    [Theory]
    [InlineData(true, true)] [InlineData(false, true)] [InlineData(false, false)]
    public async Task EveryIdIsReturnedMissingOrRefused(bool batch, bool v2)
    {
        var store = Create(batch, v2);
        var own = store.Add(Reader); var other = store.Add(Owner); var open = store.Add(Owner, isPublic: true); var absent = Guid.NewGuid();

        var loaded = await store.Manager.LoadHolonsByIdsAsync(new[] { open.Id, absent, other.Id, own.Id, open.Id }, Reader);

        loaded.IsError.Should().BeFalse(loaded.Message);
        loaded.Result.Holons.Select(holon => holon.Id).Should().Equal(open.Id, own.Id);
        loaded.Result.MissingIds.Should().Equal(absent);
        loaded.Result.RefusedIds.Should().Equal(other.Id);
        store.Batches.Should().Equal(batch ? new[] { 4 } : Array.Empty<int>());
        if (batch) store.Singles.Should().NotContain(new[] { open.Id, absent, other.Id, own.Id }, "one read answered all of them");
        else foreach (var id in new[] { open.Id, absent, other.Id, own.Id }) store.Singles.Should().Contain(id);
    }

    [Fact]
    public async Task PublicHolonsAreRefusedWhenTheReaderAsksForTheirOwnOnly()
    {
        var store = Create();
        var open = store.Add(Owner, isPublic: true);
        var loaded = await store.Manager.LoadHolonsByIdsAsync(new[] { open.Id }, Reader, includePublic: false);
        loaded.IsError.Should().BeFalse(loaded.Message);
        loaded.Result.Holons.Should().BeEmpty(); loaded.Result.RefusedIds.Should().Equal(open.Id);
    }

    [Fact]
    public async Task AnAnonymousReaderSeesPublicHolonsOnlyAndASystemReadSeesAll()
    {
        var store = Create();
        var closed = store.Add(Owner); var open = store.Add(Owner, isPublic: true); var ids = new[] { closed.Id, open.Id };
        var anonymous = await store.Manager.LoadHolonsByIdsAsync(ids, Guid.Empty);
        anonymous.Result.Holons.Select(holon => holon.Id).Should().Equal(open.Id); anonymous.Result.RefusedIds.Should().Equal(closed.Id);
        var system = await store.Manager.LoadHolonsByIdsAsync(ids, Guid.Empty, systemRead: true);
        system.Result.Holons.Select(holon => holon.Id).Should().Equal(ids); system.Result.RefusedIds.Should().BeEmpty();
    }

    [Fact]
    public async Task ManyIdsAreReadInBoundedBatches()
    {
        var store = Create();
        var ids = Enumerable.Range(0, 401).Select(_ => store.Add(Owner).Id).ToList();
        var loaded = await store.Manager.LoadHolonsByIdsAsync(ids, Guid.Empty, systemRead: true);
        loaded.IsError.Should().BeFalse(loaded.Message);
        loaded.Result.Holons.Select(holon => holon.Id).Should().Equal(ids);
        store.Batches.Should().Equal(200, 200, 1); store.Singles.Should().BeEmpty();
    }

    [Fact]
    public async Task BadIdListsAreRefusedBeforeAnyRead()
    {
        var store = Create();
        (await store.Manager.LoadHolonsByIdsAsync(null, Reader)).ErrorCode.Should().Be("HOLON_IDS_INVALID");
        (await store.Manager.LoadHolonsByIdsAsync(new[] { Guid.NewGuid(), Guid.Empty }, Reader)).ErrorCode.Should().Be("HOLON_IDS_INVALID");
        (await store.Manager.LoadHolonsByIdsAsync(Enumerable.Range(0, HolonManager.MaximumIdsPerLoad + 1).Select(_ => Guid.NewGuid()), Reader))
            .ErrorCode.Should().Be("HOLON_IDS_TOO_MANY");
        store.Batches.Should().BeEmpty(); store.Singles.Should().BeEmpty();
    }

    [Fact]
    public async Task AnEmptyListReadsNothing()
    {
        var store = Create();
        var loaded = await store.Manager.LoadHolonsByIdsAsync(Array.Empty<Guid>(), Guid.Empty);
        loaded.IsError.Should().BeFalse(loaded.Message);
        loaded.Result.Holons.Should().BeEmpty(); loaded.Result.MissingIds.Should().BeEmpty(); loaded.Result.RefusedIds.Should().BeEmpty();
        store.Batches.Should().BeEmpty(); store.Singles.Should().BeEmpty();
    }

    [Theory]
    [InlineData("error")] [InlineData("stranger")] [InlineData("twice")] [InlineData("null")] [InlineData("warning")]
    public async Task ABatchThatFailsOrCannotBeTrustedIsReadOneByOne(string answer)
    {
        var store = Create();
        var holon = store.Add(Owner); var absent = Guid.NewGuid();
        store.AnswerBatch = _ => answer switch
        {
            "error" => new OASISResult<IEnumerable<IHolon>> { IsError = true, Message = "timeout" },
            "stranger" => new OASISResult<IEnumerable<IHolon>>(new IHolon[] { new Holon { Id = Guid.NewGuid() } }),
            "twice" => new OASISResult<IEnumerable<IHolon>>(new IHolon[] { holon, holon }),
            "warning" => new OASISResult<IEnumerable<IHolon>>(Array.Empty<IHolon>()) { IsWarning = true, Message = "partial" },
            _ => null!
        };
        var loaded = await store.Manager.LoadHolonsByIdsAsync(new[] { holon.Id, absent }, Guid.Empty, systemRead: true);
        loaded.IsError.Should().BeFalse(loaded.Message);
        loaded.Result.Holons.Select(row => row.Id).Should().Equal(holon.Id); loaded.Result.MissingIds.Should().Equal(absent);
        store.Batches.Should().Equal(2); store.Singles.Should().Equal(holon.Id, absent);
    }

    [Theory]
    [InlineData(true)] [InlineData(false)]
    public async Task AnIdThatCannotBeReadIsAnErrorAndNeverMissing(bool batch)
    {
        var store = Create(batch);
        var holon = store.Add(Owner); store.Unreadable = Guid.NewGuid();
        store.AnswerBatch = _ => new OASISResult<IEnumerable<IHolon>> { IsError = true, Message = "timeout" };
        var loaded = await store.Manager.LoadHolonsByIdsAsync(new[] { holon.Id, store.Unreadable }, Guid.Empty, systemRead: true);
        loaded.IsError.Should().BeTrue(); loaded.Result.Should().BeNull();
        loaded.Message.Should().Contain(store.Unreadable.ToString());
    }

    [Theory]
    [InlineData("unconfirmed")] [InlineData("warning")] [InlineData("wrong-id")]
    public async Task AnAnswerThatDoesNotSettleWhetherTheHolonExistsIsAnErrorAndNeverMissing(string answer)
    {
        var store = Create(batch: false);
        store.AnswerSingle = _ => answer switch
        {
            "unconfirmed" => new OASISResult<IHolon>(),
            "warning" => new OASISResult<IHolon> { IsWarning = true, IsLoaded = true, Message = "partial" },
            _ => new OASISResult<IHolon>(new Holon { Id = Guid.NewGuid() }) { IsLoaded = true }
        };
        var id = Guid.NewGuid();
        var loaded = await store.Manager.LoadHolonsByIdsAsync(new[] { id }, Guid.Empty, systemRead: true);
        loaded.IsError.Should().BeTrue(); loaded.Result.Should().BeNull();
        loaded.ErrorCode.Should().NotBe(OASISResultErrorCodes.RecordNotFound);
        loaded.Message.Should().Contain(id.ToString());
    }

    [Theory]
    [InlineData(true, true, false)] [InlineData(false, true, false)] [InlineData(false, false, false)]
    [InlineData(true, true, true)] [InlineData(false, true, true)] [InlineData(false, false, true)]
    public async Task EncryptedMetadataIsDecryptedAndAWrongKeyIsAnError(bool batch, bool v2, bool wrongKey)
    {
        var store = Create(batch, v2);
        var holon = store.Add(Reader);
        var settings = new EncryptionSettings { Rijndael256EncryptionEnabled = true, Rijndael256Key = new string('e', 32) };
        holon.MetaData["__oasis_enc__"] = PasswordEncryptionHelper.EncryptValue("{\"note\":\"private\"}", settings);
        if (wrongKey) settings.Rijndael256Key = new string('w', 32);
        store.Manager.OASISDNA.OASIS.Security = new SecuritySettings { HolonDataEncryption = settings };

        var loaded = await store.Manager.LoadHolonsByIdsAsync(new[] { holon.Id }, Reader);

        loaded.IsError.Should().Be(wrongKey, loaded.Message);
        if (wrongKey) { loaded.Result.Should().BeNull(); return; }
        var metadata = loaded.Result.Holons.Single().MetaData;
        metadata["note"].ToString().Should().Be("private"); metadata.Should().NotContainKey("__oasis_enc__");
    }

    [Fact]
    public async Task APricedRequestPaysForEachHolonRead()
    {
        var store = Create();
        var first = store.Add(Owner); var second = store.Add(Owner);
        var receipts = new List<UsageProviderReceipt>();
        var outbox = new Mock<IUsageOutboxStore>();
        outbox.Setup(value => value.BeginProviderAttemptAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<UsageProviderAttempt>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        outbox.Setup(value => value.AppendReceiptAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<UsageProviderReceipt>(), It.IsAny<CancellationToken>()))
            .Callback((string id, string owner, UsageProviderReceipt receipt, CancellationToken token) => receipts.Add(receipt)).Returns(Task.CompletedTask);
        var operation = new UsageOutboxOperation { Id = "holons-by-ids", ExecutionOwner = "owner", UserId = Reader.ToString("D"),
            Policy = new UsageEndpointPolicy { RequiresProviderMeasurement = true, ReservedUnits = 10, EstimatedCostUsd = 1, MaximumProviderAttempts = 10 } };
        var handle = new UsageExecutionHandle(operation, outbox.Object, new Web4UsageLedgerOptions(), new SubscriptionAuthorizationResult(), Mock.Of<IUsageReservationAuthority>());
        var prepared = new PreparedStorageExecution(handle, "holons-by-ids", new Dictionary<ProviderType, string>(), new[] { ProviderType.MongoDBOASIS },
            null, new[] { new StorageAttemptTariff(ProviderType.MongoDBOASIS, "LoadHolon", 0.001m, "storage-v1") }, true, null, null);

        var loaded = await prepared.RunAsync(() => store.Manager.LoadHolonsByIdsAsync(new[] { first.Id, second.Id }, Guid.Empty, systemRead: true));

        loaded.IsError.Should().BeFalse(loaded.Message + loaded.Exception);
        loaded.Result.Holons.Should().HaveCount(2);
        store.Batches.Should().BeEmpty(); store.Singles.Should().Equal(first.Id, second.Id);
        receipts.Should().HaveCount(2); receipts.Sum(receipt => receipt.ActualCostUsd).Should().Be(0.002m);
    }

    [Theory]
    [InlineData("error", false)] [InlineData("null", false)] [InlineData("empty", false)]
    [InlineData("error", true)] [InlineData("null", true)] [InlineData("empty", true)]
    public async Task ATreeWhoseBatchReadsFailIsReadOneByOne(string answer, bool roles)
    {
        Holon root = new() { Id = Guid.NewGuid() }, first = new() { Id = Guid.NewGuid(), ParentHolonId = root.Id },
            second = new() { Id = Guid.NewGuid(), ParentHolonId = root.Id }, deep = new() { Id = Guid.NewGuid(), ParentHolonId = first.Id };
        if (roles)
            root.ChildRoleManifestJson = HolonChildRoleManifestJson.Serialize(new HolonChildRoleManifest(1, root.Id, new[] { new HolonChildRole("Parts", new[] { first.Id, second.Id }) }));
        var rows = new[] { first, second, deep }; var batches = 0; var singlesFail = false;
        OASISResult<IEnumerable<IHolon>> Batch()
        {
            batches++;
            return answer switch
            {
                "error" => new OASISResult<IEnumerable<IHolon>> { IsError = true, ErrorCode = "TOO_LARGE", Message = "too large" },
                "empty" => new OASISResult<IEnumerable<IHolon>>(),
                _ => null!
            };
        }
        OASISResult<IHolon> One(Guid id) => singlesFail ? new OASISResult<IHolon> { IsError = true, ErrorCode = "DISK_FAILED", Message = "disk failed" }
            : new OASISResult<IHolon>(rows.Single(row => row.Id == id)) { IsLoaded = true };
        OASISResult<IEnumerable<IHolon>> Children(Guid parent) => singlesFail ? new OASISResult<IEnumerable<IHolon>> { IsError = true, ErrorCode = "DISK_FAILED", Message = "disk failed" }
            : new OASISResult<IEnumerable<IHolon>>(rows.Where(row => row.ParentHolonId == parent).ToList<IHolon>()) { IsLoaded = true };
        var mock = new Mock<IOASISStorageProvider>();
        var reader = mock.As<IOASISBatchHolonReader>();
        reader.Setup(provider => provider.LoadHolonsByIdsAsync(It.IsAny<IReadOnlyCollection<Guid>>())).ReturnsAsync(() => Batch());
        reader.Setup(provider => provider.LoadHolonsForParentsAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<HolonType>())).ReturnsAsync(() => Batch());
        mock.Setup(provider => provider.LoadHolon(It.IsAny<Guid>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
            .Returns((Guid id, bool a, bool b, int c, bool d, bool e, int f) => One(id));
        mock.Setup(provider => provider.LoadHolonAsync(It.IsAny<Guid>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
            .ReturnsAsync((Guid id, bool a, bool b, int c, bool d, bool e, int f) => One(id));
        mock.Setup(provider => provider.LoadHolonsForParent(It.IsAny<Guid>(), It.IsAny<HolonType>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
            .Returns((Guid id, HolonType a, bool b, bool c, int d, int e, bool f, bool g, int h) => Children(id));
        mock.Setup(provider => provider.LoadHolonsForParentAsync(It.IsAny<Guid>(), It.IsAny<HolonType>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
            .ReturnsAsync((Guid id, HolonType a, bool b, bool c, int d, int e, bool f, bool g, int h) => Children(id));
        var request = new StorageOperationRequest { Operation = "LoadHolon", LoadChildren = true, Recursive = true, ContinueOnError = true, ResolveChildrenInManager = true, SelectedChildType = HolonType.All };
        async Task<OASISResult<IHolon>[]> Load() => new[]
        {
            ManagerOwnedHolonGraph.Resolve(new OASISResult<IHolon>(root) { IsLoaded = true }, request, mock.Object),
            await ManagerOwnedHolonGraph.ResolveAsync(new OASISResult<IHolon>(root) { IsLoaded = true }, request, mock.Object)
        };

        foreach (var loaded in await Load())
        {
            loaded.IsError.Should().BeFalse(loaded.Message + loaded.Exception);
            loaded.Result.Children.Select(child => child.Id).Should().Equal(first.Id, second.Id);
            loaded.Result.Children.First().Children.Select(child => child.Id).Should().Equal(deep.Id);
        }
        batches.Should().Be(2, "each load tries one batch read before it reads one by one");

        singlesFail = true;
        foreach (var failed in await Load())
        {
            failed.IsError.Should().BeTrue(); failed.Result.Should().BeNull(); failed.ErrorCode.Should().Be("DISK_FAILED");
        }
    }

    [Theory]
    [InlineData(true)] [InlineData(false)]
    public async Task TheRoutedReadNeedsIdsAndAProviderThatCanBatch(bool synchronous)
    {
        async Task<OASISResult<IEnumerable<IHolon>>> Route(Store store, params Guid[] ids)
        {
            var request = new StorageOperationRequest { Operation = "LoadHolonsByIds", HolonIds = ids, PreferredProvider = ProviderType.MongoDBOASIS, RequirePreferredProvider = true };
            var router = new OASISHyperDrive(store.Providers);
            return synchronous ? router.RouteRequest<IEnumerable<IHolon>>(request) : await router.RouteRequestAsync<IEnumerable<IHolon>>(request);
        }
        var able = Create(); var holon = able.Add(Owner);
        (await Route(able)).ErrorCode.Should().Be("HYPERDRIVE_HOLON_ID_REQUIRED");
        var read = await Route(able, holon.Id);
        read.IsError.Should().BeFalse(read.Message); read.Result.Single().Id.Should().Be(holon.Id);
        (await Route(Create(batch: false), holon.Id)).ErrorCode.Should().Be("HYPERDRIVE_OPERATION_UNSUPPORTED");
    }
}
