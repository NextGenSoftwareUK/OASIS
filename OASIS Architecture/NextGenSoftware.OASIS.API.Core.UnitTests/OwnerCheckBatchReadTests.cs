using FluentAssertions;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Core.UnitTests;

/// <summary>The owner check of a caller's save reads the stored holons together and still decides them one by one, in graph order.</summary>
public class OwnerCheckBatchReadTests
{
    private static readonly Guid Caller = Guid.NewGuid();
    private static readonly Guid Other = Guid.NewGuid();

    private static Holon Node(Guid id, params Holon[] children) => new() { Id = id, Children = children.Cast<IHolon>().ToList() };

    private static Task<OASISResult<bool>> Check(HolonsByIdsTests.Store store, params IHolon[] graph) =>
        CallerHolonWrites.ValidateAsync(store.Manager, graph, Caller, false, saveChildren: true, recursive: true, maxChildDepth: 0);

    [Fact]
    public async Task AGraphIsCheckedInOneReadPer200Holons()
    {
        var store = HolonsByIdsTests.Create();
        var children = Enumerable.Range(0, 1200).Select(index => Node(index % 2 == 0 ? store.Add(Caller).Id : Guid.NewGuid())).ToArray();
        var decision = await Check(store, Node(store.Add(Caller).Id, children));
        decision.IsError.Should().BeFalse(decision.Message);
        store.Batches.Should().Equal(200, 200, 200, 200, 200, 200, 1); store.Singles.Should().BeEmpty();
    }

    [Theory]
    [InlineData(true)] [InlineData(false)]
    public async Task ANestedHolonOfAnotherAvatarIsRefused(bool batch)
    {
        var store = HolonsByIdsTests.Create(batch);
        var graph = Node(store.Add(Caller).Id, Node(Guid.NewGuid(), Node(store.Add(Other).Id)));
        var decision = await Check(store, graph);
        decision.IsError.Should().BeTrue(); decision.ErrorCode.Should().Be(CallerHolonWrites.ForbiddenCode);
    }

    [Theory]
    [InlineData(true, true)] [InlineData(true, false)] [InlineData(false, true)] [InlineData(false, false)]
    public async Task TheFirstRefusalInGraphOrderIsTheAnswerAndNothingMoreIsRead(bool batch, bool foreignFirst)
    {
        var store = HolonsByIdsTests.Create(batch);
        store.AnswerBatch = _ => new OASISResult<IEnumerable<IHolon>> { IsError = true, Message = "timeout" };
        store.Unreadable = Guid.NewGuid();
        var foreign = store.Add(Other).Id;
        var (first, second) = foreignFirst ? (foreign, store.Unreadable) : (store.Unreadable, foreign);
        var decision = await Check(store, Node(first, Node(second)));
        decision.ErrorCode.Should().Be(foreignFirst ? CallerHolonWrites.ForbiddenCode : CallerHolonWrites.LookupFailedCode);
        store.Singles.Should().Contain(first).And.NotContain(second);
    }

    [Fact]
    public async Task AnAnswerThatDoesNotConfirmAbsenceIsRefused()
    {
        var store = HolonsByIdsTests.Create(batch: false);
        store.AnswerSingle = _ => new OASISResult<IHolon>();
        (await Check(store, Node(Guid.NewGuid()))).ErrorCode.Should().Be(CallerHolonWrites.LookupFailedCode);
    }

    [Fact]
    public async Task AStoredSystemRecordIsRefusedEvenToItsCreator()
    {
        var store = HolonsByIdsTests.Create();
        var record = store.Add(Caller); record.MetaData["oasisEntityType"] = "message";
        var decision = await Check(store, Node(record.Id));
        decision.ErrorCode.Should().Be(CallerHolonWrites.ForbiddenCode); decision.Message.Should().Contain("system record");
        store.Batches.Should().Equal(1);
    }
}
