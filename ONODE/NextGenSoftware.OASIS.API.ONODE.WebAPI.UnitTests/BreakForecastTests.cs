using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Places;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

public class BreakForecastTests
{
    [Theory]
    [InlineData(0, 1, 0, "park")]
    [InlineData(95, 1, 0, "home")]
    [InlineData(0, 0, 0, "home")]
    [InlineData(0, 1, 80, "home")]
    [InlineData(null, 1, 0, "unknown")]
    public void IncludesNextHourAcrossMidnight(int? code, int daylight, int rain, string expected)
    {
        var data = new BreakForecast.Hours(new long[]{82800,86400},new int?[]{0,code},
            new double?[]{18,19},new int?[]{1,daylight},new double?[]{8,8},new int?[]{0,rain});
        Assert.Equal(expected, BreakForecast.Suggest(data,85500));
        Assert.Equal("unknown", BreakForecast.Suggest(data,90000));
        Assert.Equal("unknown", BreakForecast.Suggest(data with { time = new long[]{82800} },85500));
    }
}
