using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace NextGenSoftware.OASIS.Edge.Messaging;

/// <summary>Wire form shared with the JavaScript engine.</summary>
internal sealed class EdgeE2eEnvelope
{
    [JsonPropertyName("s")] public string Sender { get; set; } = string.Empty;
    [JsonPropertyName("e")] public string EphemeralKey { get; set; } = string.Empty;
    [JsonPropertyName("iv")] public string Iv { get; set; } = string.Empty;
    [JsonPropertyName("ct")] public string CipherText { get; set; } = string.Empty;
    [JsonPropertyName("k")] public List<EdgeE2eWrappedKey> Keys { get; set; } = new();
}
