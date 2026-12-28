// OGMapSidecar — per-map JSON sidecar that records cross-game portal destinations and
// cross-game entity placements for the OASIS Omniverse kernel to read at runtime.
//
// Sidecar file lives alongside the map file: oasis_{mapBaseName}.json
// Hand-serialised JSON — no external dependencies, compatible with .NET Standard 2.0.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace OGEditorSDK
{
    /// <summary>A cross-game portal entry written into the map sidecar.</summary>
    public sealed class PortalEntry
    {
        public int    ThingId         { get; set; }
        public double X               { get; set; }
        public double Y               { get; set; }
        public string DestinationGame { get; set; }
        public string DestinationMap  { get; set; }
        public double DestinationX    { get; set; }
        public double DestinationY    { get; set; }
        public double DestinationZ    { get; set; }
    }

    /// <summary>A cross-game entity placed in this map (from another OGame's catalog).</summary>
    public sealed class CrossGameEntityEntry
    {
        public int    ThingId     { get; set; }
        public int    ThingType   { get; set; }
        public string SourceGame  { get; set; }
        public string DisplayName { get; set; }
    }

    /// <summary>
    /// Reads and writes the per-map OASIS sidecar JSON.
    /// Thread-safety: callers must serialize concurrent writes to the same sidecar path.
    /// </summary>
    public static class OGMapSidecar
    {
        /// <summary>Return the sidecar path for a given map file path.</summary>
        public static string GetSidecarPath(string mapFilePath)
        {
            string dir  = Path.GetDirectoryName(mapFilePath) ?? ".";
            string name = Path.GetFileNameWithoutExtension(mapFilePath);
            return Path.Combine(dir, "oasis_" + name + ".json");
        }

        /// <summary>
        /// Append a portal entry to the sidecar (creates the file if absent). Appending a portal identical to one
        /// already saved changes nothing, so a call that failed after the save can safely be repeated.
        /// </summary>
        public static void AppendPortal(string mapFilePath, PortalEntry entry)
        {
            var sidecar = Load(mapFilePath);
            string saved = PortalJson(entry);
            if (sidecar.Portals.Exists(p => PortalJson(p) == saved)) return;
            sidecar.Portals.Add(entry);
            Save(mapFilePath, sidecar);
        }

        /// <summary>Append a cross-game entity entry to the sidecar (creates the file if absent).</summary>
        public static void AppendCrossGameEntity(string mapFilePath, CrossGameEntityEntry entry)
        {
            var sidecar = Load(mapFilePath);
            sidecar.CrossGameEntities.Add(entry);
            Save(mapFilePath, sidecar);
        }

        // ── Read ──────────────────────────────────────────────────────────────────

        public static OGSidecarData Load(string mapFilePath)
        {
            string path = GetSidecarPath(mapFilePath);
            if (!File.Exists(path)) return new OGSidecarData();
            string json = File.ReadAllText(path, Encoding.UTF8);
            return Parse(json);
        }

        // ── Write ─────────────────────────────────────────────────────────────────

        public static void Save(string mapFilePath, OGSidecarData data)
        {
            string path = GetSidecarPath(mapFilePath);
            File.WriteAllText(path, Serialise(data), Encoding.UTF8);
        }

        // ── Serialisation (hand-rolled — no System.Text.Json / Newtonsoft dep) ────

        private static string Serialise(OGSidecarData d)
        {
            // JSON numbers are culture-independent: never format them with the machine's culture.
            var sb = new StringBuilder();
            sb.AppendLine("{");
            sb.AppendLine("  \"portals\": [");
            for (int i = 0; i < d.Portals.Count; i++)
            {
                sb.Append("    ").Append(PortalJson(d.Portals[i]));
                if (i < d.Portals.Count - 1) sb.Append(",");
                sb.AppendLine();
            }
            sb.AppendLine("  ],");
            sb.AppendLine("  \"crossGameEntities\": [");
            for (int i = 0; i < d.CrossGameEntities.Count; i++)
            {
                var e = d.CrossGameEntities[i];
                sb.Append("    {");
                sb.Append(" \"thingId\": "    + Num(e.ThingId) + ",");
                sb.Append(" \"thingType\": "  + Num(e.ThingType) + ",");
                sb.Append(" \"sourceGame\": \"" + EscapeJson(e.SourceGame) + "\",");
                sb.Append(" \"displayName\": \"" + EscapeJson(e.DisplayName) + "\"");
                sb.Append(" }");
                if (i < d.CrossGameEntities.Count - 1) sb.Append(",");
                sb.AppendLine();
            }
            sb.AppendLine("  ]");
            sb.Append("}");
            return sb.ToString();
        }

        // The saved form of one portal; two portals are the same when this text is.
        private static string PortalJson(PortalEntry p) =>
            "{ \"thingId\": " + Num(p.ThingId) + "," +
            " \"x\": " + Num(p.X) + "," +
            " \"y\": " + Num(p.Y) + "," +
            " \"destinationGame\": \"" + EscapeJson(p.DestinationGame) + "\"," +
            " \"destinationMap\": \"" + EscapeJson(p.DestinationMap) + "\"," +
            " \"destinationX\": " + Num(p.DestinationX) + "," +
            " \"destinationY\": " + Num(p.DestinationY) + "," +
            " \"destinationZ\": " + Num(p.DestinationZ) + " }";

        private static string Num(int v)    => v.ToString(CultureInfo.InvariantCulture);
        private static string Num(double v) => v.ToString("F3", CultureInfo.InvariantCulture);

        /// <summary>Escape a value for use inside a JSON string literal.</summary>
        public static string EscapeJson(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var sb = new StringBuilder(s.Length);
            foreach (char c in s)
            {
                if (c == '\\' || c == '"') sb.Append('\\').Append(c);
                else if (c < ' ') sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                else sb.Append(c);
            }
            return sb.ToString();
        }

        // ── Minimal JSON parser (Regex-based, for flat portal / entity objects) ───

        // A JSON object with no nested objects; braces inside string values are allowed.
        private const string FlatObject = @"\{(?:[^{}""]|""(?:\\.|[^""\\])*"")*\}";

        private static OGSidecarData Parse(string json)
        {
            var d = new OGSidecarData();
            foreach (Match m in Regex.Matches(json, FlatObject))
            {
                if (Regex.IsMatch(m.Value, "\"destinationGame\"\\s*:"))
                    d.Portals.Add(ParsePortal(m.Value));
                else if (Regex.IsMatch(m.Value, "\"sourceGame\"\\s*:"))
                    d.CrossGameEntities.Add(new CrossGameEntityEntry
                    {
                        ThingId     = Int("thingId", m.Value),
                        ThingType   = Int("thingType", m.Value),
                        SourceGame  = Str("sourceGame", m.Value),
                        DisplayName = Str("displayName", m.Value),
                    });
            }
            return d;
        }

        /// <summary>Parse one portal JSON object (the shape written to the sidecar).</summary>
        public static PortalEntry ParsePortal(string json) => new PortalEntry
        {
            ThingId         = Int("thingId", json),
            X               = Dbl("x", json),
            Y               = Dbl("y", json),
            DestinationGame = Str("destinationGame", json),
            DestinationMap  = Str("destinationMap", json),
            DestinationX    = Dbl("destinationX", json),
            DestinationY    = Dbl("destinationY", json),
            DestinationZ    = Dbl("destinationZ", json),
        };

        private static int Int(string key, string json)
        {
            var m = Regex.Match(json, "\"" + key + "\":\\s*(-?\\d+)");
            return m.Success ? int.Parse(m.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture) : 0;
        }

        private static double Dbl(string key, string json)
        {
            var m = Regex.Match(json, "\"" + key + "\":\\s*(-?\\d+(?:\\.\\d+)?(?:[eE][+-]?\\d+)?)");
            return m.Success ? double.Parse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture) : 0;
        }

        private static string Str(string key, string json)
        {
            var m = Regex.Match(json, "\"" + key + "\":\\s*\"((?:\\\\.|[^\"\\\\])*)\"");
            return m.Success ? Unescape(m.Groups[1].Value) : "";
        }

        // One pass, so an escaped backslash is never re-read as the start of another escape.
        private static string Unescape(string s) =>
            Regex.Replace(s, @"\\(u[0-9a-fA-F]{4}|.)", m =>
            {
                string e = m.Groups[1].Value;
                if (e.Length == 5) return ((char)int.Parse(e.Substring(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture)).ToString();
                switch (e)
                {
                    case "n": return "\n";
                    case "r": return "\r";
                    case "t": return "\t";
                    case "b": return "\b";
                    case "f": return "\f";
                    default:  return e;
                }
            });
    }

    /// <summary>In-memory representation of one map's OASIS sidecar.</summary>
    public sealed class OGSidecarData
    {
        public List<PortalEntry>          Portals           { get; } = new List<PortalEntry>();
        public List<CrossGameEntityEntry> CrossGameEntities { get; } = new List<CrossGameEntityEntry>();
    }
}
