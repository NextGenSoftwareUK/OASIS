using System.Text.Json;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Places;

// Typed Places transports embed the REST result in a string. Keep the same
// null handling, converters and privacy filters as the MVC response.
internal static class PlacesPayload
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    static PlacesPayload() => Startup.ConfigureApiJson(Options);

    internal static string Serialize<T>(T result) => JsonSerializer.Serialize(result, Options);
}
