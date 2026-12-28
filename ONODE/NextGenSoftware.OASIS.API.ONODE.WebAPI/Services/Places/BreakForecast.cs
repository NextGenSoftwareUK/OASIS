using System;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Places;

public sealed record ForecastArea(double? Latitude, double? Longitude);

public static class BreakForecast
{
    private static readonly HttpClient Client = new(new HttpClientHandler { AllowAutoRedirect = false })
        { Timeout = TimeSpan.FromSeconds(5), MaxResponseContentBufferSize = 65536 };

    public static async Task<string> Load(double lat, double lon, CancellationToken token)
    {
        var key = Environment.GetEnvironmentVariable("OASIS_OPEN_METEO_KEY");
        if (string.IsNullOrWhiteSpace(key)) return "unknown";
        var url = FormattableString.Invariant($"https://customer-api.open-meteo.com/v1/forecast?latitude={lat:F1}&longitude={lon:F1}")
            + "&hourly=weather_code,temperature_2m,is_day,wind_speed_10m,precipitation_probability&timeformat=unixtime&timezone=GMT&forecast_days=2&apikey=" + Uri.EscapeDataString(key);
        try
        {
            using var response = await Client.GetAsync(url, token);
            if (!response.IsSuccessStatusCode) return "unknown";
            var data = JsonSerializer.Deserialize<Forecast>(await response.Content.ReadAsStringAsync(token));
            return Suggest(data?.hourly, DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException)
        {
            token.ThrowIfCancellationRequested();
            return "unknown";
        }
    }

    public sealed record Forecast(Hours hourly);
    public sealed record Hours(long[] time, int?[] weather_code, double?[] temperature_2m,
        int?[] is_day, double?[] wind_speed_10m, int?[] precipitation_probability);

    public static string Suggest(Hours h, long now)
    {
        if (h?.time == null) return "unknown";
        int count = h.time.Length;
        if (h.weather_code?.Length != count || h.temperature_2m?.Length != count ||
            h.is_day?.Length != count || h.wind_speed_10m?.Length != count ||
            h.precipitation_probability?.Length != count) return "unknown";
        long next = now - now % 3600;
        for (int i = 0; i < count; i++)
        {
            if (h.time[i] != next) continue;
            if (h.is_day[i] == null || h.weather_code[i] == null || h.temperature_2m[i] == null ||
                h.wind_speed_10m[i] == null || h.precipitation_probability[i] == null) return "unknown";
            if (h.is_day[i] != 1 || h.weather_code[i] is < 0 or > 2 ||
                h.temperature_2m[i] is < 10 or > 27 || h.wind_speed_10m[i] is < 0 or > 25 ||
                h.precipitation_probability[i] is < 0 or > 25) return "home";
            next += 3600;
            if (next > now + 2700) return "park";
        }
        return "unknown";
    }
}
