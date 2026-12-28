using Moq;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Core.UnitTests;

/// <summary>The shared step that makes an account's detail go with it, on its own decisions. AccountDeletionTests runs it on real stores.</summary>
public sealed class AccountDeletionUnitTests
{
    private readonly Guid _id = Guid.NewGuid();
    private readonly Mock<IOASISStorageProvider> _store = new();

    [Theory]
    [InlineData(true, true)] [InlineData(true, false)] [InlineData(false, true)] [InlineData(false, false)]
    public async Task ALiveDetailIsDeletedAfterTheAccount(bool async, bool soft)
    {
        Detail(new AvatarDetail { Id = _id });
        DetailDelete(new OASISResult<bool>(true));

        var result = await RunAsync(async, soft, new OASISResult<bool>(true));

        Assert.True(!result.IsError && result.Result && result.IsDeleted, result.Message);
        Assert.Equal(1, DetailDeletes(soft));
    }

    [Theory]
    [InlineData(true, true)] [InlineData(true, false)] [InlineData(false, true)] [InlineData(false, false)]
    public async Task AMissingOrAlreadyDeletedDetailLeavesTheAccountsOwnAnswer(bool async, bool missing)
    {
        // Stores word a missing detail their own way: an error with a code, an error without one, or nothing at all.
        var answers = missing
            ? new[] { null, new OASISResult<IAvatarDetail>(), new OASISResult<IAvatarDetail> { IsError = true, Message = "No detail." } }
            : new[] { new OASISResult<IAvatarDetail>(new AvatarDetail { Id = _id, DeletedDate = DateTime.UtcNow }) };
        foreach (var answer in answers)
        {
            Detail(answer);
            var own = new OASISResult<bool>(true);
            Assert.Same(own, await RunAsync(async, true, own));
        }
        Assert.Equal(0, DetailDeletes(true));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AStoreThatDeletedThePairIsNotReadAgain(bool async)
    {
        var own = new OASISResult<bool>(true);
        AvatarTombstoneEvidence.Attach(own, new AvatarTombstone(_id, DateTime.UtcNow, Guid.Empty));

        Assert.Same(own, await RunAsync(async, true, own));
        _store.Verify(store => store.LoadAvatarDetail(It.IsAny<Guid>(), It.IsAny<int>()), Times.Never);
        _store.Verify(store => store.LoadAvatarDetailAsync(It.IsAny<Guid>(), It.IsAny<int>()), Times.Never);
    }

    [Theory]
    [InlineData(true, true)] [InlineData(true, false)] [InlineData(false, true)] [InlineData(false, false)]
    public async Task ADetailThatCannotBeReadOrDeletedIsAnErrorThatSaysToRepeatIt(bool async, bool unread)
    {
        Detail(unread ? new OASISResult<IAvatarDetail> { IsError = true, Exception = new IOException("offline") }
            : new OASISResult<IAvatarDetail>(new AvatarDetail { Id = _id }));
        DetailDelete(new OASISResult<bool> { IsError = true, Message = "refused" });

        var result = await RunAsync(async, true, new OASISResult<bool>(true));

        Assert.True(result.IsError);
        Assert.False(result.Result);
        Assert.Equal(AccountDeletion.DetailRemainsCode, result.ErrorCode);
        Assert.Contains("Delete the account again", result.Message);
    }

    [Theory]
    [InlineData(true, true, false)] [InlineData(true, false, true)] [InlineData(true, true, true)]
    [InlineData(false, true, false)] [InlineData(false, false, true)] [InlineData(false, true, true)]
    public async Task ARefusalFinishesTheDetailOnlyWhenTheAccountIsAlreadyDeleted(bool async, bool hasDeletionTime, bool active)
    {
        var deleted = hasDeletionTime && !active; // A deletion time on an active account is a contradiction, so the refusal stands.
        var stored = new OASISResult<IAvatar>(new Avatar { Id = _id, IsActive = active, DeletedDate = hasDeletionTime ? DateTime.UtcNow : DateTime.MinValue });
        _store.Setup(store => store.LoadAvatar(_id, 0)).Returns(stored);
        _store.Setup(store => store.LoadAvatarAsync(_id, 0)).ReturnsAsync(stored);
        Detail(new AvatarDetail { Id = _id });
        DetailDelete(new OASISResult<bool>(true));
        var refusal = new OASISResult<bool> { IsError = true, ErrorCode = StorageLifecycleConflictException.ErrorCode };

        var result = await RunAsync(async, true, refusal);

        Assert.Equal(!deleted, result.IsError);
        Assert.Equal(deleted ? 1 : 0, DetailDeletes(true));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AFailedDeleteLeavesTheDetailAlone(bool async)
    {
        Detail(new AvatarDetail { Id = _id });
        foreach (var code in new[] { OASISResultErrorCodes.RecordNotFound, null })
        {
            var failure = new OASISResult<bool> { IsError = true, ErrorCode = code };
            Assert.Same(failure, await RunAsync(async, true, failure));
        }
        Assert.Equal(0, DetailDeletes(true));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AnAccountNamedAnotherWayIsFoundBeforeItIsDeleted(bool async)
    {
        var steps = new List<string>();
        Detail(new AvatarDetail { Id = _id });
        DetailDelete(new OASISResult<bool>(true));
        OASISResult<IAvatar> Find() { steps.Add("find"); return new OASISResult<IAvatar>(new Avatar { Id = _id }); }
        OASISResult<bool> Delete() { steps.Add("delete"); return new OASISResult<bool>(true); }

        var result = async
            ? await AccountDeletion.RunAsync(_store.Object, Guid.Empty, true, () => Task.FromResult(Delete()), () => Task.FromResult(Find()))
            : AccountDeletion.Run(_store.Object, Guid.Empty, true, Delete, Find);

        Assert.False(result.IsError, result.Message);
        Assert.Equal(new[] { "find", "delete" }, steps);
        Assert.Equal(1, DetailDeletes(true));
    }

    private async Task<OASISResult<bool>> RunAsync(bool async, bool soft, OASISResult<bool> own) => async
        ? await AccountDeletion.RunAsync(_store.Object, _id, soft, () => Task.FromResult(own))
        : AccountDeletion.Run(_store.Object, _id, soft, () => own);

    private void Detail(AvatarDetail detail) => Detail(new OASISResult<IAvatarDetail>(detail));

    private void Detail(OASISResult<IAvatarDetail>? answer)
    {
        _store.Setup(store => store.LoadAvatarDetail(_id, 0)).Returns(answer!);
        _store.Setup(store => store.LoadAvatarDetailAsync(_id, 0)).ReturnsAsync(answer!);
    }

    private void DetailDelete(OASISResult<bool> answer)
    {
        _store.Setup(store => store.DeleteAvatarDetail(_id, It.IsAny<bool>())).Returns(answer);
        _store.Setup(store => store.DeleteAvatarDetailAsync(_id, It.IsAny<bool>())).ReturnsAsync(answer);
    }

    private int DetailDeletes(bool soft) => _store.Invocations.Count(call =>
        call.Method.Name.StartsWith("DeleteAvatarDetail", StringComparison.Ordinal) && Equals(call.Arguments[1], soft));
}
