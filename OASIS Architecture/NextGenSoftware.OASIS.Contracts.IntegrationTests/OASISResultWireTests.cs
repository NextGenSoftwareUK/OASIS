using System.Text.Json;
using Newtonsoft.Json;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.Contracts.IntegrationTests;

/// <summary>The result contract through both JSON serialisers hosts and clients use. Signed: Tess (Claude).</summary>
public sealed class OASISResultWireTests
{
    private static OASISResult<List<Guid>> Sample()
    {
        var result = new OASISResult<List<Guid>>(new List<Guid> { Guid.NewGuid() })
        {
            IsError = true, IsWarning = true, ErrorCount = 1, WarningCount = 2, ErrorCode = "CODE", Message = "message",
            DetailedMessage = "detail", IsLoaded = true, Exception = new InvalidOperationException("server only secret")
        };
        result.InnerMessages.Add("inner");
        result.MetaData["key"] = "value";
        return result;
    }

    private static void AssertSame(OASISResult<List<Guid>> expected, OASISResult<List<Guid>> actual)
    {
        Assert.Equal(expected.Result, actual.Result);
        Assert.True(actual.IsError);
        Assert.True(actual.IsWarning);
        Assert.True(actual.IsLoaded);
        Assert.Equal(1, actual.ErrorCount);
        Assert.Equal(2, actual.WarningCount);
        Assert.Equal("CODE", actual.ErrorCode);
        Assert.Equal("message", actual.Message);
        Assert.Equal("detail", actual.DetailedMessage);
        Assert.Equal("inner", Assert.Single(actual.InnerMessages));
        Assert.Equal("value", actual.MetaData["key"]);
        Assert.Null(actual.Exception);
    }

    [Fact]
    public void RoundTripsThroughSystemTextJsonWithoutTheException()
    {
        var source = Sample();

        var json = System.Text.Json.JsonSerializer.Serialize(source);

        Assert.DoesNotContain("server only secret", json);
        AssertSame(source, System.Text.Json.JsonSerializer.Deserialize<OASISResult<List<Guid>>>(json)!);
    }

    [Fact]
    public void RoundTripsThroughNewtonsoftWithoutTheException()
    {
        var source = Sample();

        var json = JsonConvert.SerializeObject(source);

        Assert.DoesNotContain("server only secret", json);
        AssertSame(source, JsonConvert.DeserializeObject<OASISResult<List<Guid>>>(json)!);
    }

    [Fact]
    public void ANewtonsoftHostIsReadableByAWebSystemTextJsonClient()
    {
        var source = Sample();

        var actual = System.Text.Json.JsonSerializer.Deserialize<OASISResult<List<Guid>>>(
            JsonConvert.SerializeObject(source), new JsonSerializerOptions(JsonSerializerDefaults.Web))!;

        AssertSame(source, actual);
    }
}
