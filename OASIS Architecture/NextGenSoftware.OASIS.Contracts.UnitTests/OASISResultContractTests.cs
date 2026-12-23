using NextGenSoftware.OASIS.Common;
using Xunit;

namespace NextGenSoftware.OASIS.Contracts.UnitTests;

/// <summary>The lightweight cross-runtime OASISResult contract used by Edge, Unity and ONET clients. Signed: Tess (Claude).</summary>
public class OASISResultContractTests
{
    [Fact]
    public void DefaultResult_IsASuccessfulEmptyResultWithInitialisedCollections()
    {
        var result = new OASISResult<string>();
        Assert.False(result.IsError);
        Assert.False(result.IsWarning);
        Assert.Equal(string.Empty, result.Message);
        Assert.Null(result.Result);
        Assert.Null(result.ErrorCode);
        Assert.Null(result.DetailedMessage);
        Assert.Null(result.Exception);
        Assert.Empty(result.InnerMessages);
        Assert.Empty(result.StackTraces);
        Assert.Empty(result.MetaData);
        Assert.Equal(0, result.ErrorCount + result.WarningCount + result.ResultsCount + result.SavedCount + result.LoadedCount + result.DeletedCount);
    }

    [Fact]
    public void ValueConstructor_CarriesTheResult()
    {
        Assert.Equal(42, new OASISResult<int>(42).Result);
        var list = new List<int> { 1, 2 };
        Assert.Same(list, new OASISResult<List<int>>(list).Result);
    }

    [Fact]
    public void Collections_AreNotSharedBetweenInstances()
    {
        var a = new OASISResult<int>();
        var b = new OASISResult<int>();
        a.InnerMessages.Add("x");
        a.MetaData["k"] = "v";
        Assert.Empty(b.InnerMessages);
        Assert.Empty(b.MetaData);
    }

    [Fact]
    public void NewtonsoftRoundTrip_KeepsEveryFlagAndDropsTheException()
    {
        var result = new OASISResult<string>("value")
        {
            IsError = true, IsWarning = true, IsSaved = true, IsLoaded = true, IsDeleted = true, Message = "m", DetailedMessage = "d",
            ErrorCode = "E1", ErrorCount = 1, WarningCount = 2, SavedCount = 3, LoadedCount = 4, DeletedCount = 5, ResultsCount = 6,
            HasAnyHolonsChanged = true, Exception = new InvalidOperationException("boom")
        };
        result.InnerMessages.Add("inner");
        result.MetaData["a"] = "b";

        var json = Newtonsoft.Json.JsonConvert.SerializeObject(result);
        Assert.DoesNotContain("boom", json);
        var back = Newtonsoft.Json.JsonConvert.DeserializeObject<OASISResult<string>>(json)!;

        Assert.Equal("value", back.Result);
        Assert.True(back.IsError && back.IsWarning && back.IsSaved && back.IsLoaded && back.IsDeleted && back.HasAnyHolonsChanged);
        Assert.Equal("m", back.Message);
        Assert.Equal("d", back.DetailedMessage);
        Assert.Equal("E1", back.ErrorCode);
        Assert.Equal((1, 2, 3, 4, 5, 6), (back.ErrorCount, back.WarningCount, back.SavedCount, back.LoadedCount, back.DeletedCount, back.ResultsCount));
        Assert.Equal("inner", Assert.Single(back.InnerMessages));
        Assert.Equal("b", back.MetaData["a"]);
        Assert.Null(back.Exception);
    }

    [Fact]
    public void SystemTextJsonRoundTrip_AlsoDropsTheException()
    {
        var result = new OASISResult<int>(7) { IsError = true, Message = "bad", Exception = new Exception("secret") };
        var json = System.Text.Json.JsonSerializer.Serialize(result);
        Assert.DoesNotContain("secret", json);
        var back = System.Text.Json.JsonSerializer.Deserialize<OASISResult<int>>(json)!;
        Assert.Equal(7, back.Result);
        Assert.True(back.IsError);
        Assert.Equal("bad", back.Message);
        Assert.Null(back.Exception);
    }
}
