using System.Text.Json.Serialization;

namespace NextGenSoftware.OASIS.Edge.Messaging;

internal sealed class EdgeE2eWrappedKey
{
    [JsonPropertyName("d")] public string DeviceId { get; set; } = string.Empty;
    [JsonPropertyName("iv")] public string Iv { get; set; } = string.Empty;
    [JsonPropertyName("k")] public string Key { get; set; } = string.Empty;
}
