using System;
using System.Collections.Generic;
using OGEditorSDK;

namespace OGEditorSDK.MapFormat
{
    /// <summary>
    /// Remaps entity classnames between game formats via the OASIS thing type system.
    /// OASIS entities (thing type >= 5000) are preserved by thing type across all formats.
    /// Non-OASIS entities with no mapping are preserved as info_oasis_unknown.
    /// </summary>
    public static class OGEntityRemapper
    {
        public static OGMapIR Remap(OGMapIR map, string srcFormatId, string dstFormatId,
            List<OGConversionDiagnostic> diagnostics = null)
        {
            if (srcFormatId == dstFormatId) return map;

            foreach (var e in map.PointEntities)
                RemapEntity(e, srcFormatId, dstFormatId, diagnostics);
            foreach (var e in map.BrushEntities)
                RemapEntity(e, srcFormatId, dstFormatId, diagnostics);

            return map;
        }

        internal const string PlayerStart = "info_player_start";

        private static bool IsPlayerStart(OGEntity e, string src)
        {
            if (src == "doom" || src == "udmf") return OGEntityMappings.ParseThingClassname(e.Classname) == 1;
            if (src == "wolf3d")   // sprites 19-22 are the player start facing north, east, south, west
                return e.Classname == "wolf3d_sprite_19" || e.Classname == "wolf3d_sprite_20" ||
                       e.Classname == "wolf3d_sprite_21" || e.Classname == "wolf3d_sprite_22";
            return e.Classname == PlayerStart;
        }

        private static void RemapEntity(OGEntity e, string src, string dst,
            List<OGConversionDiagnostic> diagnostics)
        {
            // An entity an earlier conversion could not map is restored from its stash, so converting
            // back (or on to a third format) starts from the real classname, not the placeholder.
            if (e.Classname == "info_oasis_unknown"
                && e.Keys.TryGetValue("oasis_original_classname", out var original)
                && e.Keys.TryGetValue("oasis_original_format", out var originalFormat))
            {
                e.Keys.Remove("oasis_original_classname");
                e.Keys.Remove("oasis_original_format");
                e.Classname      = original;
                e.OASISThingType = -1;
                if (originalFormat == dst) return;
                src = originalFormat;
            }

            // Every format has a player start, but not as a catalogue entity: name it the destination's way.
            if (IsPlayerStart(e, src))
            {
                e.Keys.Remove("wolf3d_sprite");
                e.Classname = dst == "doom" || dst == "udmf" ? dst + "_thing_0001" : PlayerStart;
                if (dst == "doom" || dst == "udmf") e.Keys["type"] = "1";
                return;
            }

            // If already tagged with an OASIS thing type, use that
            if (e.OASISThingType > 0)
            {
                var dstClass = OGEntityMappings.ThingTypeToDstClassname(e.OASISThingType, dst);
                if (dstClass != null)
                    e.Classname = dstClass;
                return;
            }

            // Try to find an OASIS thing type for this classname
            var thingType = OGEntityMappings.ClassnameToDstThingType(e.Classname, src);
            if (thingType > 0)
            {
                e.OASISThingType = thingType;
                var dstClass = OGEntityMappings.ThingTypeToDstClassname(thingType, dst);
                if (dstClass != null)
                {
                    e.Classname = dstClass;
                    return;
                }
            }

            // No mapping — preserve as unknown but don't destroy the entity
            diagnostics?.Add(new OGConversionDiagnostic(DiagnosticSeverity.Warning,
                $"No {dst} equivalent for entity '{e.Classname}' — preserved as info_oasis_unknown")
            {
                EntityClass = e.Classname,
                Location    = e.Origin
            });

            // Stash original classname in a key so it can be round-tripped
            e.Keys["oasis_original_classname"] = e.Classname;
            e.Keys["oasis_original_format"]    = src;
            e.Classname = "info_oasis_unknown";
        }
    }
}
