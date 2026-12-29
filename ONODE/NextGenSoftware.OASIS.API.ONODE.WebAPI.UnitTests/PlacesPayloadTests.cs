using System.Text.Json;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.GraphQL;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Places;
using NextGenSoftware.OASIS.Common;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

public class PlacesPayloadTests
{
    [Theory]
    [InlineData(null)]
    [InlineData(50)]
    public void VisitsUseMvcJsonForBothTypedTransports(int? nextOffset)
    {
        var row = new PlaceVisitRecord { Name = "Garden", Category = "Park", FirstVisit = true };
        var response = new OASISResult<object> { Result = new { Items = new[] { row }, Total = 51, NextOffset = nextOffset } };
        var mvc = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        Startup.ConfigureApiJson(mvc);
        var expected = JsonSerializer.Serialize(response.Result, mvc);
        Assert.Equal(expected, PlacesGraphQlResult.From(response).Json);
        Assert.Equal(expected, PlacesPayload.Serialize(response.Result));
        using var json = JsonDocument.Parse(expected);
        Assert.Equal(nextOffset.HasValue, json.RootElement.TryGetProperty("nextOffset", out _));
        Assert.False(json.RootElement.GetProperty("items")[0].TryGetProperty("activityCompletedUtc", out _));
    }
}
