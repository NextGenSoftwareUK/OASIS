using System.Linq;

namespace OGEditorSDK.MapFormat
{
    /// <summary>
    /// The script fields Hexen/ZDoom-style maps put on things and linedefs. Things carry them as entity keys
    /// ("tid", "special", "arg0".."arg4"), stored only when not zero.
    /// </summary>
    internal static class OGThingActions
    {
        internal static readonly string[] Keys = { "tid", "special", "arg0", "arg1", "arg2", "arg3", "arg4" };

        internal static bool Has(OGEntity entity) => Keys.Any(entity.Keys.ContainsKey);

        internal static OGConversionDiagnostic Lost(OGEntity entity, string formatName) =>
            new OGConversionDiagnostic(DiagnosticSeverity.Warning,
                $"{formatName} cannot store the tid/special/args of entity '{entity.Classname}'; they will be lost.")
            { EntityClass = entity.Classname, Location = entity.Origin };

        internal static bool HasLineActions(OGMapIR map) =>
            map.WorldGeometry.OfType<OGSector>().Any(s => s.SectorSpecial != 0 || s.SectorTag != 0 ||
                s.Linedefs.Any(l => l.Special != 0 || l.Tag != 0 || l.Args.Any(a => a != 0)));
    }
}
