using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Filters;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Helpers;
using NextGenSoftware.OASIS.Common;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

/// <summary>An API caller is not told that a record was deleted: it answers like a record that does not exist.</summary>
public class DeletedRecordAnswerFilterTests
{
    private static void Answer(object? value)
    {
        var action = new ActionContext(new DefaultHttpContext(), new RouteData(), new ActionDescriptor());
        new DeletedRecordAnswerFilter().OnResultExecuting(new ResultExecutingContext(action, new List<IFilterMetadata>(), new ObjectResult(value), new object()));
    }

    private static OASISResult<Holon> Failure(string code) => new() { IsError = true, ErrorCode = code };

    [Theory]
    [InlineData(true)] [InlineData(false)]
    public void ADeletedRecordAnswersAsNotFound(bool wrapped)
    {
        var result = Failure(DeletedRecords.ErrorCode);
        Answer(wrapped ? new OASISHttpResponseMessage<Holon> { Result = result } : result);
        Assert.Equal(OASISResultErrorCodes.RecordNotFound, result.ErrorCode); Assert.True(result.IsError);
    }

    [Theory]
    [InlineData("OWNERSHIP_FORBIDDEN")] [InlineData(null)]
    public void OtherAnswersStayAsTheyAre(string? code)
    {
        var result = Failure(code!);
        Answer(result);
        Assert.Equal(code, result.ErrorCode);
    }

    [Fact]
    public void ResponsesThatAreNotOASISResultsPassThrough()
    {
        Answer(null); Answer("text"); Answer(new { Result = "text" }); Answer(new OASISHttpResponseMessage<Holon>());
    }
}
