using FluentAssertions;
using Moq;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Core.UnitTests;

public partial class CosmicTrackingTests
{
    /// <summary>A one-record store enforcing the conditional-write contract: create-only on null, exact revision otherwise.</summary>
    private sealed class CounterStore
    {
        public readonly object Gate = new();
        public IHolon? Record;
        public Guid Revision;
        public int Conflicts;
        public Func<int>? BeforeWrite;
    }

    private static (HolonManager Manager, CounterStore Store) CounterFixture()
    {
        var fixture = Fixture(true, conditional: true);
        fixture.Manager.OASISDNA.OASIS.Security ??= new NextGenSoftware.OASIS.API.DNA.SecuritySettings();
        fixture.Manager.OASISDNA.OASIS.Security.RecordIdKey = "counter-test-record-id-key-0123456789";
        var store = new CounterStore();
        fixture.Provider.Setup(p => p.LoadHolonAsync(It.IsAny<Guid>(), false, true, 0, true, false, 0))
            .ReturnsAsync((Guid id, bool a, bool b, int c, bool d, bool e, int f) =>
            {
                lock (store.Gate)
                {
                    if (store.Record == null)
                        return new OASISResult<IHolon> { IsError = true, ErrorCode = OASISResultErrorCodes.RecordNotFound, Message = "missing" };
                    var copy = new Holon { Id = store.Record.Id, ParentHolonId = store.Record.ParentHolonId, CreatedByAvatarId = store.Record.CreatedByAvatarId,
                        MetaData = new Dictionary<string, object>(store.Record.MetaData) };
                    CosmicConcurrency.SetProviderRevisionId(copy, ProviderType.SQLLiteDBOASIS, store.Revision);
                    return new OASISResult<IHolon>(copy) { IsLoaded = true };
                }
            });
        fixture.Provider.As<IConditionalHolonStorageProvider>()
            .Setup(p => p.ExecuteConditionalHolonWriteAsync(It.IsAny<ConditionalHolonWriteRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((ConditionalHolonWriteRequest request, CancellationToken _) =>
            {
                store.BeforeWrite?.Invoke();
                lock (store.Gate)
                {
                    var expected = request.Write.Conditions.Single().ExpectedRevisionId;
                    var matches = store.Record == null ? expected == null : expected == store.Revision;
                    if (!matches)
                    {
                        store.Conflicts++;
                        return new OASISResult<IEnumerable<IHolon>> { IsError = true, ErrorCode = CosmicConcurrencyException.Code, Message = "stale" };
                    }
                    var root = request.Roots.Single();
                    store.Record = new Holon { Id = root.Id, ParentHolonId = root.ParentHolonId, CreatedByAvatarId = root.CreatedByAvatarId,
                        MetaData = new Dictionary<string, object>(root.MetaData) };
                    store.Revision = Guid.NewGuid();
                    var saved = new Holon { Id = root.Id, ParentHolonId = root.ParentHolonId, CreatedByAvatarId = root.CreatedByAvatarId, MetaData = new Dictionary<string, object>(root.MetaData) };
                    CosmicConcurrency.SetProviderRevisionId(saved, ProviderType.SQLLiteDBOASIS, store.Revision);
                    return new OASISResult<IEnumerable<IHolon>>(new List<IHolon> { saved }) { IsSaved = true };
                }
            });
        return (fixture.Manager, store);
    }

    [Fact]
    public async Task BoundedCounterReservesUpToTheLimitThenRefuses()
    {
        var (manager, store) = CounterFixture();
        var actor = Guid.NewGuid();
        var first = await manager.AddToBoundedCounterAsync("geoapify:2026-12-14", actor, "used", 60, 100);
        first.IsError.Should().BeFalse(first.Message);
        first.Result.Applied.Should().BeTrue();
        first.Result.Value.Should().Be(60);
        var second = await manager.AddToBoundedCounterAsync("geoapify:2026-12-14", actor, "used", 40, 100);
        second.Result.Applied.Should().BeTrue();
        second.Result.Value.Should().Be(100);
        var refused = await manager.AddToBoundedCounterAsync("geoapify:2026-12-14", actor, "used", 1, 100);
        refused.IsError.Should().BeFalse();
        refused.Result.Applied.Should().BeFalse();
        refused.Result.Value.Should().Be(100);
        store.Record!.MetaData["used"].Should().Be(100L);
        var released = await manager.AddToBoundedCounterAsync("geoapify:2026-12-14", actor, "used", -30, 100);
        released.Result.Value.Should().Be(70);
        (await manager.AddToBoundedCounterAsync("geoapify:2026-12-14", actor, "used", -71, 100)).Result.Applied.Should().BeFalse();
    }

    [Fact]
    public async Task BoundedCounterRetriesAfterLosingARevisionRaceAndRechecksTheLimit()
    {
        var (manager, store) = CounterFixture();
        var actor = Guid.NewGuid();
        (await manager.AddToBoundedCounterAsync("pool", actor, "used", 10, 100)).Result.Applied.Should().BeTrue();
        // Another replica reserves 85 between this caller's read and write: the retry must see 95 and refuse 10.
        var raced = false;
        store.BeforeWrite = () =>
        {
            if (raced) return 0;
            raced = true;
            lock (store.Gate) { store.Record!.MetaData["used"] = 95L; store.Revision = Guid.NewGuid(); }
            return 0;
        };
        var result = await manager.AddToBoundedCounterAsync("pool", actor, "used", 10, 100);
        result.IsError.Should().BeFalse(result.Message);
        result.Result.Applied.Should().BeFalse();
        result.Result.Value.Should().Be(95);
        result.Result.Retries.Should().Be(1);
        store.Conflicts.Should().Be(1);
    }

    [Fact]
    public async Task ConcurrentBoundedCounterReservationsNeverExceedTheLimit()
    {
        var (manager, store) = CounterFixture();
        var actor = Guid.NewGuid();
        var outcomes = await Task.WhenAll(Enumerable.Range(0, 40).Select(_ => Task.Run(() =>
            manager.AddToBoundedCounterAsync("pool", actor, "used", 5, 100, maxAttempts: 64))));
        outcomes.Should().OnlyContain(o => !o.IsError || o.ErrorCode == HolonManager.BoundedCounterContendedCode);
        var applied = outcomes.Count(o => !o.IsError && o.Result.Applied);
        ((long)store.Record!.MetaData["used"]).Should().Be(applied * 5L).And.BeLessOrEqualTo(100);
        applied.Should().BeLessOrEqualTo(20);
    }

    [Fact]
    public async Task BoundedCounterReportsContentionInsteadOfWritingBlindly()
    {
        var (manager, store) = CounterFixture();
        var actor = Guid.NewGuid();
        (await manager.AddToBoundedCounterAsync("pool", actor, "used", 1, 100)).Result.Applied.Should().BeTrue();
        store.BeforeWrite = () => { lock (store.Gate) store.Revision = Guid.NewGuid(); return 0; };
        var result = await manager.AddToBoundedCounterAsync("pool", actor, "used", 1, 100, maxAttempts: 3);
        result.IsError.Should().BeTrue();
        result.ErrorCode.Should().Be(HolonManager.BoundedCounterContendedCode);
        store.Record!.MetaData["used"].Should().Be(1L);
    }

    [Theory]
    [InlineData("", "f", 1, 0)]
    [InlineData("k", "", 1, 0)]
    [InlineData("k", "f", 1, -1)]
    public async Task BoundedCounterRejectsInvalidInput(string key, string field, long delta, long limit)
    {
        var (manager, _) = CounterFixture();
        var result = await manager.AddToBoundedCounterAsync(key, Guid.NewGuid(), field, delta, limit);
        result.ErrorCode.Should().Be("BOUNDED_COUNTER_INPUT_INVALID");
    }

    [Fact]
    public void GeoOrderByDistanceSortsNearestFirstAndMatchesThePredicateRadius()
    {
        var rows = new[] { ("far", 48.8566, 2.3522), ("near", 51.5100, -0.1300), ("mid", 52.4862, -1.8904) };
        var ordered = GeoHelper.OrderByDistance(rows, 51.5074, -0.1278, row => (row.Item2, row.Item3));
        ordered.Select(row => row.Item.Item1).Should().Equal("near", "mid", "far");
        ordered[0].Kilometres.Should().BeLessThan(1);
        GeoHelper.CalculateDistanceKilometres(51.5074, -0.1278, 51.5074, -0.1278).Should().Be(0);
        GeoHelper.CalculateDistanceKilometres(0, 0, 0, 180).Should().BeApproximately(Math.PI * Queries.CosmicQueryGeoDistance.EarthRadiusKilometres, 1e-6);
    }

    [Fact]
    public async Task BoundedCounterRefusesToRunWithoutTheRecordIdKey()
    {
        var (manager, store) = CounterFixture();
        manager.OASISDNA.OASIS.Security.RecordIdKey = "";
        var result = await manager.AddToBoundedCounterAsync("pool", Guid.NewGuid(), "used", 1, 100);
        result.ErrorCode.Should().Be(SystemRecordIds.KeyMissingCode);
        store.Record.Should().BeNull();
    }

    [Fact]
    public async Task BoundedCounterRefusesARecordItsOwnerDidNotCreate()
    {
        var (manager, store) = CounterFixture();
        store.Record = new Holon { Id = HolonManager.GetBoundedCounterHolonId("counter-test-record-id-key-0123456789", "pool"), CreatedByAvatarId = Guid.NewGuid(), MetaData = new Dictionary<string, object> { ["used"] = 0L } };
        store.Revision = Guid.NewGuid();
        var result = await manager.AddToBoundedCounterAsync("pool", Guid.NewGuid(), "used", 1, 100);
        result.ErrorCode.Should().Be("BOUNDED_COUNTER_FOREIGN_RECORD");
        store.Record.MetaData["used"].Should().Be(0L);
    }

    [Fact]
    public void SystemRecordIdsDependOnTheKeyPurposeAndValue()
    {
        var id = SystemRecordIds.Derive("key-one", "a", "value");
        SystemRecordIds.Derive("key-one", "a", "value").Should().Be(id);
        SystemRecordIds.Derive("key-two", "a", "value").Should().NotBe(id);
        SystemRecordIds.Derive("key-one", "b", "value").Should().NotBe(id);
        SystemRecordIds.Derive("key-one", "a", "other").Should().NotBe(id);
        var purposeKey = System.Security.Cryptography.HKDF.DeriveKey(System.Security.Cryptography.HashAlgorithmName.SHA256,
            System.Text.Encoding.UTF8.GetBytes("key-one"), 32, info: System.Text.Encoding.UTF8.GetBytes("oasis:a:v1"));
        var hash = System.Security.Cryptography.HMACSHA256.HashData(purposeKey, System.Text.Encoding.UTF8.GetBytes("value"));
        id.Should().Be(new Guid(hash.AsSpan(0, 16)), "the written-out derivation is standard HKDF then HMAC");
        var missing = () => SystemRecordIds.Derive(" ", "a", "value");
        missing.Should().Throw<InvalidOperationException>();
    }

    [Theory]
    [InlineData("ourWorldRecord")]
    [InlineData("boundedCounter")]
    public void OrdinarySavesCannotWriteOurWorldOrCounterRecords(string entityType)
    {
        var holon = new Holon { Id = Guid.NewGuid(), MetaData = new Dictionary<string, object> { ["oasisEntityType"] = entityType } };
        var ordinary = () => SystemHolonWrites.Demand(holon);
        ordinary.Should().Throw<SystemHolonWriteDeniedException>();
        using (SystemHolonWrites.Enter()) ordinary.Should().NotThrow();
    }
}
