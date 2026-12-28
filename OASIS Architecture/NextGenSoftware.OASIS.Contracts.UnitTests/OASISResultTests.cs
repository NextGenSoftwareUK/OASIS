using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.Contracts.UnitTests;

/// <summary>Signed: Tess (Claude).</summary>
public sealed class OASISResultTests
{
    [Fact]
    public void ANewResultIsCleanAndEmpty()
    {
        var result = new OASISResult<string>();

        Assert.False(result.IsError);
        Assert.False(result.IsWarning);
        Assert.False(result.IsSaved);
        Assert.False(result.IsLoaded);
        Assert.False(result.IsDeleted);
        Assert.Equal(string.Empty, result.Message);
        Assert.Null(result.ErrorCode);
        Assert.Null(result.Result);
        Assert.Empty(result.InnerMessages);
        Assert.Empty(result.StackTraces);
        Assert.Empty(result.MetaData);
    }

    [Fact]
    public void TheValueConstructorOnlySetsTheValue()
    {
        var result = new OASISResult<int>(42);

        Assert.Equal(42, result.Result);
        Assert.False(result.IsError);
        Assert.Equal(0, result.ErrorCount);
    }

    [Fact]
    public void CollectionsAreNotSharedBetweenInstances()
    {
        var first = new OASISResult<bool>();
        first.InnerMessages.Add("one");
        first.MetaData["k"] = "v";

        var second = new OASISResult<bool>();

        Assert.Empty(second.InnerMessages);
        Assert.Empty(second.MetaData);
    }
}
