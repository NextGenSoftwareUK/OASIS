using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Net;
using NextGenSoftware.OASIS.Web8.Core.Enums;
using NextGenSoftware.OASIS.Web8.Core.Models;

namespace NextGenSoftware.OASIS.Web8.Core.Managers
{
    /// <summary>
    /// Translates any external system's wire format into the unified MeshMessage envelope and back - "any
    /// civilisation's communication standard is translated through the holonic abstraction layer" implemented as
    /// real, deterministic format adapters rather than narrative. New formats are added by extending BridgeFormat
    /// and the corresponding case here, the same extensibility pattern as AIProviderManager's provider switch.
    /// </summary>
    public class ProtocolBridgeManager
    {
        public MeshMessage TranslateInbound(string rawPayload, BridgeFormat format, Guid sourceNodeId, Guid destinationNodeId)
        {
            string normalisedJson = format switch
            {
                BridgeFormat.Json => rawPayload,
                BridgeFormat.FormUrlEncoded => FormUrlEncodedToJson(rawPayload),
                BridgeFormat.PlainText => JsonSerializer.Serialize(new { text = rawPayload }),
                _ => throw new ArgumentOutOfRangeException(nameof(format), $"Bridge format '{format}' is not supported."),
            };

            return new MeshMessage { SourceNodeId = sourceNodeId, DestinationNodeId = destinationNodeId, Payload = normalisedJson };
        }

        public string TranslateOutbound(MeshMessage message, BridgeFormat targetFormat)
        {
            return targetFormat switch
            {
                BridgeFormat.Json => message.Payload,
                BridgeFormat.FormUrlEncoded => JsonToFormUrlEncoded(message.Payload),
                BridgeFormat.PlainText => ExtractPlainText(message.Payload),
                _ => throw new ArgumentOutOfRangeException(nameof(targetFormat), $"Bridge format '{targetFormat}' is not supported."),
            };
        }

        private static string FormUrlEncodedToJson(string raw)
        {
            Dictionary<string, string> pairs = new Dictionary<string, string>();

            foreach (string pair in raw.Split('&', StringSplitOptions.RemoveEmptyEntries))
            {
                string[] kv = pair.Split('=', 2);
                string key = WebUtility.UrlDecode(kv[0]);
                string value = kv.Length > 1 ? WebUtility.UrlDecode(kv[1]) : string.Empty;
                pairs[key] = value;
            }

            return JsonSerializer.Serialize(pairs);
        }

        private static string JsonToFormUrlEncoded(string json)
        {
            using JsonDocument doc = ParseObjectPayload(json);
            IEnumerable<string> pairs = doc.RootElement.EnumerateObject()
                .Select(p => $"{WebUtility.UrlEncode(p.Name)}={WebUtility.UrlEncode(p.Value.ToString())}");

            return string.Join("&", pairs);
        }

        private static string ExtractPlainText(string json)
        {
            using JsonDocument doc = ParseObjectPayload(json);
            return doc.RootElement.TryGetProperty("text", out JsonElement textElement) ? textElement.ToString() : json;
        }

        /// <summary>A payload to be converted must be a JSON object; anything else is the caller's mistake (ArgumentException).</summary>
        private static JsonDocument ParseObjectPayload(string json)
        {
            if (json == null)
                throw new ArgumentException("The message payload is required.");

            JsonDocument doc;
            try
            {
                doc = JsonDocument.Parse(json);
            }
            catch (JsonException ex)
            {
                throw new ArgumentException("The message payload is not valid JSON.", ex);
            }

            if (doc.RootElement.ValueKind != JsonValueKind.Object)
            {
                doc.Dispose();
                throw new ArgumentException("The message payload must be a JSON object.");
            }

            return doc;
        }
    }
}
